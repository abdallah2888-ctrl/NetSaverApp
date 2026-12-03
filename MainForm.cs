using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetSaver;

class MainForm : Form
{
    // كل خدمات التحديث مع نوع التشغيل الافتراضي عند السماح بها
    static readonly Dictionary<string, string> UpdateSvcs = new()
    {
        ["wuauserv"] = "demand",
        ["UsoSvc"] = "delayed-auto",
        ["BITS"] = "demand",
        ["DoSvc"] = "delayed-auto",
        ["InstallService"] = "demand",
        ["WaaSMedicSvc"] = "demand"
    };
    // ما يحتاجه المتجر فقط
    static readonly HashSet<string> StoreSet = new() { "InstallService", "DoSvc" };
    static readonly string[] AlwaysOff = { "DiagTrack", "dmwappushservice" };
    static readonly string[] ToStart = { "wuauserv", "BITS", "InstallService", "UsoSvc", "DoSvc" };

    readonly Label lblStatus = new();
    readonly Button btnStore = new(), btnWin = new(), btnLock = new();
    readonly CheckBox chkAuto = new(), chkStartup = new();
    readonly TextBox txtLog = new();
    readonly NotifyIcon tray = new();
    readonly System.Windows.Forms.Timer timer = new();
    bool busy, exiting;
    Mode mode = Mode.Locked;
    readonly bool startHidden;
    bool storeSeen, settSeen;
    DateTime waitUntil = DateTime.MinValue;
    DateTime windowsCap = DateTime.MaxValue;

    public MainForm(bool hidden)
    {
        startHidden = hidden;
        Text = "NetSaver - موفّر الإنترنت";
        RightToLeft = RightToLeft.Yes;
        RightToLeftLayout = true;
        Font = new Font("Segoe UI", 10f);
        ClientSize = new Size(600, 700);
        MinimumSize = new Size(560, 600);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = SystemIcons.Shield;

        var tabs = new TabControl { Dock = DockStyle.Fill, RightToLeft = RightToLeft.Yes, RightToLeftLayout = true };
        tabs.TabPages.Add(BuildUpdatesPage());
        AddPage(tabs, "الخدمات", new ServicesPage(Log));
        AddPage(tabs, "بدء التشغيل", new StartupPage(Log));
        AddPage(tabs, "التطبيقات", new AppsPage(Log));
        AddPage(tabs, "التنظيف", new CleanPage(Log));

        txtLog.Multiline = true; txtLog.ReadOnly = true; txtLog.ScrollBars = ScrollBars.Vertical;
        txtLog.Dock = DockStyle.Bottom; txtLog.Height = 120;
        Controls.Add(tabs);
        Controls.Add(txtLog);

        var menu = new ContextMenuStrip();
        menu.Items.Add("فتح النافذة", null, (s, e) => ShowWindow());
        menu.Items.Add("فتح المتجر وتحديث", null, (s, e) => btnStore.PerformClick());
        menu.Items.Add("تحديث ويندوز الآن", null, (s, e) => btnWin.PerformClick());
        menu.Items.Add("قفل الآن", null, (s, e) => btnLock.PerformClick());
        menu.Items.Add("خروج", null, (s, e) => { exiting = true; tray.Visible = false; Application.Exit(); });
        tray.ContextMenuStrip = menu;
        tray.Icon = SystemIcons.Shield;
        tray.Text = "NetSaver";
        tray.Visible = true;
        tray.DoubleClick += (s, e) => ShowWindow();

        timer.Interval = 500;
        timer.Tick += async (s, e) => await TickAsync();

        HandleCreated += async (s, e) =>
        {
            chkStartup.Checked = Util.Exec("schtasks.exe", "/Query /TN NetSaver") == 0;
            await ApplyAsync(Mode.Locked);   // عند التشغيل: قفل مباشرة
            timer.Start();
        };
    }

    static void AddPage(TabControl tabs, string title, Control page)
    {
        var tp = new TabPage(title);
        page.Dock = DockStyle.Fill;
        tp.Controls.Add(page);
        tabs.TabPages.Add(tp);
    }

    TabPage BuildUpdatesPage()
    {
        var tp = new TabPage("التحديثات");
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(16),
            RightToLeft = RightToLeft.Yes
        };
        tp.Controls.Add(flow);

