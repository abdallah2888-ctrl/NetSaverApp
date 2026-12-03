using System.Diagnostics;
using System.Text;
using System.Windows.Forms;

namespace NetSaver;

static class Util
{
    static readonly EnumerationOptions Opt = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public static int Exec(string file, string args, int timeoutMs = 20000)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args)
            { CreateNoWindow = true, UseShellExecute = false });
            if (p == null) return -1;
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -2; }
            return p.ExitCode;
        }
        catch { return -1; }
    }

    public static string ExecOut(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            string o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(60000);
            return o;
        }
        catch { return ""; }
    }

    public static string FormatSize(long b)
    {
        if (b >= 1L << 30) return $"{b / 1073741824.0:F2} GB";
        if (b >= 1L << 20) return $"{b / 1048576.0:F1} MB";
        return $"{b / 1024.0:F0} KB";
    }

    public static long DirSize(string path)
    {
        long t = 0;
        try
        {
            if (!Directory.Exists(path)) return 0;
            foreach (var f in Directory.EnumerateFiles(path, "*", Opt))
            {
                try { t += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return t;
    }

    // يحذف محتويات المجلد فقط (لا المجلد نفسه) ويتخطى الملفات المستخدمة
    public static long DeleteContents(string path)
    {
        long freed = 0;
        if (!Directory.Exists(path)) return 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(path, "*", Opt).ToList())
            {
                try
                {
                    var fi = new FileInfo(f);
                    long len = fi.Length;
                    fi.Attributes = FileAttributes.Normal;
                    fi.Delete();
                    freed += len;
                }
                catch { }
            }
            foreach (var d in Directory.EnumerateDirectories(path, "*", Opt).OrderByDescending(x => x.Length).ToList())
            {
                try { Directory.Delete(d, false); } catch { }
            }
        }
        catch { }
        return freed;
    }

    public static bool Ask(string msg, bool warn = false) =>
        MessageBox.Show(msg, "NetSaver", MessageBoxButtons.YesNo,
            warn ? MessageBoxIcon.Warning : MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2,
            MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading) == DialogResult.Yes;
}
