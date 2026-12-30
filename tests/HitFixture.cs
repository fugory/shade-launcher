using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A second process used to verify that the transparent shadow margin really
// hands clicks to another application's window, not only to a form in the
// probe's own process. Usage: HitFixture bodyX bodyY logFile readyFile
class HitFixture : Form
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    readonly string log;
    readonly string ready;
    bool focus;
    public HitFixture(int bodyX, int bodyY, double dpiScale, string logFile, string readyFile)
    {
        log = logFile;
        ready = readyFile;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        var area = Screen.PrimaryScreen.WorkingArea;
        Bounds = new Rectangle(area.Left, area.Top, area.Width,
                               Math.Max(1, (int)Math.Round(area.Height * .20)));
        BackColor = Color.White;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        Func<double, int> L = v => (int)Math.Round(v);
        var top = new Button { Text = "TOP FIXTURE", Bounds = new Rectangle(L(bodyX + 300), L(bodyY - 24), L(120), L(20)) };
        var bottom = new Button { Text = "BOTTOM FIXTURE", Bounds = new Rectangle(L(bodyX + 460), L(bodyY + 92), L(120), L(20)) };
        top.Click += (s, e) => File.AppendAllText(log, "top\n");
        bottom.Click += (s, e) => File.AppendAllText(log, "bottom\n");
        Controls.Add(top);
        Controls.Add(bottom);
        topScreen = top;
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (focus)
        {
            var timeout = new Timer { Interval = 6000 };
            timeout.Tick += (s, tick) => { timeout.Stop(); Close(); };
            timeout.Start();
            File.WriteAllText(ready, Handle.ToInt64().ToString());
            Activate();
            return;
        }
        Activate();
        File.WriteAllText(ready, "ready " + Bounds + " top=" +
                          topScreen.RectangleToScreen(topScreen.ClientRectangle));
    }
    readonly Control topScreen;
    [STAThread]
    public static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        var form = new HitFixture(int.Parse(args[0]), int.Parse(args[1]), double.Parse(args[2],
            System.Globalization.CultureInfo.InvariantCulture), args[3], args[4]);
        form.focus = args.Length > 5 && args[5] == "focus";
        Application.Run(form);
    }
}
