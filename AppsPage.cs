using System.Windows.Forms;

namespace NetSaver;

class AppsPage : ListPage
{
    sealed class Item
    {
        public string Name = "";
        public string Label = "";
        public override string ToString() => $"{Label}  ({Name})";
    }

    // (الاسم أو بادئة تنتهي بـ *، الوصف). لا تتضمن الكاميرا ولا الملاحظات اللاصقة ولا Clipchamp ولا مسجل الصوت ولا الأفلام
    static readonly (string, string)[] Cands =
    {
        ("Microsoft.Xbox*", "Xbox وتطبيقاته"),
        ("Microsoft.GamingApp", "تطبيق Xbox للألعاب"),
        ("Microsoft.MicrosoftSolitaireCollection", "سوليتير"),
        ("Microsoft.BingNews", "الأخبار"),
        ("Microsoft.BingWeather", "الطقس"),
        ("MicrosoftTeams", "Teams"),
        ("MSTeams", "Teams"),
        ("Microsoft.Todos", "Microsoft To Do"),
        ("Microsoft.GetHelp", "الحصول على مساعدة"),
        ("Microsoft.Getstarted", "نصائح"),
        ("Microsoft.WindowsFeedbackHub", "مركز الملاحظات"),
        ("Microsoft.People", "الأشخاص"),
        ("Microsoft.MicrosoftOfficeHub", "Office Hub"),
        ("Microsoft.PowerAutomateDesktop", "Power Automate"),
        ("Microsoft.YourPhone", "Phone Link"),
        ("MicrosoftWindows.CrossDevice", "Cross Device"),
        ("Microsoft.windowscommunicationsapps", "البريد والتقويم"),
        ("Microsoft.MixedReality.Portal", "Mixed Reality"),
        ("Microsoft.OutlookForWindows", "Outlook الجديد"),
        ("Microsoft.SkypeApp", "Skype"),
        ("Microsoft.WindowsMaps", "الخرائط"),
    };

    bool loaded;

    public AppsPage(Action<string> log) : base(
        "تطبيقات ويندوز غير الضرورية. تُعرض الموجودة عندك فقط. لا يظهر هنا: الصور والمفكرة والآلة الحاسبة والمتجر والكاميرا والملاحظات اللاصقة وClipchamp ومسجل الصوت والأفلام. يمكن إعادة تثبيت أي منها من المتجر.", log)
    {
        info.Height = 70;
        AddBtn("إزالة المحدد", RemoveAsync);
        AddBtn("فحص التطبيقات", LoadAsync);
        VisibleChanged += async (s, e) =>
        {
            if (Visible && !loaded) { loaded = true; await LoadAsync(); }
        };
    }

    async Task LoadAsync()
    {
        log("جارٍ فحص التطبيقات...");
        string output = await Task.Run(() => Util.ExecOut("powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppxPackage -AllUsers | Select-Object -ExpandProperty Name | Sort-Object -Unique\""));
        var installed = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                              .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        lst.Items.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pat, label) in Cands)
        {
            foreach (var n in installed)
            {
                bool match = pat.EndsWith("*")
                    ? n.StartsWith(pat.TrimEnd('*'), StringComparison.OrdinalIgnoreCase)
                    : string.Equals(n, pat, StringComparison.OrdinalIgnoreCase);
                if (match && seen.Add(n)) lst.Items.Add(new Item { Name = n, Label = label }, false);
            }
        }
        log($"تطبيقات قابلة للإزالة: {lst.Items.Count}");
    }

    async Task RemoveAsync()
    {
        var sel = lst.CheckedItems.Cast<Item>().ToList();
        if (sel.Count == 0) { log("لم تحدد تطبيقات"); return; }
        if (!Util.Ask($"سيتم إزالة {sel.Count} تطبيق من ويندوز. يمكن إعادة تثبيتها من المتجر. متابعة؟", true)) return;
        await Task.Run(() =>
        {
            foreach (var i in sel)
            {
                log("إزالة " + i.Label + "...");
                string n = i.Name;
                Util.Exec("powershell.exe",
                    $"-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppxPackage -AllUsers -Name '{n}' | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
                    $"Get-AppxProvisionedPackage -Online | Where-Object {{ $_.DisplayName -eq '{n}' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Out-Null\"",
                    180000);
            }
        });
        log("انتهت الإزالة ✔");
        await LoadAsync();
    }
}
