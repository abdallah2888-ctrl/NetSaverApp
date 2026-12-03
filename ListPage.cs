using System.Drawing;
using System.Windows.Forms;

namespace NetSaver;

abstract class ListPage : UserControl
{
    protected readonly CheckedListBox lst = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    protected readonly FlowLayoutPanel bar = new() { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(4) };
    protected readonly Label info = new() { Dock = DockStyle.Top, Height = 56, Padding = new Padding(6) };
    protected readonly Action<string> log;

    protected ListPage(string description, Action<string> log)
    {
        this.log = log;
        RightToLeft = RightToLeft.Yes;
        info.Text = description;
        Controls.Add(lst);
        Controls.Add(bar);
        Controls.Add(info);
    }

    protected Button AddBtn(string text, Func<Task> action)
    {
        var b = new Button { Text = text, AutoSize = true, Height = 34, Padding = new Padding(8, 0, 8, 0) };
        b.Click += async (s, e) =>
        {
            b.Enabled = false;
            try { await action(); }
            catch (Exception ex) { log("خطأ: " + ex.Message); }
            b.Enabled = true;
        };
        bar.Controls.Add(b);
        return b;
    }

    protected void CheckAll(bool v)
    {
        for (int i = 0; i < lst.Items.Count; i++) lst.SetItemChecked(i, v);
    }
}
