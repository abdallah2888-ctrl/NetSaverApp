using System.Windows.Forms;

namespace NetSaver;

class CleanPage : ListPage
{
    sealed class Item
    {
        public string Id = "";
        public string Text = "";
        public string Note;
        public long Size = -1;
        public override string ToString()
        {
            string s = Text;
            if (Size >= 0) s += " — " + Util.FormatSize(Size);
            else if (Note != null) s += " — " + Note;
            return s;
        }
    }

    static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static readonly string SysRoot = Path.GetPathRoot(WinDir) ?? "C:\\";
    static readonly string ProgData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    static readonly string LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public CleanPage(Action<string> log) : base(
        "اضغط «تحليل» لرؤية الأحجام، ثم علّم ما تريد و«تنفيذ». لا يُنفَّذ شيء قبل تأكيدك. لا يلمس ملفاتك ولا مجلدات النظام ولا الريجستري.", log)
    {
        AddBtn("تحليل الأحجام", AnalyzeAsync);
        AddBtn("تنفيذ المحدد", RunAsync);

        void Add(string id, string text, string note, bool chk) =>
            lst.Items.Add(new Item { Id = id, Text = text, Note = note }, chk);

        Add("temp_user", "ملفات المستخدم المؤقتة (Temp)", null, true);
        Add("temp_win", "ملفات ويندوز المؤقتة (Windows\\Temp)", null, true);
        Add("sw_dist", "تحديثات ويندوز المحمّلة (SoftwareDistribution\\Download)", null, true);
        Add("dumps", "تقارير الأخطاء وملفات الانهيار", null, true);
        Add("recycle", "تفريغ سلة المحذوفات", "الحجم غير معروف", true);
        Add("winold", "حذف Windows.old والنسخ القديمة (لا رجعة بعده)", null, false);
        Add("reserved", "تعطيل التخزين المحجوز لويندوز", "نحو 7 GB تقريبًا", false);
        Add("hiber", "تصغير ملف السبات hiberfil.sys (يبقى الإقلاع السريع)", null, false);
        Add("component", "تنظيف مخزن مكونات ويندوز (DISM) - قد يستغرق دقائق", null, false);
    }

    static List<string> Paths(string id)
    {
        switch (id)
        {
            case "temp_user": return new() { Path.GetTempPath() };
            case "temp_win": return new() { Path.Combine(WinDir, "Temp") };
            case "sw_dist": return new() { Path.Combine(WinDir, "SoftwareDistribution", "Download") };
            case "dumps":
                return new()
                {
                    Path.Combine(ProgData, "Microsoft", "Windows", "WER", "ReportArchive"),
                    Path.Combine(ProgData, "Microsoft", "Windows", "WER", "ReportQueue"),
                    Path.Combine(LocalData, "CrashDumps"),
                    Path.Combine(WinDir, "Minidump")
                };
            case "winold": return new() { Path.Combine(SysRoot, "Windows.old"), Path.Combine(SysRoot, "$WINDOWS.~BT") };
            default: return new();
        }
    }

    void RerenderList()
    {
        var items = lst.Items.Cast<Item>().ToList();
        var states = Enumerable.Range(0, lst.Items.Count).Select(i => lst.GetItemChecked(i)).ToList();
        lst.Items.Clear();
        for (int i = 0; i < items.Count; i++) lst.Items.Add(items[i], states[i]);
    }

    async Task AnalyzeAsync()
    {
        log("جارٍ حساب الأحجام (قد يستغرق لحظات)...");
        var items = lst.Items.Cast<Item>().ToList();
        await Task.Run(() =>
        {
            foreach (var it in items)
            {
                var ps = Paths(it.Id);
                if (ps.Count > 0) it.Size = ps.Sum(p => Util.DirSize(p));
                if (it.Id == "dumps")
                {
                    try
                    {
                        var f = new FileInfo(Path.Combine(WinDir, "MEMORY.DMP"));
                        if (f.Exists) it.Size += f.Length;
                    }
                    catch { }
                }
                if (it.Id == "hiber")
                {
                    try
                    {
                        var f = new FileInfo(Path.Combine(SysRoot, "hiberfil.sys"));
                        if (f.Exists) it.Size = f.Length; else it.Note = "غير موجود";
                    }
                    catch { }
                }
            }
        });
        RerenderList();
        log("تم التحليل ✔");
    }

