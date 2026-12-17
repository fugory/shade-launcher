using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

static class AppProxy
{
    internal const string Chat = Catalog.Prefix + "OpenAI.Codex_2p2nqsd0c76g0!App";
    static readonly StringComparer Eq = StringComparer.OrdinalIgnoreCase;
    static readonly string FileName =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "ShadeLauncher", "app-proxy.tsv");

    static Dictionary<string, string> Read()
    {
        var rules = new Dictionary<string, string>(Eq);
        if (File.Exists(FileName))
            foreach (var line in File.ReadAllLines(FileName))
            {
                var parts = line.Split('\t');
                if (parts.Length == 2)
                    rules[parts[0]] = parts[1];
            }
        return rules;
    }
    internal static void Save(string key, string mode)
    {
        var rules = Read();
        if (mode == "")
            rules.Remove(key);
        else
            rules[key] = mode == "system" ? mode : Address(mode);
        string temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllLines(temp, rules.Select(pair => pair.Key + "\t" + pair.Value));
        if (File.Exists(FileName))
            File.Replace(temp, FileName, null);
        else
            File.Move(temp, FileName);
    }
    internal static string Address(string value)
    {
        value = value.Trim();
        if (!value.Contains("://"))
            value = "http://" + value;
        Uri uri;
        if (!Uri.TryCreate(value, UriKind.Absolute, out uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https") || uri.Port <= 0 || uri.UserInfo != "" ||
            uri.PathAndQuery != "/" || uri.Fragment != "" || value.Any(Char.IsWhiteSpace) ||
            value.Contains("@") || value.Contains("\\"))
            throw new ArgumentException("请填写 HTTP 或 HTTPS 代理地址，不含账号、密码或路径。");
        return uri.GetLeftPart(UriPartial.Authority);
    }
    internal static string ParseSystem(string server)
    {
        if (String.IsNullOrWhiteSpace(server))
            return null;
        if (!server.Contains("="))
            return Address(server);
        foreach (string field in server.Split(';'))
        {
            var parts = field.Split('=');
            if (parts.Length == 2 && Eq.Equals(parts[0].Trim(), "https"))
                return Address(parts[1]);
        }
        return null;
    }
    static string SystemProxy()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(
                   @"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
        {
            return k != null && Convert.ToInt32(k.GetValue("ProxyEnable", 0)) == 1
                       ? ParseSystem(k.GetValue("ProxyServer") as string)
                       : null;
        }
    }
    static bool Supported(Entry e)
    {
        return Eq.Equals(e.path, Chat) || e.target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }
    internal static void Apply(Entry e, ProcessStartInfo info, bool admin)
    {
        string mode;
        if (!Read().TryGetValue(e.path, out mode))
            return;
        string proxy = mode == "system" ? SystemProxy() : Address(mode);
        if (proxy == null)
            return;
        if (admin)
            throw new InvalidOperationException(
                "代理模式不支持管理员启动，请用普通方式打开或先恢复默认网络。");
        if (!Supported(e))
            throw new InvalidOperationException("无法直接启动此应用，请在应用代理设置中恢复默认网络。");
        if (Eq.Equals(e.path, Chat))
        {
            info.FileName =
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                             @"Microsoft\WindowsApps\OpenAI.Codex_2p2nqsd0c76g0\chatgpt-desktop.exe");
            info.Arguments = "";
            if (!File.Exists(info.FileName))
                throw new FileNotFoundException(
                    "未找到 ChatGPT 启动别名，请在 Windows 应用执行别名中启用它。");
        }
        else if (info.FileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            dynamic shell = null, link = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                link = shell.CreateShortcut(e.path);
                if (!Eq.Equals(e.target, (string)link.TargetPath))
                    throw new InvalidOperationException("快捷方式已更改，请刷新索引。");
                info.FileName = e.target;
                info.Arguments = link.Arguments;
                info.WorkingDirectory = link.WorkingDirectory;
            }
            finally
            {
                if (link != null)
                    Marshal.ReleaseComObject(link);
                if (shell != null)
                    Marshal.ReleaseComObject(shell);
            }
        }
        info.UseShellExecute = false;
        var env = info.EnvironmentVariables;
        env["HTTPS_PROXY"] = proxy;
        env["NO_PROXY"] = String.Join(",", new[] { env["NO_PROXY"], "localhost", "127.0.0.1", "::1" }.Where(
                                               x => !String.IsNullOrWhiteSpace(x)));
    }

    public static void Edit(List<Entry> apps)
    {
        var rules = Read();
        var items = apps.Where(e => Supported(e) || rules.ContainsKey(e.path))
                        .OrderByDescending(e => Eq.Equals(e.path, Chat))
                        .ThenByDescending(e => rules.ContainsKey(e.path))
                        .ThenBy(e => e.name)
                        .ToArray();
        if (items.Length == 0)
        {
            MessageBox.Show("应用索引尚未就绪，请稍后再试。");
            return;
        }
        using (var f = new Form { Text = "Shade · 应用代理", Font = new Font("Microsoft YaHei UI", 10),
                                  StartPosition = FormStartPosition.CenterScreen,
                                  FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false,
                                  MinimizeBox = false, ClientSize = new Size(478, 325),
                                  AutoScaleMode = AutoScaleMode.Dpi })
        {
            var app = new ComboBox { Left = 22,
                                     Top = 46,
                                     Width = 434,
                                     DropDownStyle = ComboBoxStyle.DropDownList,
                                     AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                                     AutoCompleteSource = AutoCompleteSource.ListItems };
            app.Items.AddRange(items.Select(e => e.name).ToArray());
            var mode = new ComboBox { Left = 22, Top = 117, Width = 434,
                                      DropDownStyle = ComboBoxStyle.DropDownList };
            mode.Items.AddRange(new[] { "使用默认网络", "继承当前系统代理", "自定义代理地址" });
            var address = new TextBox { Left = 22, Top = 156, Width = 434 };
            var help =
                new Label { Left = 22, Top = 197, Width = 434, Height = 64, ForeColor = Color.DimGray };
            var save = new Button { Text = "保存", Left = 360, Top = 272, Width = 96, Height = 34 };
            var cancel = new Button { Text = "取消", Left = 252,  Top = 272,
                                      Width = 96,    Height = 34, DialogResult = DialogResult.Cancel };
            string custom = "";
            Action refresh = () =>
            {
                address.Enabled = mode.SelectedIndex == 2;
                string status = "不额外设置代理";
                if (mode.SelectedIndex == 1)
                {
                    try
                    {
                        status = SystemProxy() ?? "未开启手动 HTTPS 代理，将使用默认网络";
                    }
                    catch
                    {
                        status = "系统代理地址无效";
                    }
                }
                address.Text = address.Enabled ? custom : status;
                help.Text = (address.Enabled           ? "例如 http://127.0.0.1:7892，不支持账号或密码。"
                             : mode.SelectedIndex == 1 ? "启动时读取 Windows 手动代理，不读取 PAC 脚本。"
                                                       : "按原有方式启动应用。") +
                            "\r\n仅对新进程生效。已运行的应用请完全退出后再用 Shade 打开。";
            };
            address.TextChanged += (s, a) =>
            {
                if (address.Enabled)
                    custom = address.Text;
            };
            mode.SelectedIndexChanged += (s, a) => refresh();
            app.SelectedIndexChanged += (s, a) =>
            {
                string value;
                rules.TryGetValue(items[app.SelectedIndex].path, out value);
                custom = value == null || value == "system" ? "" : value;
                mode.SelectedIndex = value == null ? 0 : value == "system" ? 1 : 2;
                refresh();
            };
            save.Click += (s, a) =>
            {
                try
                {
                    Save(items[app.SelectedIndex].path, mode.SelectedIndex == 0   ? ""
                                                        : mode.SelectedIndex == 1 ? "system"
                                                                                  : Address(address.Text));
                    f.DialogResult = DialogResult.OK;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(f, ex.Message, "无法保存");
                }
            };
            f.Controls.AddRange(
                new Control[] { new Label { Text = "应用", Left = 22, Top = 17, AutoSize = true }, app,
                                new Label { Text = "HTTPS 连接方式", Left = 22, Top = 88, AutoSize = true },
                                mode, address, help, save, cancel });
            f.AcceptButton = save;
            f.CancelButton = cancel;
            app.SelectedIndex = 0;
            f.ShowDialog();
        }
    }
}
