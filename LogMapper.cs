using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Only rewrite string tokens at known, structural JSON paths. Never serialize
// the log through a DOM: a transcript can contain huge integers, tool calls
// and messages with the exact same path as the working directory.
internal static class LogMapper
{
    internal static void Map(Stream source, Stream destination, string threadId,
        string oldRoot, string newRoot, string oldHome, string newHome)
    {
        var map = new Paths(oldRoot, newRoot, oldHome, newHome);
        var utf8 = new UTF8Encoding(false, true);
        using (var reader = new StreamReader(source, utf8, false, 32768, true))
        using (var writer = new StreamWriter(destination, utf8, 32768, true))
        {
            // Preserve CRLF/LF, an optional BOM and an unterminated last record.
            var chunk = new char[16384];
            var line = new StringBuilder();
            int count, number = 0;
            while ((count = reader.Read(chunk, 0, chunk.Length)) != 0)
            {
                int from = 0;
                for (int i = 0; i < count; i++)
                {
                    if (chunk[i] != '\n') continue;
                    line.Append(chunk, from, i - from);
                    writer.Write(Rewrite(line.ToString(), ++number, map, threadId));
                    writer.Write('\n');
                    line.Clear();
                    from = i + 1;
                }
                line.Append(chunk, from, count - from);
            }
            if (line.Length > 0) writer.Write(Rewrite(line.ToString(), ++number, map, threadId));
            if (number == 0) throw new InvalidDataException("会话文件为空，请重新导出。");
        }
    }

    private static string Rewrite(string text, int number, Paths paths, string threadId)
    {
        if (number > 1 && text.IndexOf("\"session_meta\"", StringComparison.Ordinal) < 0
            && text.IndexOf("\"turn_context\"", StringComparison.Ordinal) < 0
            && text.IndexOf("\"thread_settings_applied\"", StringComparison.Ordinal) < 0
            && text.IndexOf("\"world_state\"", StringComparison.Ordinal) < 0
            && text.IndexOf("\\u", StringComparison.Ordinal) < 0) return text;
        try
        {
            return new Record(text, paths).Rewrite(number == 1, threadId);
        }
        catch (FormatException)
        {
            throw new InvalidDataException("会话第 " + number + " 行的 JSON 结构无效，请从原电脑重新导出。");
        }
    }

