using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Narrow binding for the SQLite library shipped with Windows. Each operation
// uses a single parameterized statement; no SQLite binaries travel in the package.
internal sealed class LocalDb : IDisposable
{
    private const string Dll = "winsqlite3.dll";
    private const CallingConvention C = CallingConvention.Cdecl;
    private const DllImportSearchPath SystemOnly = DllImportSearchPath.System32;
    private const int ReadOnly = 1, ReadWrite = 2, Row = 100, Done = 101, Busy = 5, Locked = 6;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly IntPtr Transient = new IntPtr(-1);
    private static readonly byte[] Main = Z("main");
    private IntPtr handle;

    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_close_v2(IntPtr db);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_busy_timeout(IntPtr db, int milliseconds);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int count, out IntPtr statement, IntPtr tail);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_finalize(IntPtr statement);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_step(IntPtr statement);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_bind_parameter_count(IntPtr statement);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_bind_null(IntPtr statement, int position);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_bind_int64(IntPtr statement, int position, long value);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_bind_double(IntPtr statement, int position, double value);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_bind_text(IntPtr statement, int position, byte[] bytes, int count, IntPtr destructor);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_bind_blob(IntPtr statement, int position, byte[] bytes, int count, IntPtr destructor);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_column_count(IntPtr statement);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern IntPtr sqlite3_column_name(IntPtr statement, int column);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_column_type(IntPtr statement, int column);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern long sqlite3_column_int64(IntPtr statement, int column);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern double sqlite3_column_double(IntPtr statement, int column);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern IntPtr sqlite3_column_blob(IntPtr statement, int column);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_column_bytes(IntPtr statement, int column);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern IntPtr sqlite3_backup_init(IntPtr dest, byte[] destName, IntPtr source, byte[] sourceName);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_backup_step(IntPtr backup, int pages);
    [DefaultDllImportSearchPaths(SystemOnly), DllImport(Dll, CallingConvention = C)]
    private static extern int sqlite3_backup_finish(IntPtr backup);

    private static byte[] Z(string value)
    {
        return Utf8.GetBytes(value + "\0");
    }

    private static byte[] Bytes(IntPtr p, int length)
    {
        byte[] result = new byte[length];
        if (length > 0) Marshal.Copy(p, result, 0, length);
        return result;
    }

    private static string FromZ(IntPtr p)
    {
        if (p == IntPtr.Zero) return "";
        int length = 0;
        while (Marshal.ReadByte(p, length) != 0) length++;
        return Utf8.GetString(Bytes(p, length));
    }

    private void Check(int code)
    {
        if (code == 0) return;
        string error = handle == IntPtr.Zero ? "" : FromZ(sqlite3_errmsg(handle));
        throw new InvalidOperationException("SQLite (" + code + ") " + error);
    }

    internal LocalDb(string existingPath, bool write)
    {
        string path = Path.GetFullPath(existingPath);
        if (!File.Exists(path)) throw new FileNotFoundException("找不到本地数据库。", path);
        try
        {
            // Never use SQLITE_OPEN_CREATE here.
            Check(sqlite3_open_v2(Z(path), out handle, write ? ReadWrite : ReadOnly, IntPtr.Zero));
            Check(sqlite3_busy_timeout(handle, 5000));
            Exec("PRAGMA trusted_schema=OFF");
            if (write) Exec("PRAGMA foreign_keys=ON");
            else Exec("PRAGMA query_only=ON");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero) return;
        IntPtr db = handle;
        handle = IntPtr.Zero;
        sqlite3_close_v2(db);
    }

    private void Bind(IntPtr st, int position, object value)
    {
        if (value == null || value is DBNull)
            Check(sqlite3_bind_null(st, position));
        else if (value is string)
        {
            byte[] bytes = Z((string)value);
            Check(sqlite3_bind_text(st, position, bytes, bytes.Length - 1, Transient));
        }
        else if (value is byte[])
        {
            byte[] bytes = (byte[])value;
            Check(sqlite3_bind_blob(st, position, bytes.Length == 0 ? new byte[1] : bytes, bytes.Length, Transient));
        }
        else if (value is double || value is float || value is decimal)
            Check(sqlite3_bind_double(st, position, Convert.ToDouble(value)));
        else
            Check(sqlite3_bind_int64(st, position, Convert.ToInt64(value)));
    }

    private static object Column(IntPtr st, int i)
    {
        switch (sqlite3_column_type(st, i))
        {
            case 1: return sqlite3_column_int64(st, i);
            case 2: return sqlite3_column_double(st, i);
            case 3: return Utf8.GetString(Bytes(sqlite3_column_text(st, i), sqlite3_column_bytes(st, i)));
            case 4: return Bytes(sqlite3_column_blob(st, i), sqlite3_column_bytes(st, i));
            case 5: return null;
            default: throw new InvalidDataException("无法识别的 SQLite 数据类型。");
        }
    }

    private void Run(string sql, object[] args, List<Dictionary<string, object>> rows)
    {
        if (handle == IntPtr.Zero) throw new ObjectDisposedException("LocalDb");
        if (String.IsNullOrWhiteSpace(sql) || sql.IndexOf('\0') >= 0)
            throw new ArgumentException("SQL 语句为空或包含空字符。");
        if (args == null) args = new object[] { null };
        IntPtr st;
        Check(sqlite3_prepare_v2(handle, Z(sql), -1, out st, IntPtr.Zero));
        if (st == IntPtr.Zero) throw new ArgumentException("缺少 SQL 语句。");
        try
        {
            if (args.Length != sqlite3_bind_parameter_count(st))
                throw new ArgumentException("SQL 参数数量不匹配。");
            for (int i = 0; i < args.Length; i++) Bind(st, i + 1, args[i]);
            string[] names = null;
            int status;
            while ((status = sqlite3_step(st)) == Row)
            {
                if (rows == null) continue;
                if (names == null)
                {
                    names = new string[sqlite3_column_count(st)];
                    for (int i = 0; i < names.Length; i++) names[i] = FromZ(sqlite3_column_name(st, i));
                }
                var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < names.Length; i++) row.Add(names[i], Column(st, i));
                rows.Add(row);
            }
            if (status != Done) Check(status);
        }
        finally { sqlite3_finalize(st); }
    }

    internal List<Dictionary<string, object>> Rows(string sql, params object[] args)
    {
        var result = new List<Dictionary<string, object>>();
        Run(sql, args, result);
        return result;
    }

    internal void Exec(string sql, params object[] args)
    {
        Run(sql, args, null);
    }

    // Call before beginning a write transaction. SQLite's backup API includes
    // committed WAL pages. Publish only a checked, closed, single-file snapshot.
    internal void Backup(string newDbPath)
    {
        if (handle == IntPtr.Zero) throw new ObjectDisposedException("LocalDb");
        string final = Path.GetFullPath(newDbPath);
        if (File.Exists(final) || File.Exists(final + "-wal") || File.Exists(final + "-shm") ||
            File.Exists(final + "-journal") || Directory.Exists(final))
            throw new IOException("备份路径已存在，请选择新的位置。");
        string temp = Path.Combine(Path.GetDirectoryName(final), Guid.NewGuid().ToString("N") + ".tmp");
        using (new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        try
        {
            using (var dest = new LocalDb(temp, true))
            {
                IntPtr backup = sqlite3_backup_init(dest.handle, Main, handle, Main);
                if (backup == IntPtr.Zero)
                    throw new IOException("无法初始化 SQLite 备份。" + FromZ(sqlite3_errmsg(dest.handle)));
                int status, finish;
                try
                {
                    Stopwatch elapsed = Stopwatch.StartNew();
                    while (true)
                    {
                        status = sqlite3_backup_step(backup, -1);
                        if ((status != Busy && status != Locked) || elapsed.ElapsedMilliseconds >= 5000) break;
                        Thread.Sleep(60);
                    }
                }
                finally { finish = sqlite3_backup_finish(backup); }
                if (status != Done)
                    throw new IOException("SQLite 备份失败 (" + status + ") " + FromZ(sqlite3_errmsg(dest.handle)));
                dest.Check(finish);
                var check = dest.Rows("PRAGMA quick_check(1)");
                if (check.Count != 1 || !check[0].ContainsValue("ok"))
                    throw new InvalidDataException("数据库备份未通过完整性检查。");
            }
            if (File.Exists(temp + "-wal") && new FileInfo(temp + "-wal").Length > 0)
                throw new IOException("数据库备份未完成写入。");
            File.Move(temp, final);
        }
        finally
        {
            foreach (string suffix in new string[] { "", "-journal", "-wal", "-shm" })
            {
                try { File.Delete(temp + suffix); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