    async Task RunAsync()
    {
        var sel = lst.CheckedItems.Cast<Item>().ToList();
        if (sel.Count == 0) { log("لم تحدد شيئًا"); return; }
        if (!Util.Ask("سيتم تنفيذ:\n• " + string.Join("\n• ", sel.Select(i => i.Text)) + "\n\nمتابعة؟")) return;
        if (sel.Any(i => i.Id == "winold") &&
            !Util.Ask("حذف Windows.old يلغي نهائيًا إمكانية الرجوع إلى إصدار ويندوز السابق. هل أنت متأكد؟", true))
        {
            sel.RemoveAll(i => i.Id == "winold");
            log("تم تخطي Windows.old");
        }
        if (sel.Count == 0) return;

        await Task.Run(() =>
        {
            bool sys = sel.Any(i => i.Id is "winold" or "reserved" or "hiber" or "component");
            if (sys)
            {
                log("إنشاء نقطة استعادة...");
                int r = Util.Exec("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"try { Checkpoint-Computer -Description 'NetSaver' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; exit 0 } catch { exit 1 }\"",
                    180000);
                log(r == 0 ? "تم إنشاء نقطة استعادة ✔" : "تعذر إنشاء نقطة استعادة (قد تكون الاستعادة معطّلة) - سيتابع التنفيذ");
            }

            foreach (var it in sel)
            {
                log("جارٍ: " + it.Text);
                switch (it.Id)
                {
                    case "temp_user":
                    case "temp_win":
                    case "sw_dist":
                    case "dumps":
                        long freed = Paths(it.Id).Sum(p => Util.DeleteContents(p));
                        if (it.Id == "dumps")
                        {
                            try
                            {
                                var f = new FileInfo(Path.Combine(WinDir, "MEMORY.DMP"));
                                if (f.Exists) { long l = f.Length; f.Delete(); freed += l; }
                            }
                            catch { }
                        }
                        log("   تم تحرير " + Util.FormatSize(freed));
                        break;
                    case "recycle":
                        Util.Exec("powershell.exe", "-NoProfile -Command \"Clear-RecycleBin -Force -ErrorAction SilentlyContinue\"", 120000);
                        break;
                    case "winold":
                        foreach (var p in Paths("winold"))
                        {
                            if (!Directory.Exists(p)) continue;
                            Util.Exec("icacls.exe", $"\"{p}\" /setowner \"*S-1-5-32-544\" /T /C /Q", 3600000);
                            Util.Exec("icacls.exe", $"\"{p}\" /grant \"*S-1-5-32-544:(OI)(CI)F\" /T /C /Q", 3600000);
                            Util.Exec("cmd.exe", $"/c rd /s /q \"{p}\"", 3600000);
                            log(Directory.Exists(p) ? "   بقي بعض الملفات في " + p : "   تم حذف " + p);
                        }
                        break;
                    case "reserved":
                        log(Util.Exec("dism.exe", "/Online /Set-ReservedStorageState /State:Disabled", 600000) == 0
                            ? "   تم تعطيل التخزين المحجوز" : "   تعذر (قد يكون هناك تحديث معلّق)");
                        break;
                    case "hiber":
                        log(Util.Exec("powercfg.exe", "/h /type reduced") == 0
                            ? "   تم تصغير ملف السبات" : "   تعذر تصغير ملف السبات");
                        break;
                    case "component":
                        log(Util.Exec("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", 3600000) == 0
                            ? "   تم التنظيف" : "   انتهى بخطأ");
                        break;
                }
            }
        });
        log("انتهى التنفيذ ✔");
    }
}
