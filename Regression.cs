using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Versioning;
using System.Web.Script.Serialization;

[assembly: TargetFramework(".NETFramework,Version=v4.8")]

// No Codex installation, credentials, network, or active user database required.
// Both homes are explicitly created under the test executable's temporary folder.
internal static class Regression
{
    const string Index = "state_5.sqlite";

    static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
    }

    static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (Exception ex)
        {
            if (ex.GetBaseException() is InvalidDataException) return;
            throw;
        }
        throw new Exception("Unexpectedly accepted " + reason);
    }

    static Transfer CreateHome(string path)
    {
        Directory.CreateDirectory(path);
        var file = Path.Combine(path, Index);
        using (new FileStream(file, FileMode.CreateNew, FileAccess.Write)) { }
        using (var db = new LocalDb(file, true))
        {
            db.Exec("PRAGMA journal_mode=WAL");
            db.Exec(@"CREATE TABLE projects(id TEXT PRIMARY KEY, name TEXT, metadata TEXT,
                       position INTEGER, created_at_ms INTEGER, updated_at_ms INTEGER)");
            db.Exec(@"CREATE TABLE project_roots(project_id TEXT REFERENCES projects(id),
                       position INTEGER, path TEXT, PRIMARY KEY(project_id,position))");
            db.Exec(@"CREATE TABLE threads(id TEXT PRIMARY KEY, rollout_path TEXT, title TEXT, source TEXT,
                       cwd TEXT, archived INTEGER, sandbox_policy TEXT, approval_mode TEXT,
                       project_id TEXT REFERENCES projects(id), updated_at INTEGER,
                       creator_user_id TEXT, creator_account_id TEXT)");
            db.Exec("CREATE TABLE session_model_ids(session_id TEXT, kind TEXT, ordinal INTEGER)");
            db.Exec("CREATE TABLE thread_spawn_edges(parent_thread_id TEXT, child_thread_id TEXT PRIMARY KEY, status TEXT)");
        }
        return new Transfer(path, file);
    }

    static string AddProject(Transfer home, string root)
    {
        Directory.CreateDirectory(root);
        var id = Guid.NewGuid().ToString();
        using (var db = new LocalDb(home.Db, true))
        {
            db.Exec("INSERT INTO projects VALUES (?,?,'{}',0,1,1)", id, Path.GetFileName(root));
            db.Exec("INSERT INTO project_roots VALUES (?,0,?)", id, root);
        }
        return id;
    }

    static string Log(string id, string cwd, string literal)
    {
        var json = new JavaScriptSerializer();
        return json.Serialize(new { type = "session_meta", payload = new { id, cwd } }) + "\r\n" +
               json.Serialize(new { type = "turn_context", payload = new { cwd } }) + "\n" +
               json.Serialize(new { type = "event_msg", payload = new { type = "user_message", message = literal } });
    }

    static string AddThread(Transfer home, string project, string cwd, bool archived)
    {
        var id = Guid.NewGuid().ToString();
        var folder = archived ? "archived_sessions" : @"sessions\2025\01\02";
        var file = Path.Combine(home.Home, folder, "rollout-2025-01-02T12-00-00-" + id + ".jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, Log(id, cwd, cwd));
        using (var db = new LocalDb(home.Db, true))
        {
            db.Exec(@"INSERT INTO threads VALUES (?,?,'Sample','vscode',?,?,'{}','never',?,1,'test-user','test-account')",
                    id, file, @"\\?\" + cwd, archived, project);
        }
        return id;
    }

    static void VerifyOld(string file, string existing, string oldRoot, int count)
    {
        using (var db = new LocalDb(file, false))
        {
            Check(db.Rows("SELECT id FROM threads").Count == count, "Unexpected thread count");
            var row = db.Rows("SELECT * FROM threads WHERE id=?", existing).Single();
            Check((string)row["cwd"] == @"\\?\" + oldRoot && (string)row["approval_mode"] == "never",
                  "Existing destination row was modified");
            Check(File.ReadAllText((string)row["rollout_path"]) == Log(existing, oldRoot, oldRoot),
                  "Existing destination log was modified");
            Check(db.Rows("SELECT id FROM projects").Count == (count == 1 ? 1 : 2), "Unexpected project count");
            Check(db.Rows("PRAGMA foreign_key_check").Count == 0, "Broken project reference");
        }
    }

    static void Run(string root)
    {
        var src = CreateHome(Path.Combine(root, "A", "home"));
        var dst = CreateHome(Path.Combine(root, "B", "home"));
        var from = Path.Combine(root, "A", "项目 A");
        var to = Path.Combine(root, "B", "新项目 B");
        var other = Path.Combine(root, "A", "unrelated");
        var old = Path.Combine(root, "B", "existing");
        var project = AddProject(src, from);
        Directory.CreateDirectory(Path.Combine(from, "empty"));
        File.WriteAllBytes(Path.Combine(from, "data.bin"), new byte[] { 1, 2, 3 });
        var current = AddThread(src, project, from, false);
        var archived = AddThread(src, project, Path.Combine(from, "empty"), true);
        AddThread(src, AddProject(src, other), other, false);
        var existing = AddThread(dst, AddProject(dst, old), old, false);
        using (var db = new LocalDb(src.Db, true))
        {
            db.Exec("INSERT INTO session_model_ids VALUES (?,'sample',0)", current);
            db.Exec("INSERT INTO thread_spawn_edges VALUES (?,?,'closed')", current, archived);
        }

        var zip = Path.Combine(root, "transfer.zip");
        src.Export(src.Scan(from), zip);
        var ids = Transfer.Preview(zip).Chats.Select(c => c.Id()).ToList();
        Check(ids.Count == 2 && ids.Contains(current) && ids.Contains(archived), "Incorrect export selection");
        var original = File.ReadAllBytes(zip);
        var verified = Transfer.VerifyArchive(zip);
        var summary = Transfer.VerificationSummary(verified);
        Check(summary.Contains("项目文件  1 个") && summary.Contains("会话  2 条（含归档 1 条）"),
              "Read-only verification summary has incorrect counts");
        Check(File.ReadAllBytes(zip).SequenceEqual(original) && !Directory.Exists(to), "Verification changed data");
        VerifyOld(dst.Db, existing, old, 1);
        var hash = Transfer.ManifestHash(zip);
        Reject(() => dst.Import(zip, to, delegate {}, "stale"), "stale preview");
        Reject(() => dst.Import(zip, old, delegate {}, hash), "existing directory");
        var damaged = Path.Combine(root, "damaged.zip");
        File.Copy(zip, damaged);
        using (var z = ZipFile.Open(damaged, ZipArchiveMode.Update))
        {
            using (var s = z.GetEntry("project/data.bin").Open()) s.WriteByte(7);
        }
        Reject(() => Transfer.VerifyArchive(damaged), "same-length tampering during read-only verification");
        Console.WriteLine("PASS  Read-only archive check, totals and detection of damaged file contents");
        Reject(() => dst.Import(damaged, to, delegate {}, hash), "same-length file tampering");
        Check(!Directory.Exists(to), "Failed import published a project");
        Console.WriteLine("PASS  Project selection, preview binding, file integrity and overwrite protection");

        // Abort after one new row has been inserted, and check that the entire transaction rolls back.
        using (var db = new LocalDb(dst.Db, true))
            db.Exec(@"CREATE TRIGGER fail_insert BEFORE INSERT ON threads WHEN (SELECT COUNT(*) FROM threads)=2
                      BEGIN SELECT RAISE(ABORT,'synthetic failure'); END");
        try
        {
            dst.Import(zip, to, delegate {}, hash);
            throw new Exception("Injected failure did not abort the import");
        }
        catch (InvalidOperationException ex)
        {
            if (!ex.GetBaseException().Message.Contains("synthetic failure")) throw;
        }
        VerifyOld(dst.Db, existing, old, 1);
        Check(!Directory.Exists(to) && Directory.GetFiles(dst.Home, "*.jsonl", SearchOption.AllDirectories).Length == 1,
              "Failed transaction leaked a project or session");
        using (var db = new LocalDb(dst.Db, true)) db.Exec("DROP TRIGGER fail_insert");
        Console.WriteLine("PASS  Transaction rollback and original destination data");

        var backup = dst.Import(zip, to, delegate {}, hash);
        VerifyOld(Path.Combine(backup, Index), existing, old, 1);
        Check(Directory.Exists(Path.Combine(to, "empty")), "Empty directory missing");
        Check(File.ReadAllBytes(Path.Combine(to, "data.bin")).SequenceEqual(new byte[] { 1, 2, 3 }), "File mismatch");
        var chats = dst.Scan(to).Chats;
        Check(chats.Count == 2, "Imported project association lost");
        foreach (var chat in chats)
        {
            bool isArchive = chat.Id() == archived;
            var before = isArchive ? Path.Combine(from, "empty") : from;
            var after = isArchive ? Path.Combine(to, "empty") : to;
            Check(isArchive || chat.Id() == current, "Unexpected thread ID");
            Check(Convert.ToBoolean(chat.Values["archived"]) == isArchive, "Archive state changed");
            Check(chat.Log.StartsWith(isArchive ? "archived_sessions/" : "sessions/"), "Wrong session folder");
            Check((string)chat.Values["cwd"] == @"\\?\" + after, "Index path not updated");
            Check(File.ReadAllText((string)chat.Values["rollout_path"]) == Log(chat.Id(), after, before),
                  "Session context or original message was not preserved");
            Check((string)chat.Values["approval_mode"] == "on-request", "Old approvals carried over");
        }
        using (var db = new LocalDb(dst.Db, false))
        {
            Check(db.Rows("SELECT * FROM session_model_ids WHERE session_id=?", current).Count == 1, "Missing model");
            Check(db.Rows("SELECT * FROM thread_spawn_edges WHERE parent_thread_id=? AND child_thread_id=?",
                          current, archived).Count == 1, "Missing thread relationship");
        }
        Console.WriteLine("PASS  Round trip, backup, archives, paths, literal messages and related rows");
        var repeat = Path.Combine(root, "B", "repeat");
        Reject(() => dst.Import(zip, repeat, delegate {}, hash), "duplicate IDs");
        Check(!Directory.Exists(repeat), "Duplicate import published a folder");
        VerifyOld(dst.Db, existing, old, 3);
        Console.WriteLine("PASS  Duplicate rejection and preservation of existing chats");
    }

    static string MapHeader(string value)
    {
        const string prefix = "{\"type\":\"session_meta\",\"payload\":{\"id\":\"sample\",\"cwd\":\"D:\\\\old\",\"extra\":";
        var utf8 = new System.Text.UTF8Encoding(false, true);
        using (var input = new MemoryStream(utf8.GetBytes(prefix + value + "}}")))
        using (var output = new MemoryStream())
        {
            LogMapper.Map(input, output, "sample", @"D:\old", @"E:\new", @"D:\home", @"E:\home");
            return utf8.GetString(output.ToArray());
        }
    }

    static void CheckJsonTokens()
    {
        foreach (var invalid in new[] {
            "undefined", "nul", "NaN", "01", "-01", "1.", ".2", "1e", "1e+", "1true",
            "\"bad\\x\"", "\"bad\\u12xz\"", "\"bad\\u123\"", "[true,\u00a0false]"
        })
            Reject(() => MapHeader(invalid), "malformed JSON value " + invalid);

        const string valid = "[ null,\r true,\tfalse, -0, -0.5E+4, 1e-8, 99999999999999999999999999999999999999, \"\\u4e2d\\n\\/\" ]";
        var mapped = MapHeader(valid);
        Check(mapped.Contains("\"cwd\":\"E:\\\\new\"") && mapped.Contains("\"extra\":" + valid),
              "Valid tokens or their spelling changed during path mapping");
        Console.WriteLine("PASS  JSON literals, numbers, whitespace and string escapes in session metadata");
    }

    static int Main()
    {
        try
        {
            CheckJsonTokens();
            Run(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N")));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
