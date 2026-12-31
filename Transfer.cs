using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Globalization;
using Record = System.Collections.Generic.Dictionary<string,object>;

internal sealed class Part {
    public string Path, Hash;
    public long Length, Ticks;
    public bool Hidden;
}
internal sealed class Chat {
    public Record Values;
    public string Log;
    public List<Record> Models = new List<Record>();
    public string Id() { return (string)Values["id"]; }
    public override string ToString() {
        string n = Transfer.Val(Values,"name");
        if (String.IsNullOrWhiteSpace(n)) n = Transfer.Val(Values,"title");
        if (String.IsNullOrWhiteSpace(n)) n = Id();
        n = Regex.Replace(n, @"\s+", " ");
        return (Transfer.Val(Values,"archived") == "1" ? "〔归档〕" : "") +
            (Transfer.Val(Values,"source").Contains("subagent") ? "〔子任务〕" : "") +
            (n.Length > 72 ? n.Substring(0,72)+"…" : n);
    }
}
internal sealed class Bundle {
    public string Format="CodexSingleProject/1", Root, Home, Schema, Name, State;
    public List<Chat> Chats=new List<Chat>();
    public List<Record> Edges=new List<Record>();
    public List<Part> Parts=new List<Part>();
    public List<string> Notices=new List<string>();
}
internal sealed class Transfer {
    internal readonly string Home, Db;
    internal Action<string> Progress = delegate {};
    internal string BackupParent;
    static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    static readonly UTF8Encoding Utf = new UTF8Encoding(false,true);
    static readonly Regex FileSegment = new Regex(@"^(con|nul|prn|aux|com[0-9¹²³]|lpt[0-9¹²³]|conin\$|conout\$) *(?:\.|$)", RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex HexId = new Regex(@"^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$");
    static JavaScriptSerializer Json() { return new JavaScriptSerializer {MaxJsonLength=128*1024*1024,RecursionLimit=48}; }
    internal static string Val(Record r,string key) {
        object v;
        return r.TryGetValue(key,out v) && v!=null ? Convert.ToString(v,CultureInfo.InvariantCulture) : "";
    }
    static void Require(bool ok,string msg) { if (!ok) throw new InvalidDataException(msg); }
    internal static string Abs(string raw) {
        Require(!String.IsNullOrEmpty(raw),"缺少文件路径。");
        string s=raw.Replace('/','\\');
        if (s.StartsWith(@"\\?\")) s=s.Substring(4);
        Require(Regex.IsMatch(s,@"^[a-zA-Z]:\\"),"请选择本地磁盘或移动硬盘上的完整路径。");
        string p=Path.GetFullPath(s);
        return p.Length>3 ? p.TrimEnd('\\') : p;
    }
    static string TryAbs(string raw) { try {return Abs(raw);} catch {return "";} }
    static bool Under(string dir,string p) {return CI.Equals(dir,p) || p.StartsWith(dir.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);}
    internal static void CleanName(string s) {
        Require(!String.IsNullOrWhiteSpace(s) && s.Length<=255 && s.IndexOfAny(Path.GetInvalidFileNameChars())<0 && !s.EndsWith(".") && !s.EndsWith(" ") && !FileSegment.IsMatch(s),"无效或不安全的文件名："+s);
    }
    static string Inside(string root,string rel) {
        foreach(string bit in rel.Split('/')) CleanName(bit);
        string path=Abs(Path.Combine(root,rel.Replace('/','\\')));
        Require(Under(root,path) && !CI.Equals(root,path),"文件路径越界。");
        return path;
    }
    static void NoLink(string path) {
        for(string p=path; p!=null; p=Path.GetDirectoryName(p)) {
            if(File.Exists(p)||Directory.Exists(p))
                Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"不通过链接或云占位符访问文件。请先复制到本地普通目录。\r\n"+p);
        }
    }
    static void NewOnly(string path) {
        NoLink(path);
        Require(!File.Exists(path) && !Directory.Exists(path),"目标已存在，未覆盖。请换一个新名称。\r\n"+path);
    }
    internal static void Closed() {
        foreach(var name in new[]{"Codex","ChatGPT","codex-app-server","codex-desktop"}) {
            var ps=Process.GetProcessesByName(name);
            foreach(var p in ps) p.Dispose();
            Require(ps.Length==0,"请保存工作并完全退出 ChatGPT、Codex 及其命令行或编辑器插件，再重试。\r\n仍在运行："+name+"。工具不会强制结束进程。");
        }
    }
    internal Transfer(string home,string db) {
        Home=Abs(home); Db=Abs(db);
        BackupParent=Path.Combine(Home,"project-migration-backups");
        Require(Directory.Exists(Home)&&File.Exists(Db),"找不到 Codex 本地索引。请先在本机登录并打开过一个本地项目。");
        NoLink(Home); NoLink(Db);
    }
    internal static Transfer Here() {
        var h=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrWhiteSpace(h)) h=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        var d=Environment.GetEnvironmentVariable("CODEX_SQLITE_HOME");
        if(String.IsNullOrWhiteSpace(d)) d=h;
        Require(Directory.Exists(d),"找不到 Codex 数据目录，请先运行并登录桌面应用。");
        var files=Directory.GetFiles(d,"state_*.sqlite").Where(f=>Regex.IsMatch(Path.GetFileName(f),@"^state_\d+\.sqlite$")).ToList();
        Require(files.Count==1,"没有找到唯一的 state_*.sqlite。仅支持标准单索引目录，不会猜测或覆盖已有数据。");
        return new Transfer(h,files[0]);
    }
    static bool Table(LocalDb db,string table) {return db.Rows("SELECT 1 FROM sqlite_master WHERE type='table' AND name=?",table).Count>0;}
    static string[] Columns(LocalDb db,string table) {
        return db.Rows("PRAGMA table_info("+table+")").Select(c=>Val(c,"name")).ToArray();
    }
    static string Shape(LocalDb db) {
        var names=Columns(db,"threads");
        Require(new[]{"id","rollout_path","title","source","cwd","archived","sandbox_policy","approval_mode"}.All(names.Contains),"不支持此版本的会话表结构。");
        string version=Table(db,"_sqlx_migrations") ? Val(db.Rows("SELECT MAX(version) AS v FROM _sqlx_migrations WHERE success=1")[0],"v") : "-";
        return version+":"+String.Join("|",new[]{"threads","projects","project_roots","thread_spawn_edges","session_model_ids"}.Select(t=>t+":"+String.Join(",",Columns(db,t))));
    }
    static void CheckDir(string root,string home) {
        Require(root.Length>3 && !Under(root,home) && !Under(home,root) && !CI.Equals(root,Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)) &&
            !CI.Equals(root,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)) && !CI.Equals(root,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
            "请选择具体项目文件夹，不能使用整盘、桌面、文档、用户目录或 Codex 数据目录。");
        NoLink(root);
    }
    static string LogRel(string home,string file,string id) {
        string p=Abs(file);
        Require(Under(home,p) && p.Length>home.Length && HexId.IsMatch(id),"会话文件位于预期目录以外。");
        string rel=p.Substring(home.Length+1).Replace('\\','/');
        Require(Regex.IsMatch(rel,@"^(?:sessions/\d{4}/\d{2}/\d{2}|archived_sessions(?:/\d{4}/\d{2}/\d{2})?)/rollout-[0-9T._-]+-"+Regex.Escape(id)+@"\.jsonl$"),"会话路径或压缩格式不受支持。");
        return rel;
    }
    internal Bundle Scan(string root) {
        root=Abs(root);
        CheckDir(root,Home);
        Require(!Under(root,Db),"所选目录内包含 Codex 会话索引。请只选择具体项目。");
        Require(Directory.Exists(root),"所选项目目录不存在。");
        Require(!File.Exists(Path.Combine(root,".git")),"这里是关联工作树或子模块。请先将要保留的更改移回主仓库，再选普通项目目录。");
        var b=new Bundle {Home=Home,Root=root,Name=Path.GetFileName(root),State=Path.GetFileName(Db)};
        using(var db=new LocalDb(Db,false)) {
            db.Exec("BEGIN"); b.Schema=Shape(db);
            var matching=new HashSet<string>();
            if(Table(db,"project_roots")) {
                var roots=db.Rows("SELECT project_id,path FROM project_roots");
                foreach(var t in roots.Where(x=>CI.Equals(root,TryAbs(Val(x,"path"))))) matching.Add(Val(t,"project_id"));
                Require(matching.Count<=1,"多个本地项目共用这个路径，无法安全区分。请在 Codex 中逐条移交。");
                if(matching.Count==1) {
                    var key=matching.First();
                    Require(roots.Count(x=>Val(x,"project_id")==key)==1,"该项目关联了多个根目录。请用官方移交并单独备份所有关联文件夹。");
                    var name=db.Rows("SELECT name FROM projects WHERE id=?",key);
                    if(name.Count>0 && !String.IsNullOrWhiteSpace(Val(name[0],"name"))) b.Name=Val(name[0],"name");
                }
            }
            int outside=0,missing=0,other=0, external=0;
            var q=Columns(db,"threads").Contains("project_id") ? "SELECT id,cwd,project_id FROM threads" : "SELECT id,cwd FROM threads";
            foreach(var idx in db.Rows(q)) {
                string pid=Val(idx,"project_id"), cwd=TryAbs(Val(idx,"cwd")),id=Val(idx,"id");
                if(!String.IsNullOrEmpty(pid) && !matching.Contains(pid)) {if(CI.Equals(cwd,root)) other++;continue;}
                if(!CI.Equals(cwd,root) && !(matching.Contains(pid) && Under(root,cwd))) {
                    if(matching.Contains(pid)) outside++;
                    else if(Under(root,cwd)) other++;
                    continue;
                }
                Record r=db.Rows("SELECT * FROM threads WHERE id=?",id).Single();
                string path=TryAbs(Val(r,"rollout_path"));
                string rel;
                try {
                    rel=LogRel(Home,path,id);NoLink(path);
                    if(!File.Exists(path)) {missing++;continue;}
                } catch(InvalidDataException) {missing++;continue;}
                var chat=new Chat {Values=r,Log=rel};
                if(Table(db,"session_model_ids"))chat.Models=db.Rows("SELECT * FROM session_model_ids WHERE session_id=?",id);
                if(Table(db,"thread_attachments"))external+=db.Rows("SELECT id FROM thread_attachments WHERE thread_id=?",id).Count;
                b.Chats.Add(chat);
            }
            if(missing>0)b.Notices.Add("有 "+missing+" 条记录缺少可读的普通 JSONL，或路径不受支持，未包含。");
            if(outside>0)b.Notices.Add("有 "+outside+" 条对话位于所选目录以外的工作树，未包含。");
            if(other>0)b.Notices.Add("另有 "+other+" 条属于其他项目或独立子目录，未包含。");
            if(external>0)b.Notices.Add("有 "+external+" 项附件关联。不会复制外部文件或附件索引。");
            var ids=new HashSet<string>(b.Chats.Select(x=>x.Id()));
            if(Table(db,"thread_spawn_edges"))
                b.Edges=db.Rows("SELECT parent_thread_id,child_thread_id,status FROM thread_spawn_edges").Where(e=>ids.Contains(Val(e,"parent_thread_id"))&&ids.Contains(Val(e,"child_thread_id"))).ToList();
            b.Chats=b.Chats.OrderByDescending(x=>Val(x.Values,"updated_at")).ToList();
            db.Exec("COMMIT");
        }
        Require(b.Chats.Count>0,"没有匹配到可迁移的本地会话。请核对原项目的根目录，并确认已经在本机保存过聊天。\r\n"+String.Join("\r\n",b.Notices));
        foreach(string field in new[]{"creator_user_id","creator_account_id"})
            Require(b.Chats.Select(c=>Val(c.Values,field)).Where(s=>s!="").Distinct().Count()<=1,"当前目录匹配到多个用户或工作空间。为防止混入其他人的会话，已停止导出。");
        return b;
    }
    internal static string Key(Bundle b) {
        var data=Utf.GetBytes(Json().Serialize(b.Chats));
        return Pipe(new MemoryStream(data),Stream.Null,data.Length);
    }
    static string Pipe(Stream from,Stream to,long expected) {
        using(var sha=SHA256.Create()){
            byte[] buf=new byte[81920]; int n;long count=0;
            while((n=from.Read(buf,0,buf.Length))>0) {
                count+=n;Require(count<=expected,"文件大小变化或压缩包异常。"); sha.TransformBlock(buf,0,n,buf,0); to.Write(buf,0,n);
            }
            Require(count==expected,"文件不完整，请重新导出。"); sha.TransformFinalBlock(buf,0,0);
            return BitConverter.ToString(sha.Hash).Replace("-","");
        }
    }
    void Add(Bundle b,ZipArchive z,string real,string name) {
        FileInfo f=new FileInfo(real);
        var part=new Part {Path=name,Length=f.Length,Ticks=f.LastWriteTimeUtc.Ticks,Hidden=(f.Attributes&FileAttributes.Hidden)!=0};
        var entry=z.CreateEntry(name,CompressionLevel.Fastest);
        using(var s=File.Open(real,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var dst=entry.Open()) part.Hash=Pipe(s,dst,part.Length);
        b.Parts.Add(part);
        if(b.Parts.Count%100==0)Progress("已打包 "+b.Parts.Count+" 个文件");
    }
    void Walk(Bundle b,ZipArchive z,string dir,string prefix) {
        bool empty=true;
        foreach(var f in new DirectoryInfo(dir).EnumerateFileSystemInfos()) {
            CleanName(f.Name);
            string n=prefix+f.Name;
            Require((f.Attributes&FileAttributes.ReparsePoint)==0,"发现目录链接或云占位文件，为防止遗漏或越界已停止。\r\n"+f.FullName);
            Require(!Regex.IsMatch(f.Name,@"(?i)^(?:state|thread_history|logs)_\d+\.sqlite(?:-wal|-shm|-journal)?$") &&
                    !CI.Equals(f.Name,"project-migration-backups"),"发现可能属于 Codex 的私有数据库或索引备份，请另选具体项目。\r\n"+n);
            Require(!n.EndsWith("/.codex/auth.json",StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(n,@"(?i)/\.codex/(?:state_\d+\.sqlite|sessions|archived_sessions)$"),"发现嵌套的 Codex 账户数据，已停止导出。请仅选择项目。");
            if((f.Attributes&FileAttributes.Directory)!=0) Walk(b,z,f.FullName,n+"/");
            else Add(b,z,f.FullName,n);
            empty=false;
        }
        if(empty && prefix!="project/") b.Parts.Add(new Part {Path=prefix,Length=0});
    }
    internal void Export(Bundle b,string path) {
        path=Abs(path);NewOnly(path);
        Require(!Under(b.Root,path)&&!Under(Home,path)&&!Under(Path.GetDirectoryName(Db),path),"请将 ZIP 保存到项目和 Codex 数据目录之外。");
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        b.Parts.Clear();
        bool made=false;
        try {
            Progress("正在打包项目文件和原始会话…");
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                made=true;
                using(var z=new ZipArchive(fs,ZipArchiveMode.Create,false,Utf)) {
                    Walk(b,z,b.Root,"project/");
                    foreach(var c in b.Chats) {
                        string p=Inside(Home,c.Log);NoLink(p);Add(b,z,p,"history/"+c.Log);
                    }
                    var data=Utf.GetBytes(Json().Serialize(b));
                    using(var s=z.CreateEntry("manifest.json").Open())s.Write(data,0,data.Length);
                    using(var s=z.CreateEntry("manifest.sha256").Open()){
                        var bytes=Utf.GetBytes(Pipe(new MemoryStream(data),Stream.Null,data.Length));s.Write(bytes,0,bytes.Length);
                    }
                }
            }
            Progress("正在复核压缩包，请勿移除磁盘…");
            VerifyArchive(tmp);
            File.Move(tmp,path);made=false;
        } finally {if(made && File.Exists(tmp)) File.Delete(tmp);}
    }
    // Read the archive only. No local Codex installation or database is required.
    internal static Bundle VerifyArchive(string archive) {
        using(var z=OpenZip(Abs(archive))) {
            var v=Load(z);
            foreach(var a in v.Parts.Where(x=>x.Hash!=null)) Verify(z,a,Stream.Null);
            foreach(var c in v.Chats) {
                try {
                    using(var input=z.GetEntry("history/"+c.Log).Open())
                        LogMapper.Map(input,Stream.Null,c.Id(),v.Root,v.Root,v.Home,v.Home);
                } catch(InvalidDataException ex) {
                    throw new InvalidDataException("会话无法恢复，请核对它的原始项目目录。\r\n"+c.Id()+"\r\n"+ex.Message,ex);
                }
            }
            return v;
        }
    }
    internal static string VerificationSummary(Bundle bundle) {
        var files=bundle.Parts.Where(p=>p.Hash!=null).ToList();
        return "迁移包完整性校验通过\r\n\r\n项目文件  "+files.Count(p=>p.Path.StartsWith("project/",StringComparison.Ordinal))+
            " 个\r\n会话  "+bundle.Chats.Count+" 条（含归档 "+bundle.Chats.Count(c=>Val(c.Values,"archived")=="1")+
            " 条）\r\n解压后文件与会话共  "+files.Sum(p=>p.Length).ToString("N0")+" 字节"+
            "\r\n\r\n已核对清单、文件长度、SHA-256 和会话路径。未写入本机数据。"+
            "\r\n校验不能证明迁移包来源可信，也未检查目标机兼容性。";
    }
    static ZipArchive OpenZip(string file) {return ZipFile.Open(file,ZipArchiveMode.Read,Utf);}
    static void Verify(ZipArchive z,Part a,Stream output) {
        var e=z.GetEntry(a.Path);
        Require(e!=null && e.Length==a.Length,"缺少文件或长度不符："+a.Path);
        using(var src=e.Open()) Require(Pipe(src,output,a.Length)==a.Hash,"文件校验失败："+a.Path);
    }
    static byte[] ReadSmall(ZipArchive z,string name,int max) {
        var e=z.GetEntry(name);
        Require(e!=null && e.Length>0 && e.Length<=max,"迁移清单不完整或过大。");
        using(var s=e.Open())using(var ms=new MemoryStream()) {Pipe(s,ms,e.Length);return ms.ToArray();}
    }
    static Bundle Load(ZipArchive z) {
        var data=ReadSmall(z,"manifest.json",128*1024*1024);
        Require(Utf.GetString(ReadSmall(z,"manifest.sha256",64))==Pipe(new MemoryStream(data),Stream.Null,data.Length),"迁移清单校验失败。");
        var b=Json().Deserialize<Bundle>(Utf.GetString(data));
        Require(b!=null && b.Format=="CodexSingleProject/1" && b.Chats!=null && b.Chats.Count>0,"请选择本工具导出的迁移包。");
        Require(Abs(b.Root)==b.Root && Abs(b.Home)==b.Home && b.Root.Length>3,"源路径不合法。");
        CleanName(Path.GetFileName(b.Root));
        var entries=new HashSet<string>(z.Entries.Select(e=>e.FullName),CI);
        Require(entries.Count==z.Entries.Count,"压缩包内存在重复项。");
        entries.Remove("manifest.json");entries.Remove("manifest.sha256");
        var ids=new HashSet<string>();
        var logs=new HashSet<string>();
        foreach(var c in b.Chats) {
            Require(ids.Add(c.Id()) && HexId.IsMatch(c.Id()) && Under(b.Root,Abs(Val(c.Values,"cwd"))),"会话重复或不属于该项目。");
            Require(LogRel(b.Home,Val(c.Values,"rollout_path"),c.Id())==c.Log && logs.Add("history/"+c.Log),"会话路径异常。");
            Require(c.Models.All(m=>Val(m,"session_id")==c.Id()),"会话关联数据不一致。");
        }
        foreach(var a in b.Parts) {
            if(a.Path.StartsWith("project/",StringComparison.Ordinal)){
                string rel=a.Path.Substring(8); Inside(b.Root,rel.TrimEnd('/'));
                if(rel.EndsWith("/")) {Require(a.Hash==null && a.Length==0,"目录清单异常。");continue;}
            } else Require(logs.Remove(a.Path),"会话文件不在清单中。");
            Require(entries.Remove(a.Path)&&!String.IsNullOrEmpty(a.Hash)&&a.Length>=0,"文件清单不匹配。");
        }
        Require(logs.Count==0 && entries.Count==0 && b.Edges.All(e=>ids.Contains(Val(e,"parent_thread_id"))&&ids.Contains(Val(e,"child_thread_id"))),"清单有缺失或额外文件。");
        return b;
    }
    internal static Bundle Preview(string archive) { using(var z=OpenZip(Abs(archive)))return Load(z); }
    static void Insert(LocalDb db,string table,Record row) {
        // The table comes from the program. Every column name comes from the local schema.
        var cols=Columns(db,table);
        Require(cols.Length>0 && cols.Length==row.Count && cols.All(k=>Regex.IsMatch(k,@"^[a-zA-Z0-9_]+$") && row.ContainsKey(k)),
            "表结构不匹配，未合并："+table);
        db.Exec("INSERT INTO "+table+" ("+String.Join(",",cols.Select(s=>"\""+s+"\""))+") VALUES ("+
            String.Join(",",cols.Select(k=>"?"))+")",cols.Select(k=>row[k]).ToArray());
    }
    static void CheckDb(LocalDb db,Bundle b,string dest) {
        Require(Shape(db)==b.Schema,"两台电脑的会话数据库结构不同。请将两边更新到同一版本，各运行一次后退出，再重新导出和导入。");
        var userIds=new HashSet<string>();
        var accountIds=new HashSet<string>();
        foreach(var c in b.Chats) {
            Require(db.Rows("SELECT id FROM threads WHERE id=?",c.Id()).Count==0,"目标已有相同会话，整批停止，未覆盖。\r\n"+c.Id());
            if(Val(c.Values,"creator_user_id")!="")userIds.Add(Val(c.Values,"creator_user_id"));
            if(Val(c.Values,"creator_account_id")!="")accountIds.Add(Val(c.Values,"creator_account_id"));
        }
        Require(userIds.Count<=1 && accountIds.Count<=1,"源项目涉及多个用户或工作空间，请分别在原应用检查，未写入。");
        foreach(string key in new[]{"creator_user_id","creator_account_id"}) {
            var val=key=="creator_user_id"?userIds:accountIds;
            if(val.Count==0)continue;
            var known=db.Rows("SELECT DISTINCT "+key+" AS identity_value FROM threads WHERE "+key+" IS NOT NULL AND "+key+"<>''");
            Require(known.Count==0 || known.Any(x=>val.Contains(Val(x,"identity_value"))),"已有会话的账号或工作空间与迁移包不符。");
        }
        if(Table(db,"project_roots"))
            foreach(var row in db.Rows("SELECT path FROM project_roots")) {
                string old=TryAbs(Val(row,"path"));
                Require(old.Length<=3 || (!Under(old,dest) && !Under(dest,old)),"目标与已登记的项目目录重叠，请换一个独立路径。");
            }
        foreach(var x in db.Rows("SELECT DISTINCT cwd FROM threads")) {
            var old=TryAbs(Val(x,"cwd"));
            Require(!Under(dest,old) && (old.Length<=3 || !Under(old,dest)),"目标与已有会话的工作目录重叠，请换一个独立路径。");
        }
    }
    static void CheckSqlite(LocalDb db) {
        var check=db.Rows("PRAGMA quick_check(1)");
        Require(check.Count==1 && Convert.ToString(check[0].Values.First())=="ok","索引未通过 SQLite 一致性检查。");
    }
    static string Version(LocalDb db) {return Convert.ToString(db.Rows("PRAGMA data_version")[0].Values.First());}
    static string NewProject(LocalDb db,Bundle b,string dest) {
        if(!Table(db,"projects")||!Table(db,"project_roots")||!Columns(db,"threads").Contains("project_id")) return null;
        string id=Guid.NewGuid().ToString();
        long ms=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var name=b.Name;
        if(String.IsNullOrWhiteSpace(name))name=Path.GetFileName(dest);
        if(db.Rows("SELECT id FROM projects WHERE name=?",name).Count>0)name+="（迁入 "+DateTime.Now.ToString("MMdd-HHmmss")+"）";
        db.Exec("INSERT INTO projects(id,name,metadata,position,created_at_ms,updated_at_ms) SELECT ?,?,'{}',COALESCE(MAX(position),-1)+1,?,? FROM projects",id,name,ms,ms);
        db.Exec("INSERT INTO project_roots(project_id,position,path) VALUES (?,0,?)",id,dest);
        return id;
    }
    void AddRows(LocalDb db,Bundle b,string dest) {
        string pid=NewProject(db,b,dest);
        var ids=new HashSet<string>(b.Chats.Select(c=>c.Id()));
        long before=Convert.ToInt64(db.Rows("SELECT COUNT(*) AS n FROM threads")[0]["n"]);
        foreach(var c in b.Chats) {
            var r=new Record(c.Values);
            string old=Val(r,"cwd");
            r["cwd"]=(old.StartsWith(@"\\?\") ? @"\\?\" : "")+dest+Abs(old).Substring(b.Root.Length);
            r["rollout_path"]=Inside(Home,c.Log);
            if(r.ContainsKey("project_id"))r["project_id"]=pid;
            foreach(var key in new[]{"thread_section_id","section_position","section_entered_at_ms"})
                if(r.ContainsKey(key)) r[key]=null;
            if(r.ContainsKey("is_pinned"))r["is_pinned"]=0;
            if(r.ContainsKey("attached_thread_parent_id") && !ids.Contains(Val(r,"attached_thread_parent_id")))r["attached_thread_parent_id"]=null;
            // Do not grant the new computer any broad access from the old one.
            r["approval_mode"]="on-request";
            r["sandbox_policy"]="{\"type\":\"read-only\"}";
            Insert(db,"threads",r);
            foreach(var model in c.Models) Insert(db,"session_model_ids",model);
            var actual=db.Rows("SELECT cwd,rollout_path FROM threads WHERE id=?",c.Id()).Single();
            Require(Val(actual,"cwd")==Val(r,"cwd") && Val(actual,"rollout_path")==Val(r,"rollout_path"),"写入后会话路径不符。");
        }
        foreach(var e in b.Edges) Insert(db,"thread_spawn_edges",e);
        Require(Convert.ToInt64(db.Rows("SELECT COUNT(*) AS n FROM threads")[0]["n"])==before+b.Chats.Count,"会话总数不符合预期。");
    }
    static void CheckSpace(string dir,long size) {
        var drive=new DriveInfo(Path.GetPathRoot(dir));
        Require(drive.AvailableFreeSpace>size+32L*1024*1024,"磁盘空间不足："+drive.Name);
    }
    internal string Import(string archive,string dest,Action checkClosed, string reviewedHash) {
        dest=Abs(dest);
        CleanName(Path.GetFileName(dest)); CheckDir(dest,Home); NewOnly(dest);
        string parent=Path.GetDirectoryName(dest);
        Require(Directory.Exists(parent),"请选择已存在的上级目录，并为项目指定一个新文件夹名。");
        using(var z=OpenZip(Abs(archive))) {
            Bundle b=Load(z);
            Require(Utf.GetString(ReadSmall(z,"manifest.sha256",64))==reviewedHash,"迁移包与刚才预览的版本不同，请重新预览。");
            Require(Path.GetFileName(Db)==b.State,"两台电脑使用的索引版本不同，未写入。");
            checkClosed();
            using(var db=new LocalDb(Db,false)){CheckDb(db,b,dest); CheckSqlite(db);}
            foreach(var c in b.Chats)NewOnly(Inside(Home,c.Log));
            long all=b.Parts.Sum(a=>a.Length);
            long logs=b.Parts.Where(a=>a.Path.StartsWith("history/")).Sum(a=>a.Length);
            CheckSpace(parent,all);
            CheckSpace(Home,checked(logs*2+new FileInfo(Db).Length*2+(Path.GetPathRoot(dest)==Path.GetPathRoot(Home)?all:0L)));
            CheckSpace(BackupParent,new FileInfo(Db).Length*2);
            string tag=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,10);
            string stage=Path.Combine(parent,".cx-"+Guid.NewGuid().ToString("N").Substring(0,12));
            string backup=Inside(BackupParent,tag);
            Require(!Under(backup,dest)&&!Under(dest,backup),"项目与备份路径重叠。");
            string staging=Inside(Home,"project-migration-staging-"+tag);
            NewOnly(backup);NewOnly(staging);NewOnly(stage);
            List<string> moved=new List<string>();
            bool committed=false,published=false;
            try {
                Directory.CreateDirectory(stage);Directory.CreateDirectory(staging);
                Progress("正在核验文件并恢复到新目录…");
                int n=0;
                foreach(var a in b.Parts.Where(p=>p.Path.StartsWith("project/",StringComparison.Ordinal))) {
                    var path=Inside(stage,a.Path.Substring(8).TrimEnd('/'));
                    if(a.Hash==null) {Directory.CreateDirectory(path);continue;}
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var dst=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) Verify(z,a,dst);
                    File.SetLastWriteTimeUtc(path,new DateTime(a.Ticks,DateTimeKind.Utc));
                    if(a.Hidden)File.SetAttributes(path,File.GetAttributes(path)|FileAttributes.Hidden);
                    if(++n%100==0)Progress("已校验 "+n+" 个项目文件");
                }
                var pending=new Dictionary<string,string>();
                var parts=b.Parts.Where(a=>a.Path.StartsWith("history/")).ToDictionary(a=>a.Path);
                foreach(var c in b.Chats) {
                    Progress("核对会话 "+(pending.Count+1)+" / "+b.Chats.Count);
                    var output=Inside(staging,c.Id()+".jsonl");
                    var log=parts["history/"+c.Log];
                    Verify(z,log,Stream.Null);
                    using(var input=z.GetEntry(log.Path).Open())
                    using(var dst=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        LogMapper.Map(input,dst,c.Id(),b.Root,dest,b.Home,Home);
                    pending.Add(output,Inside(Home,c.Log));
                }
                checkClosed();
                Progress("正在备份本机索引…");
                Directory.CreateDirectory(backup);
                using(var db=new LocalDb(Db,true)) {
                    var v=Version(db);
                    db.Backup(Path.Combine(backup,Path.GetFileName(Db)));
                    File.WriteAllText(Path.Combine(backup,"本次导入.txt"),"导入前的索引快照，包含本机其他项目的私密信息，请勿分享。不要直接覆盖正在使用的数据库。\r\n目标项目："+dest+"\r\n原始索引："+Db+"\r\n计划新增的会话文件：\r\n"+String.Join("\r\n",pending.Values),Utf);
                    checkClosed();
                    db.Exec("BEGIN IMMEDIATE");
                    try {
                        Require(Version(db)==v,"备份期间索引被其他程序修改，请退出 Codex 后重试。");
                        CheckDb(db,b,dest);NewOnly(dest);
                        Progress("正在添加新会话并检查索引…");
                        AddRows(db,b,dest);
                        CheckSqlite(db);
                        foreach(var pair in pending) {
                            NewOnly(pair.Value); Directory.CreateDirectory(Path.GetDirectoryName(pair.Value));
                            File.Move(pair.Key,pair.Value);moved.Add(pair.Value);
                        }
                        Directory.Move(stage,dest);published=true;
                        db.Exec("COMMIT");committed=true;
                    } catch {
                        try {db.Exec("ROLLBACK");}catch{}
                        throw;
                    }
                }
            } catch(Exception ex) {
                string notes="";
                if(!committed) {
                    foreach(var log in moved) {
                        try {File.Delete(log);} catch {notes+="\r\n请核查未移除的新增会话副本："+log;}
                    }
                    if(published)notes+="\r\n项目文件已保留在 "+dest+"。重新导入请改用新目录。";
                }
                if(Directory.Exists(backup))notes+="\r\n索引备份目录："+backup;
                if(Directory.Exists(stage))notes+="\r\n未完成的项目副本："+stage;
                throw new InvalidOperationException(ex.Message+notes,ex);
            } finally {
                foreach(var c in b.Chats) {
                    string path=Inside(staging,c.Id()+".jsonl");
                    try {if(File.Exists(path))File.Delete(path);}catch{}
                }
                try {if(Directory.Exists(staging))Directory.Delete(staging,false);}catch{}
            }
            return backup;
        }
    }
    internal static string ManifestHash(string archive) {
        using(var z=OpenZip(Abs(archive)))return Utf.GetString(ReadSmall(z,"manifest.sha256",64));
    }
}
