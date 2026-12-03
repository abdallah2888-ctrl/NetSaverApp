using Microsoft.Win32;
using System.Windows.Forms;

namespace NetSaver;

class StartupPage : ListPage
{
    sealed class Item
    {
        public RegistryKey Root;
        public string Approved = "";
        public string Name = "";
        public string Cmd = "";
        public bool Disabled;
        public override string ToString()
        {
            string c = Cmd.Length > 80 ? Cmd.Substring(0, 80) + "..." : Cmd;
            return (Disabled ? "[معطّل] " : "") + Name + "  —  " + c;
        }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public StartupPage(Action<string> log) : base(
        "برامج تبدأ مع ويندوز وتعمل في الخلفية. ضع علامة على ما تريد تعطيله. لا يُحذف شيء، ويمكن إعادة التفعيل في أي وقت.", log)
    {
        AddBtn("تعطيل المحدد", () => SetAsync(false));
        AddBtn("تفعيل المحدد", () => SetAsync(true));
        AddBtn("تحديث القائمة", () => { Reload(); return Task.CompletedTask; });
        Reload();
    }

    static bool IsDisabled(RegistryKey root, string approved, string name)
    {
        try
        {
            using var k = root.OpenSubKey(approved);
            return k?.GetValue(name) is byte[] v && v.Length > 0 && (v[0] & 1) == 1;
        }
        catch { return false; }
    }

    void Reload()
    {
        lst.Items.Clear();
        var sources = new (RegistryKey, string, string)[]
        {
            (Registry.CurrentUser, RunKey, ApprovedRun),
            (Registry.LocalMachine, RunKey, ApprovedRun),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32"),
        };
        foreach (var (root, run, appr) in sources)
        {
            try
            {
                using var k = root.OpenSubKey(run);
                if (k == null) continue;
                foreach (var n in k.GetValueNames())
                {
                    if (n.Contains("SecurityHealth", StringComparison.OrdinalIgnoreCase) ||
                        n.Contains("Defender", StringComparison.OrdinalIgnoreCase)) continue;
                    lst.Items.Add(new Item
                    {
                        Root = root,
                        Approved = appr,
                        Name = n,
                        Cmd = k.GetValue(n)?.ToString() ?? "",
                        Disabled = IsDisabled(root, appr, n)
                    }, false);
                }
            }
            catch { }
        }
        log($"برامج بدء التشغيل: {lst.Items.Count}");
    }

    Task SetAsync(bool enable)
    {
        var sel = lst.CheckedItems.Cast<Item>().ToList();
        if (sel.Count == 0) { log("لم تحدد شيئًا"); return Task.CompletedTask; }
        foreach (var i in sel)
        {
            try
            {
                var data = new byte[12];
                data[0] = (byte)(enable ? 2 : 3);
                using var ak = i.Root.CreateSubKey(i.Approved);
                ak.SetValue(i.Name, data, RegistryValueKind.Binary);
            }
            catch (Exception ex) { log($"تعذر تعديل {i.Name}: {ex.Message}"); }
        }
        log(enable ? "تم التفعيل ✔" : "تم التعطيل ✔ (يسري عند التشغيل القادم)");
        Reload();
        return Task.CompletedTask;
    }
}