        lblStatus.Width = 520; lblStatus.Height = 50;
        lblStatus.TextAlign = ContentAlignment.MiddleCenter;
        lblStatus.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        flow.Controls.Add(lblStatus);

        SetupBtn(btnStore, "🛒  فتح المتجر وتحديث التطبيقات (المتجر فقط)", async (s, e) => await OpenStoreAsync());
        SetupBtn(btnWin, "🪟  تحديث ويندوز الآن", async (s, e) => await OpenWindowsUpdateAsync());
        SetupBtn(btnLock, "🔒  قفل الآن", async (s, e) => await ApplyAsync(Mode.Locked));
        flow.Controls.AddRange(new Control[] { btnStore, btnWin, btnLock });

        chkAuto.Text = "وضع المتجر تلقائيًا عند تشغيل المتجر، والقفل فور إغلاقه";
        chkAuto.Checked = true; chkAuto.Width = 520; chkAuto.Height = 30;
        flow.Controls.Add(chkAuto);

        chkStartup.Text = "تشغيل البرنامج مع ويندوز (في الخلفية)";
        chkStartup.Width = 520; chkStartup.Height = 30;
        chkStartup.Click += (s, e) => SetStartup(chkStartup.Checked);
        flow.Controls.Add(chkStartup);

        flow.Controls.Add(new Label
        {
            Width = 520,
            Height = 110,
            Text = "الأصل: كل شيء مقفل. يُفتح فقط عند فتح المتجر (خدمات المتجر وحدها) أو عند الضغط على «تحديث ويندوز الآن»، " +
                   "ويُقفل فورًا عند إغلاق المتجر أو نافذة الإعدادات. لا تغلق النافذة قبل انتهاء التنزيل."
        });
        return tp;
    }

    protected override void SetVisibleCore(bool value)
    {
        if (startHidden && !IsHandleCreated) { value = false; CreateHandle(); }
        base.SetVisibleCore(value);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; Hide();
            tray.ShowBalloonTip(2000, "NetSaver", "يعمل في الخلفية (أيقونة قرب الساعة)", ToolTipIcon.Info);
        }
        base.OnFormClosing(e);
    }

    void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

    static void SetupBtn(Button b, string text, EventHandler click)
    {
        b.Text = text; b.Width = 520; b.Height = 44; b.Click += click;
    }

    public void Log(string s)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(s)); return; }
        txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {s}\r\n");
    }

    void UpdateStatus()
    {
        switch (mode)
        {
            case Mode.Locked:
                lblStatus.Text = "🔒 مقفل: التحديثات والخدمات متوقفة";
                lblStatus.ForeColor = Color.SeaGreen; break;
            case Mode.Store:
                lblStatus.Text = "🛒 وضع المتجر: تحديث التطبيقات فقط";
                lblStatus.ForeColor = Color.DarkOrange; break;
            default:
                lblStatus.Text = "🪟 وضع تحديث ويندوز: كل التحديثات مسموحة";
                lblStatus.ForeColor = Color.Firebrick; break;
        }
        tray.Text = "NetSaver - " + mode switch { Mode.Locked => "مقفل", Mode.Store => "المتجر", _ => "ويندوز" };
    }

    async Task OpenStoreAsync()
    {
        if (mode != Mode.Store) await ApplyAsync(Mode.Store);
        if (mode != Mode.Store) return;
        try { Process.Start(new ProcessStartInfo("ms-windows-store://downloadsandupdates") { UseShellExecute = true }); }
        catch (Exception ex) { Log("تعذر فتح المتجر: " + ex.Message); }
    }

    async Task OpenWindowsUpdateAsync()
    {
        if (mode != Mode.Windows) await ApplyAsync(Mode.Windows);
        if (mode != Mode.Windows) return;
        try { Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true }); }
        catch (Exception ex) { Log("تعذر فتح إعدادات التحديث: " + ex.Message); }
    }

    static bool Running(string name) => Process.GetProcessesByName(name).Length > 0;

    async Task TickAsync()
    {
        if (busy) return;
        bool store = Running("WinStore.App");
        bool sett = Running("SystemSettings");
        if (store) storeSeen = true;
        if (sett) settSeen = true;

        switch (mode)
        {
            case Mode.Locked:
                if (chkAuto.Checked && store)
                {
                    Log("تم اكتشاف المتجر - وضع المتجر");
                    await ApplyAsync(Mode.Store);
                    storeSeen = true;
                }
                break;
            case Mode.Store:
                if (!store && (storeSeen || DateTime.Now > waitUntil))
                {
                    Log("أُغلق المتجر - قفل");
                    await ApplyAsync(Mode.Locked);
                }
                break;
            case Mode.Windows:
                if (!sett && (settSeen || DateTime.Now > waitUntil))
                {
                    Log("أُغلقت إعدادات التحديث - قفل");
                    await ApplyAsync(Mode.Locked);
                }
                else if (DateTime.Now > windowsCap)
                {
                    Log("انتهى الحد الأقصى لوضع ويندوز (ساعة) - قفل");
                    await ApplyAsync(Mode.Locked);
                }
                break;
        }
    }

    async Task ApplyAsync(Mode target)
    {
        if (busy) return;
        busy = true;
        foreach (var b in new[] { btnStore, btnWin, btnLock }) b.Enabled = false;
        Log(target switch { Mode.Locked => "جارٍ القفل...", Mode.Store => "جارٍ تفعيل وضع المتجر...", _ => "جارٍ تفعيل وضع ويندوز..." });
        try
        {
            await Task.Run(() =>
            {
                bool Allowed(string s) => target == Mode.Windows || (target == Mode.Store && StoreSet.Contains(s));
                Parallel.ForEach(UpdateSvcs.Keys, s =>
                {
                    if (Allowed(s)) Util.Exec("sc.exe", $"config {s} start= {UpdateSvcs[s]}");
                    else { Util.Exec("sc.exe", $"config {s} start= disabled"); Util.Exec("sc.exe", $"stop {s}"); }
                });
                Parallel.ForEach(AlwaysOff, s =>
                {
                    Util.Exec("sc.exe", $"config {s} start= disabled");
                    Util.Exec("sc.exe", $"stop {s}");
                });
                SetPolicies(target != Mode.Windows);
                SetTasks(target == Mode.Windows);
                foreach (var s in ToStart) if (Allowed(s)) Util.Exec("sc.exe", $"start {s}");
            });
            mode = target;
            storeSeen = false; settSeen = false;
            waitUntil = DateTime.Now.AddSeconds(25);
            windowsCap = target == Mode.Windows ? DateTime.Now.AddMinutes(60) : DateTime.MaxValue;
            Log("تم ✔");
        }
        catch (Exception ex) { Log("خطأ: " + ex.Message); }
        UpdateStatus();
        foreach (var b in new[] { btnStore, btnWin, btnLock }) b.Enabled = true;
        busy = false;
    }

    static void SetPolicies(bool block)
    {
        try
        {
            using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU"))
            {
                if (block) k.SetValue("NoAutoUpdate", 1, RegistryValueKind.DWord);
                else k.DeleteValue("NoAutoUpdate", false);
            }
            using (var s = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\WindowsStore"))
                s.SetValue("AutoDownload", 2, RegistryValueKind.DWord);
            using var d = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization");
            d.SetValue("DODownloadMode", 0, RegistryValueKind.DWord);
        }
        catch { }
    }

    static void SetTasks(bool enable)
    {
        string verb = enable ? "Enable-ScheduledTask" : "Disable-ScheduledTask";
        Util.Exec("powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -Command \"Get-ScheduledTask -TaskPath " +
            "'\\Microsoft\\Windows\\UpdateOrchestrator\\*','\\Microsoft\\Windows\\WindowsUpdate\\*' " +
            "-ErrorAction SilentlyContinue | " + verb + " -ErrorAction SilentlyContinue | Out-Null\"");
    }

    void SetStartup(bool on)
    {
        string exe = Environment.ProcessPath ?? Application.ExecutablePath;
        int r = on
            ? Util.Exec("schtasks.exe", $"/Create /TN NetSaver /TR \"\\\"{exe}\\\" --tray\" /SC ONLOGON /RL HIGHEST /F")
            : Util.Exec("schtasks.exe", "/Delete /TN NetSaver /F");
        Log(r == 0 ? (on ? "تم تفعيل التشغيل مع ويندوز" : "تم إلغاء التشغيل مع ويندوز") : "تعذر تغيير إعداد التشغيل مع ويندوز");
    }
}
