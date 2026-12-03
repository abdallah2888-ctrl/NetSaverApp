using Microsoft.Win32;
using System.Windows.Forms;

namespace NetSaver;

class ServicesPage : ListPage
{
    sealed record Cand(string Name, string Label, bool Prefix, bool Rec);

    sealed class Item
    {
        public string Name = "";
        public string Label = "";
        public string State = "";
        public string Type;
        public override string ToString() => $"{Label}  ({Name}) — {State}";
    }

    static readonly Cand[] Cands =
    {
        new("DiagTrack", "التلمتري وتتبع الاستخدام", false, true),
        new("dmwappushservice", "رسائل التلمتري WAP", false, true),
        new("WerSvc", "تقارير أخطاء ويندوز", false, true),
        new("wercplsupport", "دعم تقارير المشاكل", false, true),
        new("MapsBroker", "تحميل الخرائط", false, true),
        new("Fax", "الفاكس", false, true),
        new("XblAuthManager", "Xbox - المصادقة", false, true),
        new("XblGameSave", "Xbox - حفظ الألعاب", false, true),
        new("XboxGipSvc", "Xbox - الأجهزة", false, true),
        new("XboxNetApiSvc", "Xbox - الشبكة", false, true),
        new("RetailDemo", "وضع عرض المتاجر", false, true),
        new("lfsvc", "خدمة الموقع الجغرافي", false, true),
        new("RemoteRegistry", "السجل عن بُعد", false, true),
        new("WMPNetworkSvc", "مشاركة وسائط Windows Media", false, true),
        new("PhoneSvc", "خدمة الهاتف", false, true),
        new("WpcMonSvc", "الرقابة الأبوية", false, true),
        new("SEMgrSvc", "المدفوعات وNFC", false, true),
        new("TrkWks", "تتبع الروابط الموزعة", false, true),
        new("SysMain", "SysMain (Superfetch) - قليل الفائدة على SSD", false, true),
        new("GoogleUpdater", "محدّث Google في الخلفية", true, true),
        new("gupdate", "محدّث Google (قديم)", true, true),
        new("edgeupdate", "محدّث Edge في الخلفية", true, true),
        new("MozillaMaintenance", "محدّث Firefox", false, true),
        new("AdobeARMservice", "محدّث Adobe", false, true),
        new("WSearch", "فهرسة البحث (اختياري - يبطّئ البحث إن عطلتها)", false, false),
        new("bthserv", "البلوتوث (اختياري - لا تعطلها إن استخدمته)", false, false),
    };

    static readonly string BackupDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NetSaver");
    static readonly string BackupFile = Path.Combine(BackupDir, "services-backup.txt");

    public ServicesPage(Action<string> log) : base(
        "خدمات قليلة الفائدة أو تستهلك الإنترنت. ضع علامة على ما تريد تعطيله. التعطيل آمن ويمكن التراجع عنه بزر الاستعادة.", log)
    {
        AddBtn("تعطيل المحدد", DisableAsync);
        AddBtn("استعادة المحدد", RestoreAsync);
        AddBtn("تحديث القائمة", () => { Refresh2(); return Task.CompletedTask; });
        Refresh2();
    }

    static string StateOf(string svc, out string type)
    {
        type = null;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + svc);
            if (k == null) return "غير موجودة";
            int s = k.GetValue("Start") is int i ? i : -1;
            int d = k.GetValue("DelayedAutostart") is int dd ? dd : 0;
            switch (s)
            {
                case 2: type = d == 1 ? "delayed-auto" : "auto"; return "تعمل تلقائيًا";
                case 3: type = "demand"; return "يدوية";
                case 4: type = "disabled"; return "معطّلة";
                default: return "نظام";
            }
        }
        catch { return "؟"; }
    }

    void Refresh2()
    {
        lst.Items.Clear();
        string[] all;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            all = k?.GetSubKeyNames() ?? Array.Empty<string>();
        }
        catch { all = Array.Empty<string>(); }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in Cands)
        {
            var names = c.Prefix
                ? all.Where(n => n.StartsWith(c.Name, StringComparison.OrdinalIgnoreCase))
                : all.Where(n => string.Equals(n, c.Name, StringComparison.OrdinalIgnoreCase));
            foreach (var n in names.ToList())
            {
                if (!seen.Add(n)) continue;
                string st = StateOf(n, out string type);
                if (type == null) continue;
                lst.Items.Add(new Item { Name = n, Label = c.Label, State = st, Type = type }, c.Rec && type != "disabled");
            }
        }
        log($"الخدمات القابلة للتعديل الموجودة: {lst.Items.Count}");
    }

    static Dictionary<string, string> LoadBackup()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(BackupFile))
                foreach (var l in File.ReadAllLines(BackupFile))
                {
                    int p = l.IndexOf('=');
                    if (p > 0) d[l.Substring(0, p)] = l.Substring(p + 1);
                }
        }
        catch { }
        return d;
    }

    static void SaveBackup(Dictionary<string, string> d)
    {
        try
        {
            Directory.CreateDirectory(BackupDir);
            File.WriteAllLines(BackupFile, d.Select(kv => kv.Key + "=" + kv.Value));
        }
        catch { }
    }

    async Task DisableAsync()
    {
        var sel = lst.CheckedItems.Cast<Item>().Where(i => i.Type != "disabled").ToList();
        if (sel.Count == 0) { log("لم تحدد خدمات للتعطيل"); return; }
        if (!Util.Ask($"سيتم تعطيل {sel.Count} خدمة (يمكن استعادتها لاحقًا). متابعة؟")) return;
        var b = LoadBackup();
        foreach (var i in sel) if (!b.ContainsKey(i.Name)) b[i.Name] = i.Type;
        SaveBackup(b);
        await Task.Run(() => Parallel.ForEach(sel, i =>
        {
            Util.Exec("sc.exe", $"config {i.Name} start= disabled");
            Util.Exec("sc.exe", $"stop {i.Name}");
        }));
        log("تم تعطيل الخدمات المحددة ✔");
        Refresh2();
    }

    async Task RestoreAsync()
    {
        var b = LoadBackup();
        var sel = lst.CheckedItems.Cast<Item>().Where(i => i.Type == "disabled" && b.ContainsKey(i.Name)).ToList();
        if (sel.Count == 0) { log("لا توجد خدمات محددة لها نسخة احتياطية للاستعادة"); return; }
        await Task.Run(() =>
        {
            foreach (var i in sel)
                Util.Exec("sc.exe", $"config {i.Name} start= {b[i.Name]}");
        });
        foreach (var i in sel) b.Remove(i.Name);
        SaveBackup(b);
        log("تمت الاستعادة ✔ (تعمل عند الحاجة أو بعد إعادة التشغيل)");
        Refresh2();
    }
}