    private sealed class Paths
    {
        private readonly string from, to, originalHome, targetHome;
        internal Paths(string oldRoot, string newRoot, string oldHome, string newHome)
        {
            from = Plain(oldRoot).TrimEnd('\\');
            to = Plain(newRoot).TrimEnd('\\');
            originalHome = Plain(oldHome).TrimEnd('\\');
            targetHome = Plain(newHome).TrimEnd('\\');
            if (!ValidRoot(from) || !ValidRoot(to) || Inside(originalHome, from) || Inside(targetHome, to))
                throw new InvalidDataException("请指定独立的项目文件夹，不能使用磁盘根目录、Codex 数据目录或其上级目录。");
        }
        private static string Plain(string input)
        {
            string path = (input ?? "").Replace('/', '\\');
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path.Substring(8);
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path.Substring(4);
            return path;
        }
        private static bool ValidRoot(string root)
        {
            if (DotSegments(root)) return false;
            if (root.StartsWith(@"\\", StringComparison.Ordinal))
                return root.Length > 2 && root.Substring(2).Split('\\').Length >= 3;
            return root.Length > 3 && char.IsLetter(root[0]) && root[1] == ':' && root[2] == '\\';
        }
        private static bool DotSegments(string path)
        {
            foreach (string part in path.Split('\\'))
            {
                string s = part.TrimEnd(' ');
                if (s == "." || s == "..") return true;
            }
            return false;
        }
        private static bool Inside(string path, string root)
        {
            return root.Length > 0 && (path.Equals(root, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase));
        }
        internal string Move(string value)
        {
            string path = Plain(value);
            if (!Inside(path, from) || DotSegments(path)) return null;
            if (from == to) return value;
            string mapped = to + path.Substring(from.Length);
            if (value.Replace('/', '\\').StartsWith(@"\\?\", StringComparison.Ordinal))
                mapped = mapped.StartsWith(@"\\", StringComparison.Ordinal)
                    ? @"\\?\UNC\" + mapped.Substring(2) : @"\\?\" + mapped;
            return value.IndexOf('\\') < 0 ? mapped.Replace('\\', '/') : mapped;
        }
    }

    private sealed class Record
    {
        // Validate JSON spelling without converting large numbers to .NET numeric types.
        private static readonly Regex Primitive = new Regex(
            @"\G(?:true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)",
            RegexOptions.CultureInvariant);
        private readonly string s;
        private readonly Paths paths;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        private readonly StringBuilder output = new StringBuilder();
        private int pos, copied;
        private string type, id, sessionId, eventType;
        private bool hasCwd, header;
        internal Record(string text, Paths mapping) { s = text; paths = mapping; }
        internal string Rewrite(bool first, string expected)
        {
            header = first;
            if (s.Length != 0 && s[0] == '\ufeff') pos++;
            Read("", 0);
            White();
            if (pos != s.Length) throw new FormatException();
            if (first)
            {
                if (type != "session_meta" || String.IsNullOrWhiteSpace(expected)
                    || !String.Equals(id ?? sessionId, expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("会话首行缺少有效的 session_meta 或编号与所选会话不符，请核对原始会话文件。");
                if (!hasCwd)
                    throw new InvalidDataException("会话首行的 cwd 缺失或不在原项目目录中，请核对项目路径。其他工作树中的会话需单独迁移。");
            }
            if (copied == 0 || (type != "session_meta" && type != "turn_context" && type != "world_state"
                && !(type=="event_msg" && eventType=="thread_settings_applied"))) return s;
            return output.Append(s, copied, s.Length - copied).ToString();
        }
        // Never match nested tool arguments, keys containing '.' or free text.
        private static bool IsPath(string key)
        {
            switch (key)
            {
                case "payload.cwd":
                case "payload.state.environments.environments.local.cwd":
                case "payload.thread_settings.cwd":
                case "payload.thread_settings.runtime_workspace_roots":
                case "payload.thread_settings.runtime_workspace_roots.path":
                case "payload.project_root":
                case "payload.runtime_workspace_roots":
                case "payload.runtime_workspace_roots.path":
                case "payload.sandbox_policy.writable_roots":
                case "payload.sandbox_policy.readable_roots":
                case "payload.sandbox_policy.read_only_access.readable_roots":
                case "payload.sandbox_policy.read_only_access.restricted.readable_roots":
                case "payload.file_system_sandbox_policy.entries.path":
                case "payload.file_system_sandbox_policy.entries.path.path":
                case "payload.permission_profile.file_system.entries.path":
                case "payload.permission_profile.file_system.entries.path.path":
                case "payload.permission_profile.file_system.entries.path.value.source":
                case "payload.permissions.file_system.entries.path":
                case "payload.permissions.file_system.entries.path.path":
                    return true;
                default: return false;
            }
        }
        private void Read(string key, int depth)
        {
            if (depth > 128) throw new FormatException();
            White();
            if (pos >= s.Length) throw new FormatException();
            char c = s[pos];
            if (key == "" && c != '{') throw new FormatException();
            if (header && ((key == "payload" && c != '{') ||
                ((key == "type" || key == "payload.id" || key == "payload.cwd") && c != '"')))
                throw new FormatException();
            int start = pos;
            // Old machine approvals and writable path grants are not portable.
            if (key=="payload.thread_settings.permission_profile" || key=="payload.thread_settings.approval_policy") {
                Read(null,depth+1);
                output.Append(s,copied,start-copied).Append(key.EndsWith("approval_policy",StringComparison.Ordinal)
                    ? "\"on-request\"" : "{\"type\":\"managed\",\"file_system\":{\"type\":\"restricted\",\"entries\":[{\"path\":{\"type\":\"special\",\"value\":{\"kind\":\"root\"}},\"access\":\"read\"}]},\"network\":\"restricted\"}");
                copied=pos;
                return;
            }
            if (c == '{' || c == '[')
            {
                bool obj = c == '{';
                char end = obj ? '}' : ']';
                // Arrays have no key of their own. Retain the path only for
                // actual lists in the session schema, never for an id or cwd.
                if (!obj && key != null && key != "payload.runtime_workspace_roots" && key != "payload.thread_settings.runtime_workspace_roots"
                    && !key.EndsWith(".entries", StringComparison.Ordinal)
                    && !key.EndsWith(".writable_roots", StringComparison.Ordinal)
                    && !key.EndsWith(".readable_roots", StringComparison.Ordinal))
                    key = null;
                pos++;
                if (Take(end)) return;
                HashSet<string> seen = obj && (key == "" || key == "payload") ? new HashSet<string>() : null;
                do
                {
                    string child = key;
                    if (obj)
                    {
                        White();
                        string name = Quoted(true);
                        if (seen != null && !seen.Add(name)) throw new FormatException();
                        if (!Take(':')) throw new FormatException();
                        child = key == null || name.Length == 0 || name.IndexOf('.') >= 0 ? null
                            : (key.Length == 0 ? name : key + "." + name);
                    }
                    Read(child, depth + 1);
                } while (Take(','));
                if (!Take(end)) throw new FormatException();
                return;
            }
            if (c != '"')
            {
                Match token = Primitive.Match(s, pos);
                if (!token.Success) throw new FormatException();
                pos += token.Length;
                return;
            }
            bool path = IsPath(key);
            string value = Quoted(path || key == "type" || key == "payload.type" || key == "payload.id" || key == "payload.session_id");
            if (key == "type") type = value;
            else if (key == "payload.type") eventType=value;
            else if (key == "payload.id") id = value;
            else if (key == "payload.session_id") sessionId = value;
            else if (path)
            {
                string mapped = paths.Move(value);
                if (key == "payload.cwd") hasCwd = mapped != null;
                if (mapped != null && mapped != value)
                {
                    output.Append(s, copied, start - copied).Append(json.Serialize(mapped));
                    copied = pos;
                }
            }
        }
        private string Quoted(bool decode)
        {
            int start = pos;
            if (pos >= s.Length || s[pos++] != '"') throw new FormatException();
            while (pos < s.Length)
            {
                char c = s[pos++];
                if (c == '\\')
                {
                    if (pos >= s.Length) throw new FormatException();
                    char escape = s[pos++];
                    if (escape == 'u')
                    {
                        for (int i = 0; i < 4; i++)
                            if (pos >= s.Length || !Uri.IsHexDigit(s[pos++])) throw new FormatException();
                    }
                    else if ("\"\\/bfnrt".IndexOf(escape) < 0) throw new FormatException();
                    continue;
                }
                if (c < 32) throw new FormatException();
                if (c == '"')
                {
                    if (!decode) return null;
                    try { return json.Deserialize<string>(s.Substring(start, pos - start)); }
                    catch (ArgumentException) { throw new FormatException(); }
                    catch (InvalidOperationException) { throw new FormatException(); }
                }
            }
            throw new FormatException();
        }
        private void White() { while (pos < s.Length && " \t\r\n".IndexOf(s[pos]) >= 0) pos++; }
        private bool Take(char ch)
        {
            White();
            if (pos >= s.Length || s[pos] != ch) return false;
            pos++;
            return true;
        }
    }
}
