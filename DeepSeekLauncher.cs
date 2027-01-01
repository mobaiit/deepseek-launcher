using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace DshLauncher
{
    public class LaunchSpec
    {
        public string FileName;
        public string Arguments;
        public string WorkingDirectory;
    }

    public class MainForm : Form
    {
        private const string LauncherVersion = "1.0.5";
        private int port = 3080;
        private Label lblStatus;
        private Label lblUrl;
        private TextBox txtLog;
        private Button btnStart, btnRestart, btnStop, btnOpen, btnExport, btnImport, btnUpdate;
        private Label lblVersion;
        private PictureBox picLogo;
        private LinkLabel lblQq;
        private Button btnNavStatus, btnNavSettings, btnNavRemote, btnNavAbout;
        private Panel pageStatus, pageSettings, pageRemote, pageAbout;
        private System.Windows.Forms.Timer timer;
        private string currentUrl;
        private int cachedPid = 0;
        private Process serverProc;
        private volatile string capturedUrl = null;
        private string dshLogPath = null;
        private long logOffset = 0;
        private bool busy = false;
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private bool exiting = false;
        private bool startHidden = false;
        private bool desiredRunning = false;
        private int watchdogFails = 0;
        private DateTime watchdogNext = DateTime.MinValue;
        private bool setAutoStart = false;
        private bool setMinimizeToTray = true;
        private bool setAutoStartDsh = true;
        private bool setWatchdog = true;
        private bool setAutoUpdateDsh = false;
        private bool setAutoUpdateLauncher = true;
        // 远程访问（局域网直连 + 认证插件 + Webhook 通知），默认关。
        private bool setRemoteEnabled = false;
        private string notifyPreset = "Bark";
        private string notifyUrl = "";
        private string notifyBody = "";
        private string lanIp = null;
        private List<LanAddr> lanAddrs = new List<LanAddr>();
        private string tailscaleDnsName = null; // MagicDNS 域名，tailscale CLI 后台获取，失败为 null 只用 IP
        private bool tailscaleDnsFetching = false;
        private bool syncingLanCombo = false;
        private bool remoteArgsApplied = false;
        private TcpListener lanListener = null;
        private volatile bool lanForwarding = false;
        private string lanForwardError = null;
        private string lastNotifiedUrl = null;
        private bool remoteArgsBroken = false;
        private Label lblRemoteStatus;
        private Label lblRemoteUrl;
        private Button btnCopyRemote;
        private Button btnCopyRemoteIp;
        private Button btnCheckLan;
        private Label lblPluginStatus;
        private Label lblTailscaleStatus;
        private Button btnTailscale;
        private Button btnTailscaleUninstall;
        private bool tailscaleChecking = false;
        private int tailscaleRecheckTicks = 0;
        private int tailscaleState = 0; // 0 检测中 1 未安装 2 已安装未连接 3 已连接
        private bool tailscaleBusy = false;
        private Label lblNotifyHint;
        private Button btnPlugin;
        private ComboBox cmbLanIp;
        private ComboBox cmbNotify;
        private TextBox txtNotifyUrl;
        private TextBox txtNotifyBody;
        private ToggleSwitch tsRemote;
        private string availableDshVersion = null;
        private string availableLauncherVersion = null;
        private string declinedDshVersion = null;
        private string rolledBackFromVersion = null;
        private string previousDshVersion = null;
        private Button btnRollback = null;
        private Button btnNotifySave = null;
        private Button btnNotifyTest = null;
        private Label lblRemoteHint = null;
        private string dshCheckOutcome = null;
        private DateTime nextUpdateCheck = DateTime.MinValue;
        private bool startupUpdateChecked = false;
        public bool ShowSettingsOnStart = false;
        public int StartPage = 0;

        public MainForm(int p, bool tray)
        {
            port = p;
            startHidden = tray;
            currentUrl = "http://127.0.0.1:" + port;
            try { string oldExe = Application.ExecutablePath + ".old"; if (File.Exists(oldExe)) File.Delete(oldExe); } catch { }
            LoadSettings();
            BuildUi();
            InitTray();
        }

        private void BuildUi()
        {
            Text = "DeepSeek 启动器";
            Size = new Size(600, 510);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 10f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = Color.FromArgb(250, 251, 252);
            Controls.Add(content);

            Panel side = new Panel();
            side.Dock = DockStyle.Left;
            side.Width = 150;
            side.BackColor = Color.FromArgb(240, 241, 244);
            Controls.Add(side);

            btnNavStatus = MakeNav(side, "Harness 状态", 20);
            btnNavRemote = MakeNav(side, "远程访问", 64);
            btnNavSettings = MakeNav(side, "设置", 108);
            btnNavAbout = MakeNav(side, "关于", 152);

            pageStatus = new Panel();
            pageStatus.Dock = DockStyle.Fill;
            pageStatus.BackColor = Color.FromArgb(250, 251, 252);
            content.Controls.Add(pageStatus);
            pageSettings = new Panel();
            pageSettings.Dock = DockStyle.Fill;
            pageSettings.BackColor = Color.FromArgb(250, 251, 252);
            pageSettings.Visible = false;
            content.Controls.Add(pageSettings);
            pageRemote = new Panel();
            pageRemote.AutoScroll = true;
            pageRemote.Dock = DockStyle.Fill;
            pageRemote.BackColor = Color.FromArgb(250, 251, 252);
            pageRemote.Visible = false;
            content.Controls.Add(pageRemote);
            pageAbout = new Panel();
            pageAbout.Dock = DockStyle.Fill;
            pageAbout.BackColor = Color.FromArgb(250, 251, 252);
            pageAbout.Visible = false;
            content.Controls.Add(pageAbout);

            BuildStatusPage();
            BuildSettingsPage();
            BuildRemotePage();
            BuildAboutPage();
            ShowPage(0);

            btnStart.Click += delegate { DoStart(); };
            btnExport.Click += delegate { ExportProviders(); };
            btnImport.Click += delegate { ImportProviders(); };
            btnRestart.Click += delegate { DoStop(); DoStart(); };
            btnStop.Click += delegate { DoStop(); };
            btnOpen.Click += delegate
            {
                if (!IsListening()) { Log("未在运行，先点启动"); return; }
                Log("正在打开界面…");
                try { Process.Start(LocalOpenUrl()); } catch (Exception ex) { Log("打开失败：" + ex.Message); }
            };

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 2000;
            timer.Tick += delegate
            {
                RefreshStatus(); PumpLog(); PeriodicUpdateCheck();
                // Tailscale 状态每约 15 秒复检一次（后台线程，CLI 卡住也有超时兜底）
                if (++tailscaleRecheckTicks >= 8) { tailscaleRecheckTicks = 0; RefreshTailscaleStatus(); }
            };
            Shown += delegate
            {
                EnsurePathShim();
                if (setRemoteEnabled && PluginInstalled()) EnsurePluginLanConfig();
                RefreshStatus();
                // 窗口句柄就绪后再检测一次：构建期 BeginInvoke 可能因句柄未创建失败，
                // 导致 Tailscale 状态一直停在「检测中」。
                RefreshTailscaleStatus();
                timer.Start();
                if (startHidden) Hide();
                bool otherInstance = false;
                try
                {
                    int ownPid = Process.GetCurrentProcess().Id;
                    foreach (Process pr in Process.GetProcessesByName("DeepSeekLauncher"))
                        if (pr.Id != ownPid) { otherInstance = true; break; }
                    if (!otherInstance)
                        foreach (Process pr in Process.GetProcessesByName("DeepSeekLauncher-test-tailscale"))
                            if (pr.Id != ownPid) { otherInstance = true; break; }
                }
                catch { }
                if (otherInstance) Log("检测到已有启动器实例运行，本实例仅显示界面，不自动启动/重启 DSH");
                else if (setAutoStartDsh && !IsListening()) DoStart();
                else if (setRemoteEnabled && IsListening() && !remoteArgsApplied)
                {
                    // 更新重启/手动重开启动器时，DSH 可能已带正确的远程参数在跑：
                    // 先查进程命令行，参数齐全就只恢复转发监听，不重启 DSH。
                    if (RunningDshHasRemoteArgs())
                    {
                        remoteArgsApplied = true;
                        StartLanForwarder();
                        lastNotifiedUrl = LanUrlsText();
                        Log("检测到 DSH 已带远程参数运行，不重启，远程访问已恢复：\n" + LanUrlsText());
                        RefreshRemoteUi();
                    }
                    else
                    {
                        // 查不到/对不上不等于参数不对（WMI 失败、域名暂时取不到、
                        // 保存的地址暂时枚举不到都会误判）。不杀正在运行的 DSH，
                        // 只恢复转发；远程若不通，用户手动重启 DSH 即可。
                        StartLanForwarder();
                        lastNotifiedUrl = LanUrlsText();
                        Log("检测到 DSH 正在运行，但远程参数未确认，未重启 DSH，远程转发已恢复。\n如手机连不上，请手动点「重启」让远程参数生效。");
                        RefreshRemoteUi();
                    }
                }
                if (ShowSettingsOnStart) StartPage = 1;
                if (StartPage > 0) ShowPage(StartPage);
            };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (!exiting && setMinimizeToTray)
                {
                    e.Cancel = true;
                    Hide();
                    if (trayIcon != null) trayIcon.ShowBalloonTip(2000, "DeepSeek 启动器", "已最小化到托盘，DSH 继续在后台运行", ToolTipIcon.Info);
                }
            };
            FormClosed += delegate
            {
                StopLanForwarder();
                timer.Stop();
                if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); trayIcon = null; }
            };
        }

        private Button MakeNav(Panel side, string text, int y)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Padding = new Padding(10, 0, 0, 0);
            b.Location = new Point(8, y);
            b.Size = new Size(134, 36);
            b.BackColor = Color.FromArgb(240, 241, 244);
            b.Cursor = Cursors.Hand;
            b.Click += delegate
            {
                if (b == btnNavStatus) ShowPage(0);
                else if (b == btnNavSettings) ShowPage(1);
                else if (b == btnNavRemote) ShowPage(2);
                else ShowPage(3);
            };
            side.Controls.Add(b);
            return b;
        }

        private Button MakePageButton(Panel page, string text, int x, int y)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(124, 32);
            b.Location = new Point(x, y);
            page.Controls.Add(b);
            return b;
        }

        private void ShowPage(int index)
        {
            pageStatus.Visible = index == 0;
            pageSettings.Visible = index == 1;
            pageRemote.Visible = index == 2;
            pageAbout.Visible = index == 3;
            btnNavStatus.BackColor = index == 0 ? Color.White : Color.FromArgb(240, 241, 244);
            btnNavSettings.BackColor = index == 1 ? Color.White : Color.FromArgb(240, 241, 244);
            btnNavRemote.BackColor = index == 2 ? Color.White : Color.FromArgb(240, 241, 244);
            btnNavAbout.BackColor = index == 3 ? Color.White : Color.FromArgb(240, 241, 244);
            if (index == 2) RefreshRemoteUi();
        }

        private void BuildStatusPage()
        {
            Label title = new Label();
            title.Text = "Harness 状态";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(16, 14);
            pageStatus.Controls.Add(title);

            picLogo = new PictureBox();
            picLogo.Location = new Point(16, 52);
            picLogo.Size = new Size(44, 44);
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            try
            {
                Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("deepseek-logo.png");
                if (s != null) picLogo.Image = Image.FromStream(s);
            }
            catch { }
            pageStatus.Controls.Add(picLogo);

            lblStatus = new Label();
            lblStatus.AutoSize = true;
            lblStatus.Location = new Point(70, 52);
            lblStatus.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lblStatus.Text = "状态：检测中…";
            pageStatus.Controls.Add(lblStatus);

            lblUrl = new Label();
            lblUrl.AutoSize = false;
            lblUrl.Size = new Size(348, 20);
            lblUrl.AutoEllipsis = true;
            lblUrl.Location = new Point(70, 80);
            lblUrl.ForeColor = Color.DimGray;
            lblUrl.Text = "http://127.0.0.1:" + port;
            pageStatus.Controls.Add(lblUrl);

            btnStart = MakePageButton(pageStatus, "启动", 16, 106);
            btnRestart = MakePageButton(pageStatus, "重启", 150, 106);
            btnStop = MakePageButton(pageStatus, "关闭", 284, 106);
            btnOpen = MakePageButton(pageStatus, "打开界面", 16, 144);
            btnExport = MakePageButton(pageStatus, "导出配置", 150, 144);
            btnImport = MakePageButton(pageStatus, "导入配置", 284, 144);
            lblVersion = new Label();
            lblVersion.AutoSize = true;
            lblVersion.Location = new Point(16, 190);
            lblVersion.ForeColor = Color.DimGray;
            lblVersion.Text = "DSH 版本：检测中…";
            pageStatus.Controls.Add(lblVersion);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Location = new Point(16, 224);
            txtLog.Size = new Size(402, 188);
            txtLog.Font = new Font("Consolas", 9f);
            pageStatus.Controls.Add(txtLog);
        }

        private void BuildSettingsPage()
        {
            Label title = new Label();
            title.Text = "设置";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(16, 14);
            pageSettings.Controls.Add(title);

            int y = 44;
            AddToggle(pageSettings, "开机自启动", "登录 Windows 后自动在后台启动（最小化到托盘）", y, setAutoStart, delegate(bool v) { SettingAutoStart = v; });
            y += 58;
            AddToggle(pageSettings, "关闭窗口时最小化到托盘", "关闭主窗口时不退出，继续在托盘看护 DSH", y, setMinimizeToTray, delegate(bool v) { SettingMinimizeToTray = v; });
            y += 58;
            AddToggle(pageSettings, "启动时自动启动 DSH", "启动器运行后自动启动 DSH Web 服务", y, setAutoStartDsh, delegate(bool v) { SettingAutoStartDsh = v; });
            y += 58;
            AddToggle(pageSettings, "DSH 掉线自动重启", "检测到 DSH 停止时自动重新启动（手动关闭不触发）", y, setWatchdog, delegate(bool v) { SettingWatchdog = v; });
            y += 58;
            AddToggle(pageSettings, "自动更新 DeepSeek Harness", "默认关闭，仅提示有新版；开启后检测到新版弹窗确认", y, setAutoUpdateDsh, delegate(bool v) { SettingAutoUpdateDsh = v; });
            y += 58;
            AddToggle(pageSettings, "自动更新启动器", "默认开启，静默更新；关闭后仅提示有新版", y, setAutoUpdateLauncher, delegate(bool v) { SettingAutoUpdateLauncher = v; });

            btnUpdate = new Button();
            btnUpdate.Text = "检查更新";
            btnUpdate.Location = new Point(16, y + 58);
            btnUpdate.Size = new Size(124, 28);
            btnUpdate.Font = new Font("Microsoft YaHei UI", 9.5f);
            btnUpdate.Click += delegate { ManualUpdateCheck(true); };
            pageSettings.Controls.Add(btnUpdate);

            btnRollback = new Button();
            btnRollback.Location = new Point(148, y + 58);
            btnRollback.Size = new Size(270, 28);
            btnRollback.Font = new Font("Microsoft YaHei UI", 9.5f);
            btnRollback.Click += delegate { ManualRollbackDsh(); };
            pageSettings.Controls.Add(btnRollback);
            RefreshRollbackButton();
        }

        private void RefreshRollbackButton()
        {
            if (btnRollback == null) return;
            string current = EffectiveDshVersion();
            btnRollback.Enabled = current != null;
            btnRollback.Text = current == null
                ? "安装 DSH 指定版本（未安装）"
                : "安装 DSH 指定版本";
        }

        // 从 npm 拉全部历史版本，新到旧排序。拉不到返回空列表。
        private List<string> FetchDshVersions()
        {
            List<string> versions = new List<string>();
            string json = FetchNpmMetadata("application/vnd.npm.install-v1+json", 10000);
            if (json != null)
            {
                foreach (Match m in Regex.Matches(json, "\"version\"\\s*:\\s*\"([^\"]+)\""))
                {
                    string v = m.Groups[1].Value;
                    if (!versions.Contains(v)) versions.Add(v);
                }
            }
            versions.Sort(delegate(string a, string b) { return CompareSemver(b, a); });
            return versions;
        }

        // 更新确认弹窗：立即更新 / 取消。取消表示本次检查不更新。
        private bool ConfirmUpdate(string title, string message)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = title;
                dlg.Size = new Size(380, 190);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.Font = new Font("Microsoft YaHei UI", 10f);
                Label tip = new Label();
                tip.Text = message;
                tip.Location = new Point(16, 14);
                tip.Size = new Size(332, 84);
                dlg.Controls.Add(tip);
                Button ok = new Button();
                ok.Text = "立即更新";
                ok.Location = new Point(16, 108);
                ok.Size = new Size(160, 34);
                ok.DialogResult = DialogResult.OK;
                dlg.Controls.Add(ok);
                Button cancel = new Button();
                cancel.Text = "取消";
                cancel.Location = new Point(188, 108);
                cancel.Size = new Size(160, 34);
                cancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(cancel);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                bool yes = dlg.ShowDialog(this) == DialogResult.OK;
                if (yes) ShowPage(0);
                return yes;
            }
        }

        // 版本选择弹窗，返回选中的版本号，取消返回 null。
        private string PickDshVersion(string current)
        {
            List<string> versions = FetchDshVersions();
            if (versions.Count == 0)
            {
                ShowError("拉取版本列表失败，请检查网络后重试。");
                return null;
            }
            using (Form dlg = new Form())
            {
                dlg.Text = "安装 DSH 指定版本";
                dlg.Size = new Size(340, 420);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.Font = new Font("Microsoft YaHei UI", 10f);
                Label tip = new Label();
                tip.Text = "选择要安装的版本（当前 " + current + "）：";
                tip.AutoSize = true;
                tip.Location = new Point(16, 14);
                dlg.Controls.Add(tip);
                ListBox list = new ListBox();
                list.Location = new Point(16, 42);
                list.Size = new Size(292, 288);
                foreach (string v in versions)
                {
                    string label = v;
                    if (v == current) label += "（当前版本）";
                    else if (v == previousDshVersion) label += "（上一个版本）";
                    list.Items.Add(label);
                }
                int preselect = -1;
                for (int i = 0; i < versions.Count; i++)
                {
                    if (versions[i] == previousDshVersion) { preselect = i; break; }
                }
                if (preselect < 0)
                {
                    for (int i = 0; i < versions.Count; i++)
                    {
                        if (CompareSemver(versions[i], current) < 0) { preselect = i; break; }
                    }
                }
                if (preselect >= 0) list.SelectedIndex = preselect;
                dlg.Controls.Add(list);
                Button ok = new Button();
                ok.Text = "安装选中版本";
                ok.Location = new Point(16, 342);
                ok.Size = new Size(140, 32);
                ok.DialogResult = DialogResult.OK;
                dlg.Controls.Add(ok);
                Button cancel = new Button();
                cancel.Text = "取消";
                cancel.Location = new Point(168, 342);
                cancel.Size = new Size(140, 32);
                cancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(cancel);
                list.DoubleClick += delegate { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                if (list.SelectedIndex < 0) return null;
                return versions[list.SelectedIndex];
            }
        }

        // 手动回退：不存备份，把上一版本重新下载回来再换上。
        // 回退后自动更新不会再把刚回退掉的那个版本装回来，
        // 等出现更新的版本或手动点「检查更新」才会再更新。
        private void ManualRollbackDsh()
        {
            if (busy) return;
            string current = InstalledDshVersion() ?? EffectiveDshVersion();
            if (current == null) return;
            string target = PickDshVersion(current);
            if (target == null) return;
            if (target == current)
            {
                MessageBox.Show(this, "选中的就是当前版本 " + current + "，不用重新安装。", "安装 DSH 指定版本", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool localBackup = BackupDshVersion() == target;
            DialogResult r = MessageBox.Show(this,
                "确定把 DeepSeek Harness 从 " + current + " 切换到 " + target + " 吗？\n\n" + (localBackup
                    ? "本地还留着这个版本，直接换上" + (IsListening() ? "，服务会短暂重启" : "") + "。"
                    : "这个版本会重新下载（需要联网，约几分钟），下载期间服务不受影响；下载好后" + (IsListening() ? "服务会短暂重启" : "直接换上") + "。") + "之后还能在设置里再换回来。",
                "安装 DSH 指定版本", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            ShowPage(0);
            if (!localBackup)
            {
                SetBusy("状态：下载中…");
                bool downloaded = false;
                try
                {
                    Log("下载 DSH " + target + "…");
                    downloaded = DownloadDshVersion(target);
                }
                finally { busy = false; RefreshStatus(); }
                if (!downloaded)
                {
                    Log("下载失败，安装取消，继续使用 " + current);
                    ShowError("下载失败，请检查网络后重试。");
                    return;
                }
            }
            bool wasRunning = IsListening();
            if (wasRunning)
            {
                DoStop();
                if (IsListening()) { Log("无法停止 DSH，安装取消，新版已下载好，下次启动时应用"); return; }
            }
            if (localBackup)
            {
                try
                {
                    string runtime = DshRuntimeDir();
                    if (Directory.Exists(runtime)) Directory.Delete(runtime, true);
                    Directory.Move(BackupDir(), runtime);
                }
                catch (Exception ex) { Log("安装失败：" + ex.Message); return; }
            }
            else if (!SwapInStaging()) return;
            rolledBackFromVersion = CompareSemver(target, current) < 0 ? current : null;
            previousDshVersion = current;
            availableDshVersion = null;
            declinedDshVersion = null;
            SaveSettings();
            Log("DSH 已切换到 " + (InstalledDshVersion() ?? target));
            EnsurePathShim();
            UpdateVersionLabel();
            RefreshRollbackButton();
            if (wasRunning) DoStart();
        }

        private ToggleSwitch AddToggle(Panel page, string titleText, string desc, int y, bool initial, Action<bool> changed)
        {
            Panel card = new Panel();
            card.Location = new Point(16, y);
            card.Size = new Size(402, 54);
            card.BackColor = Color.White;
            card.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Pen p = new Pen(Color.FromArgb(225, 226, 230)))
                using (System.Drawing.Drawing2D.GraphicsPath gp = Ui.RoundedRect(new Rectangle(0, 0, card.Width - 1, card.Height - 1), 10))
                    pe.Graphics.DrawPath(p, gp);
            };
            page.Controls.Add(card);

            Label lt = new Label();
            lt.Text = titleText;
            lt.AutoSize = false;
            lt.Size = new Size(302, 20);
            lt.AutoEllipsis = true;
            lt.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            lt.Location = new Point(16, 12);
            card.Controls.Add(lt);

            Label ld = new Label();
            ld.Text = desc;
            ld.AutoSize = false;
            ld.Size = new Size(302, 18);
            ld.AutoEllipsis = true;
            ld.Font = new Font("Microsoft YaHei UI", 8.5f);
            ld.ForeColor = Color.Gray;
            ld.Location = new Point(16, 36);
            card.Controls.Add(ld);

            ToggleSwitch ts = new ToggleSwitch();
            ts.Location = new Point(card.Width - ts.Width - 16, 18);
            ts.Checked = initial;
            ts.CheckedChanged += delegate { changed(ts.Checked); };
            card.Controls.Add(ts);
            return ts;
        }

        // ---------- 远程访问：局域网直连 + 认证插件 + Webhook 通知 ----------

        private const string RemotePluginSpec = "@xgone/dsh-remote@0.4.5";
        private static readonly string[] NotifyPresets = new string[] { "Bark", "ntfy", "Telegram", "Discord", "飞书", "钉钉", "企业微信", "Server酱", "自定义" };

        private class LanAddr
        {
            public string Ip;
            public string Name;
            public int Rank;
            public bool HasGateway;
            public bool IsTailscale;
            public string DnsName; // Tailscale MagicDNS 域名，可为 null
            public override string ToString()
            {
                if (IsTailscale) return (string.IsNullOrEmpty(DnsName) ? Ip : DnsName) + "  (Tailscale)";
                return Ip + "  (" + Name + ")";
            }
        }

        // Tailscale 地址段 100.64.0.0/10
        private static bool IsTailscaleIp(string ip)
        {
            IPAddress addr;
            if (string.IsNullOrEmpty(ip) || !IPAddress.TryParse(ip, out addr)) return false;
            byte[] b = addr.GetAddressBytes();
            return b.Length == 4 && b[0] == 100 && b[1] >= 64 && b[1] <= 127;
        }

        private Label MakeRemoteLabel(string text, int y, bool bold)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = false;
            l.Size = new Size(402, 20);
            l.Location = new Point(16, y);
            if (bold) l.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            pageRemote.Controls.Add(l);
            return l;
        }

        private void BuildRemotePage()
        {
            Label title = new Label();
            title.Text = "远程访问";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(16, 14);
            pageRemote.Controls.Add(title);

            tsRemote = AddToggle(pageRemote, "开启远程访问", "同一 Wi-Fi 或 Tailscale 组网可用账号密码登录", 44, setRemoteEnabled,
                delegate(bool v) { OnRemoteToggle(v); });

            lblRemoteStatus = MakeRemoteLabel("远程访问：未开启", 108, true);
            lblRemoteUrl = MakeRemoteLabel("", 130, false);
            lblRemoteUrl.Size = new Size(402, 36);
            lblRemoteUrl.ForeColor = Color.FromArgb(0, 100, 200);
            btnCopyRemote = new Button();
            btnCopyRemote.Text = "复制局域网地址";
            btnCopyRemote.Location = new Point(16, 172);
            btnCopyRemote.Size = new Size(124, 28);
            btnCopyRemote.Click += delegate
            {
                string url = LanUrl();
                if (url == null) { Log("还没有可用的局域网地址"); return; }
                try { Clipboard.SetText(url + "/"); Log("已复制局域网地址：" + url); } catch { }
            };
            pageRemote.Controls.Add(btnCopyRemote);

            btnCopyRemoteIp = new Button();
            btnCopyRemoteIp.Text = "复制 IP 地址";
            btnCopyRemoteIp.Location = new Point(150, 172);
            btnCopyRemoteIp.Size = new Size(124, 28);
            btnCopyRemoteIp.Click += delegate
            {
                string url = LanIpUrl();
                if (url == null) { Log("还没有可用的 IP 地址"); return; }
                try { Clipboard.SetText(url + "/"); Log("已复制 IP 地址：" + url); } catch { }
            };
            pageRemote.Controls.Add(btnCopyRemoteIp);

            btnCheckLan = new Button();
            btnCheckLan.Text = "检测访问";
            btnCheckLan.Location = new Point(150, 172);
            btnCheckLan.Size = new Size(124, 28);
            btnCheckLan.Click += delegate { CheckLanAccess(); };
            pageRemote.Controls.Add(btnCheckLan);

            Label lblLanIp = MakeRemoteLabel("访问地址：", 216, false);
            lblLanIp.Size = new Size(80, 20);
            cmbLanIp = new ComboBox();
            cmbLanIp.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbLanIp.Location = new Point(100, 212);
            cmbLanIp.Size = new Size(248, 24);
            cmbLanIp.Font = new Font("Microsoft YaHei UI", 9f);
            cmbLanIp.DropDownWidth = 340;
            cmbLanIp.SelectedIndexChanged += delegate
            {
                if (syncingLanCombo) return;
                LanAddr a = cmbLanIp.SelectedItem as LanAddr;
                if (a == null || a.Ip == lanIp) return;
                lanIp = a.Ip;
                remoteArgsApplied = false;
                SaveSettings();
                Log("局域网地址已改为 " + lanIp + "，重启 DSH 后生效");
                if (setRemoteEnabled) StopLanForwarder();
                RefreshRemoteUi();
                if (setRemoteEnabled && IsListening() && !busy)
                {
                    if (MessageBox.Show("更改局域网地址需要重启 DSH 才能生效。\n\n是否现在重启？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        RestartForRemote();
                }
            };
            pageRemote.Controls.Add(cmbLanIp);
            Button btnLanRefresh = new Button();
            btnLanRefresh.Text = "刷新";
            btnLanRefresh.Location = new Point(354, 211);
            btnLanRefresh.Size = new Size(64, 26);
            btnLanRefresh.Click += delegate { ReloadLanIps(true); RefreshTailscaleStatus(); };
            pageRemote.Controls.Add(btnLanRefresh);

            lblTailscaleStatus = MakeRemoteLabel("Tailscale：检测中…", 252, true);
            lblTailscaleStatus.Size = new Size(168, 20);
            btnTailscale = new Button();
            btnTailscale.Text = "快捷安装";
            btnTailscale.Location = new Point(190, 248);
            btnTailscale.Size = new Size(110, 28);
            btnTailscale.Font = new Font("Microsoft YaHei UI", 8.5f);
            btnTailscale.Visible = false;
            btnTailscale.Click += delegate { OnTailscaleButton(); };
            pageRemote.Controls.Add(btnTailscale);
            btnTailscaleUninstall = new Button();
            btnTailscaleUninstall.Text = "卸载 Tailscale";
            btnTailscaleUninstall.Location = new Point(308, 248);
            btnTailscaleUninstall.Size = new Size(110, 28);
            btnTailscaleUninstall.Font = new Font("Microsoft YaHei UI", 8.5f);
            btnTailscaleUninstall.Visible = false;
            btnTailscaleUninstall.Click += delegate { UninstallTailscale(); };
            pageRemote.Controls.Add(btnTailscaleUninstall);

            lblPluginStatus = MakeRemoteLabel("认证插件：检测中…", 286, true);
            lblPluginStatus.Size = new Size(270, 20);
            btnPlugin = new Button();
            btnPlugin.Text = "安装认证插件";
            btnPlugin.Location = new Point(294, 282);
            btnPlugin.Size = new Size(124, 28);
            btnPlugin.Click += delegate
            {
                if (PluginInstalled()) RemovePlugin(); else InstallPlugin(true);
            };
            pageRemote.Controls.Add(btnPlugin);

            MakeRemoteLabel("地址变化通知", 320, true);
            cmbNotify = new ComboBox();
            cmbNotify.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbNotify.Location = new Point(16, 344);
            cmbNotify.Size = new Size(110, 24);
            foreach (string p in NotifyPresets) cmbNotify.Items.Add(p);
            cmbNotify.SelectedItem = notifyPreset;
            if (cmbNotify.SelectedIndex < 0) cmbNotify.SelectedIndex = 0;
            cmbNotify.SelectedIndexChanged += delegate
            {
                notifyPreset = Convert.ToString(cmbNotify.SelectedItem);
                SaveSettings();
                RefreshNotifyHint();
            };
            pageRemote.Controls.Add(cmbNotify);

            txtNotifyUrl = new TextBox();
            txtNotifyUrl.Location = new Point(134, 344);
            txtNotifyUrl.Size = new Size(284, 24);
            txtNotifyUrl.Text = notifyUrl;
            txtNotifyUrl.Leave += delegate { notifyUrl = txtNotifyUrl.Text.Trim(); SaveSettings(); };
            pageRemote.Controls.Add(txtNotifyUrl);

            txtNotifyBody = new TextBox();
            txtNotifyBody.Location = new Point(16, 374);
            txtNotifyBody.Size = new Size(402, 24);
            txtNotifyBody.Text = notifyBody;
            txtNotifyBody.Leave += delegate { notifyBody = txtNotifyBody.Text; SaveSettings(); };
            pageRemote.Controls.Add(txtNotifyBody);

            lblNotifyHint = MakeRemoteLabel("", 404, false);
            lblNotifyHint.Size = new Size(402, 36);
            lblNotifyHint.ForeColor = Color.Gray;
            lblNotifyHint.Font = new Font("Microsoft YaHei UI", 8.5f);

            btnNotifySave = new Button();
            btnNotifySave.Text = "保存通知设置";
            btnNotifySave.Location = new Point(16, 442);
            btnNotifySave.Size = new Size(124, 28);
            btnNotifySave.Click += delegate
            {
                notifyUrl = txtNotifyUrl.Text.Trim();
                notifyBody = txtNotifyBody.Text;
                SaveSettings();
                Log("通知设置已保存");
            };
            pageRemote.Controls.Add(btnNotifySave);

            btnNotifyTest = new Button();
            btnNotifyTest.Text = "发送测试通知";
            btnNotifyTest.Location = new Point(150, 442);
            btnNotifyTest.Size = new Size(124, 28);
            btnNotifyTest.Click += delegate
            {
                notifyUrl = txtNotifyUrl.Text.Trim();
                notifyBody = txtNotifyBody.Text;
                SaveSettings();
                SendNotifyAsync("DSH 启动器测试通知\n" + (LanUrlsText() ?? "（未开启局域网访问）"), LanUrl() ?? "");
            };
            pageRemote.Controls.Add(btnNotifyTest);

            lblRemoteHint = MakeRemoteLabel("启动器仅提供 Tailscale 快捷安装/卸载入口，不管理其账号与连接。局域网打不开请允许防火墙、关闭 AP 隔离。", 472, false);
            lblRemoteHint.Size = new Size(402, 34);
            lblRemoteHint.ForeColor = Color.Gray;
            lblRemoteHint.Font = new Font("Microsoft YaHei UI", 8.5f);

            RefreshNotifyHint();
            ReloadLanIps(false);
            RefreshRemoteUi();
            RefreshTailscaleStatus();
        }

        private void RefreshNotifyHint()
        {
            if (lblNotifyHint == null) return;
            txtNotifyBody.Visible = notifyPreset == "自定义";
            int hintY = txtNotifyBody.Visible ? 404 : 374;
            lblNotifyHint.Location = new Point(16, hintY);
            if (btnNotifySave != null) btnNotifySave.Location = new Point(16, hintY + 38);
            if (btnNotifyTest != null) btnNotifyTest.Location = new Point(150, hintY + 38);
            if (lblRemoteHint != null) lblRemoteHint.Location = new Point(16, hintY + 74);
            string hint;
            if (notifyPreset == "Bark") hint = "填 Bark 地址，如 https://api.day.app/你的Key/DSH远程/{url}（{url} 会替换成局域网地址）";
            else if (notifyPreset == "ntfy") hint = "填 ntfy 地址，如 https://ntfy.sh/你的主题名";
            else if (notifyPreset == "Telegram") hint = "填 Telegram 机器人 sendMessage 地址，并带上 chat_id 参数";
            else if (notifyPreset == "Discord") hint = "填 Discord 频道的 Webhook 地址";
            else if (notifyPreset == "飞书" || notifyPreset == "钉钉" || notifyPreset == "企业微信") hint = "填群机器人的 Webhook 地址";
            else if (notifyPreset == "Server酱") hint = "填 Server酱的 .send 地址（带 SendKey）";
            else hint = "填任意 Webhook 地址；下方请求体模板里 {msg} 是通知文本，{url} 是局域网地址";
            lblNotifyHint.Text = hint;
        }

        private string LanUrl()
        {
            if (string.IsNullOrEmpty(lanIp)) return null;
            string host = (IsTailscaleIp(lanIp) && !string.IsNullOrEmpty(tailscaleDnsName)) ? tailscaleDnsName : lanIp;
            return "http://" + host + ":" + port;
        }

        private string LanIpUrl()
        {
            if (string.IsNullOrEmpty(lanIp)) return null;
            return "http://" + lanIp + ":" + port;
        }

        private string LanDnsUrl()
        {
            if (!IsTailscaleIp(lanIp) || string.IsNullOrEmpty(tailscaleDnsName)) return null;
            return "http://" + tailscaleDnsName + ":" + port;
        }

        // 通知/日志用：Tailscale 时域名和 IP 都带上，局域网时只有 IP 地址
        private string LanUrlsText()
        {
            string dns = LanDnsUrl();
            string ip = LanIpUrl();
            if (dns != null) return "域名地址：" + dns + "/\nIP 地址：" + ip + "/";
            return ip == null ? null : "局域网地址：" + ip + "/";
        }

        // 带超时地运行外部命令并捕获输出。stdout/stderr 异步读取，
        // 超时杀进程返回 null，避免 CLI 卡住时 ReadToEnd 永久阻塞。
        private static string RunCaptureWithTimeout(string exe, string args, int timeoutMs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process proc = Process.Start(psi))
                {
                    StringBuilder sb = new StringBuilder();
                    proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) { lock (sb) sb.AppendLine(e.Data); }
                    };
                    proc.ErrorDataReceived += delegate { };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        return null;
                    }
                    proc.WaitForExit(); // 等异步读取收尾
                    lock (sb) return sb.ToString();
                }
            }
            catch { return null; }
        }

        // 同步调 tailscale CLI 取 MagicDNS 域名（Self.DNSName），失败/超时返回 null。
        private static string QueryTailscaleDnsName()
        {
            string exe = TailscaleExePath();
            if (!File.Exists(exe)) return null;
            string output = RunCaptureWithTimeout(exe, "status --json", 3000);
            return output == null ? null : ParseTailscaleDnsName(output);
        }

        private static string TailscaleExePath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe");
        }

        // 0 检测中 1 未安装 2 已安装未登录/未连接（含 CLI 超时/无响应） 3 已连接
        private static int DetectTailscaleState()
        {
            string exe = TailscaleExePath();
            if (!File.Exists(exe)) return 1;
            string output = RunCaptureWithTimeout(exe, "status --json", 4000);
            if (output == null) return 2;
            if (output.IndexOf("\"BackendState\": \"Running\"") >= 0 || output.IndexOf("\"BackendState\":\"Running\"") >= 0) return 3;
            return 2;
        }

        private void RefreshTailscaleStatus()
        {
            if (lblTailscaleStatus == null || tailscaleBusy || tailscaleChecking) return;
            tailscaleChecking = true;
            Thread t = new Thread(delegate()
            {
                int state = DetectTailscaleState();
                tailscaleChecking = false;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        tailscaleState = state;
                        if (lblTailscaleStatus == null) return;
                        if (state == 1)
                        {
                            lblTailscaleStatus.Text = "Tailscale：未安装";
                            btnTailscale.Text = "快捷安装";
                            btnTailscale.Location = new Point(308, 248); // 单按钮右对齐
                            btnTailscale.Visible = true;
                            btnTailscale.Enabled = true;
                            btnTailscaleUninstall.Visible = false;
                        }
                        else if (state == 2)
                        {
                            lblTailscaleStatus.Text = "Tailscale：未连接";
                            btnTailscale.Text = "打开 Tailscale";
                            btnTailscale.Location = new Point(190, 248);
                            btnTailscale.Visible = true;
                            btnTailscale.Enabled = true;
                            btnTailscaleUninstall.Visible = true;
                            btnTailscaleUninstall.Enabled = true;
                        }
                        else
                        {
                            lblTailscaleStatus.Text = "Tailscale：已连接";
                            btnTailscale.Visible = false;
                            btnTailscaleUninstall.Visible = true;
                            btnTailscaleUninstall.Enabled = true;
                        }
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnTailscaleButton()
        {
            if (tailscaleState == 1) InstallTailscale();
            else OpenTailscaleLogin();
        }

        private void OpenTailscaleLogin()
        {
            try
            {
                string gui = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale-ipn.exe");
                if (File.Exists(gui)) Process.Start(gui);
                else Process.Start(TailscaleExePath(), "up");
                Log("已打开 Tailscale，登录与连接请在 Tailscale 本身操作（与手机同一账号）");
            }
            catch (Exception ex) { Log("打开 Tailscale 失败：" + ex.Message); }
        }

        // 快捷卸载：只调起 Tailscale 官方卸载程序，不干涉其账号与配置。
        private void UninstallTailscale()
        {
            if (tailscaleBusy) return;
            if (MessageBox.Show("将打开 Tailscale 官方卸载程序。\n启动器只提供快捷入口，不管理 Tailscale 的账号与连接。\n\n是否继续？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                string uninstall = FindTailscaleUninstallString();
                if (string.IsNullOrEmpty(uninstall))
                {
                    MessageBox.Show(this, "没有找到 Tailscale 的卸载入口，可在 Windows「设置 → 应用」里卸载。", "DeepSeek 启动器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ProcessStartInfo psi;
                string trimmed = uninstall.Trim();
                if (trimmed.StartsWith("\""))
                {
                    int end = trimmed.IndexOf("\"", 1);
                    psi = new ProcessStartInfo(trimmed.Substring(1, end - 1), trimmed.Substring(end + 1).Trim());
                }
                else
                {
                    int sp = trimmed.IndexOf(' ');
                    psi = sp > 0
                        ? new ProcessStartInfo(trimmed.Substring(0, sp), trimmed.Substring(sp + 1).Trim())
                        : new ProcessStartInfo(trimmed);
                }
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                Log("已打开 Tailscale 官方卸载程序");
            }
            catch (Exception ex) { Log("打开 Tailscale 卸载程序失败：" + ex.Message); }
        }

        private static string FindTailscaleUninstallString()
        {
            string[] roots = new string[]
            {
                "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall"
            };
            foreach (string root in roots)
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(root))
                    {
                        if (k == null) continue;
                        foreach (string name in k.GetSubKeyNames())
                        {
                            using (RegistryKey sub = k.OpenSubKey(name))
                            {
                                if (sub == null) continue;
                                string display = sub.GetValue("DisplayName") as string;
                                if (display != null && display.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    string quiet = sub.GetValue("QuietUninstallString") as string;
                                    if (!string.IsNullOrEmpty(quiet)) return quiet;
                                    string normal = sub.GetValue("UninstallString") as string;
                                    if (!string.IsNullOrEmpty(normal)) return normal;
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        // 快捷安装：官方地址下载到数据目录，校验签名后静默安装（UAC 由系统弹窗）。
        // 只负责把官方安装包跑起来，不管理 Tailscale 的账号与连接。
        private void InstallTailscale()
        {
            if (tailscaleBusy) return;
            tailscaleBusy = true;
            btnTailscale.Enabled = false;
            Thread t = new Thread(delegate()
            {
                try
                {
                    string dir = LauncherDataDir();
                    Directory.CreateDirectory(dir);
                    string setup = Path.Combine(dir, "tailscale-setup-latest.exe");
                    SetTailscaleStatusText("正在下载 Tailscale 安装包…");
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "DeepSeekLauncher");
                        wc.DownloadProgressChanged += delegate(object sender, DownloadProgressChangedEventArgs e)
                        {
                            SetTailscaleStatusText("正在下载 Tailscale 安装包… " + e.ProgressPercentage + "%");
                        };
                        wc.DownloadFileAsync(new Uri("https://pkgs.tailscale.com/stable/tailscale-setup-latest.exe"), setup);
                        while (wc.IsBusy) Thread.Sleep(200);
                    }
                    if (!File.Exists(setup) || new FileInfo(setup).Length < 100000)
                        throw new Exception("安装包下载不完整");
                    try
                    {
                        System.Security.Cryptography.X509Certificates.X509Certificate cert =
                            System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(setup);
                        if (cert == null || cert.Subject.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) < 0)
                            throw new Exception("安装包签名校验未通过");
                    }
                    catch (System.Security.Cryptography.CryptographicException)
                    {
                        throw new Exception("安装包签名校验未通过");
                    }
                    SetTailscaleStatusText("正在安装 Tailscale，请在系统弹窗确认…");
                    ProcessStartInfo psi = new ProcessStartInfo(setup, "/quiet /norestart");
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    using (Process proc = Process.Start(psi))
                    {
                        proc.WaitForExit();
                    }
                    tailscaleBusy = false;
                    int state = DetectTailscaleState();
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            Log(state == 1 ? "Tailscale 安装未完成，可重试快捷安装" : "Tailscale 安装完成，登录与连接请在 Tailscale 本身操作");
                            RefreshTailscaleStatus();
                            ReloadLanIps(true);
                            if (state != 1) OpenTailscaleLogin();
                        });
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    tailscaleBusy = false;
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            Log("快捷安装 Tailscale 失败：" + ex.Message);
                            MessageBox.Show(this, "快捷安装 Tailscale 失败：" + ex.Message + "\n可到 tailscale.com/download 手动下载安装。", "DeepSeek 启动器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            RefreshTailscaleStatus();
                        });
                    }
                    catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SetTailscaleStatusText(string text)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate { if (lblTailscaleStatus != null) lblTailscaleStatus.Text = text; });
            }
            catch { }
        }

        // 后台获取域名并刷新界面；失败保持 null 只用 IP，不阻塞 UI。
        private void FetchTailscaleDnsName()
        {
            if (tailscaleDnsFetching || !string.IsNullOrEmpty(tailscaleDnsName)) return;
            tailscaleDnsFetching = true;
            Thread t = new Thread(delegate()
            {
                string dns = QueryTailscaleDnsName();
                tailscaleDnsFetching = false;
                if (string.IsNullOrEmpty(dns)) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        tailscaleDnsName = dns;
                        SaveSettings();
                        foreach (LanAddr a in lanAddrs) if (a.IsTailscale) a.DnsName = dns;
                        if (cmbLanIp != null)
                        {
                            syncingLanCombo = true;
                            try
                            {
                                object sel = cmbLanIp.SelectedItem;
                                cmbLanIp.Items.Clear();
                                foreach (LanAddr a in lanAddrs) cmbLanIp.Items.Add(a);
                                cmbLanIp.SelectedItem = sel;
                            }
                            finally { syncingLanCombo = false; }
                        }
                        Log("Tailscale 域名：" + dns);
                        RefreshRemoteUi();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private static string ParseTailscaleDnsName(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int self = json.IndexOf("\"Self\"");
            if (self < 0) return null;
            int key = json.IndexOf("\"DNSName\"", self);
            if (key < 0) return null;
            int colon = json.IndexOf(':', key);
            if (colon < 0) return null;
            int q1 = json.IndexOf('"', colon);
            if (q1 < 0) return null;
            int q2 = json.IndexOf('"', q1 + 1);
            if (q2 < 0) return null;
            string dns = json.Substring(q1 + 1, q2 - q1 - 1).Trim().TrimEnd('.');
            if (dns.Length == 0 || dns.IndexOf('.') < 0) return null;
            foreach (char c in dns)
                if (!(char.IsLetterOrDigit(c) || c == '.' || c == '-')) return null;
            return dns;
        }

        private void CheckLanAccess()
        {
            string url = LanUrl();
            bool dsh = IsListening();
            bool listening = lanForwarding && LanListenerAlive();
            string probe;
            bool probeOk = false;
            if (url != null && listening)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url + "/");
                    req.Timeout = 5000;
                    req.UserAgent = "DeepSeekLauncher";
                    req.Proxy = null;
                    try
                    {
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        {
                            probe = "正常（HTTP " + (int)resp.StatusCode + "）";
                            probeOk = true;
                        }
                    }
                    catch (WebException wex)
                    {
                        if (wex.Response != null)
                        {
                            using (HttpWebResponse resp = (HttpWebResponse)wex.Response)
                            {
                                probe = "有响应（HTTP " + (int)resp.StatusCode + "）";
                                probeOk = true;
                            }
                        }
                        else probe = "失败：" + wex.Message;
                    }
                }
                catch (Exception ex) { probe = "失败：" + ex.Message; }
            }
            else
            {
                probe = listening ? "未测试（没有局域网地址）" : "未测试（转发未监听）";
            }
            bool tsAddr = IsTailscaleIp(lanIp);
            string fw = tsAddr ? "Tailscale 组网内访问，跳过局域网防火墙规则检测" : CheckFirewallStatus();
            bool fwOk = tsAddr || fw.StartsWith("已放行") || fw.StartsWith("未启用");
            bool allOk = dsh && listening && probeOk && fwOk;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("局域网访问检测");
            sb.AppendLine();
            sb.AppendLine("DSH 服务：" + (dsh ? "运行中" : "未运行"));
            sb.AppendLine("局域网转发：" + (listening ? "监听 " + (url ?? "") : "未监听"));
            sb.AppendLine("本机经局域网地址访问：" + probe);
            sb.AppendLine("Windows 防火墙：" + fw);
            sb.AppendLine();
            if (url != null) sb.AppendLine(tsAddr ? "手机请保持 Tailscale 开启后打开：" + url + "/" : "手机请连同一个 Wi-Fi 后打开：" + url + "/");
            if (allOk) sb.AppendLine("本机链路正常。若手机仍打不开，请检查路由器 AP 隔离/访客网络隔离，以及手机是否走了代理或 VPN。");
            else sb.AppendLine("存在异常项，请先按上面的提示处理（开启局域网访问、启动 DSH，或放行 Windows 防火墙）。");
            MessageBox.Show(this, sb.ToString(), "检测访问", MessageBoxButtons.OK, allOk ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private bool LanListenerAlive()
        {
            if (string.IsNullOrEmpty(lanIp)) return false;
            try
            {
                IPAddress ip = IPAddress.Parse(lanIp);
                foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                    if (ep.Port == port && ep.Address.Equals(ip)) return true;
            }
            catch { }
            return false;
        }

        private string CheckFirewallStatus()
        {
            try
            {
                Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (t == null) return "无法检测（找不到 Windows 防火墙接口）";
                object fw = Activator.CreateInstance(t);
                int profiles = Convert.ToInt32(t.InvokeMember("CurrentProfileTypes", BindingFlags.GetProperty, null, fw, null));
                string pname = (profiles & 1) != 0 ? "域" : ((profiles & 2) != 0 ? "专用" : ((profiles & 4) != 0 ? "公用" : "未知"));
                bool enabled = false;
                foreach (int p in new int[] { 1, 2, 4 })
                {
                    if ((profiles & p) == 0) continue;
                    object ev = t.InvokeMember("FirewallEnabled", BindingFlags.GetProperty, null, fw, new object[] { p });
                    if (Convert.ToBoolean(ev)) { enabled = true; break; }
                }
                if (!enabled) return "未启用（不拦截，当前网络：" + pname + "）";
                object rules = t.InvokeMember("Rules", BindingFlags.GetProperty, null, fw, null);
                bool allow = false, block = false;
                string blockName = null;
                string exe = Application.ExecutablePath;
                foreach (object r in (System.Collections.IEnumerable)rules)
                {
                    try
                    {
                        Type rt = r.GetType();
                        if (!Convert.ToBoolean(rt.InvokeMember("Enabled", BindingFlags.GetProperty, null, r, null))) continue;
                        if (Convert.ToInt32(rt.InvokeMember("Direction", BindingFlags.GetProperty, null, r, null)) != 1) continue;
                        int ruleProfiles = Convert.ToInt32(rt.InvokeMember("Profiles", BindingFlags.GetProperty, null, r, null));
                        if ((ruleProfiles & profiles) == 0) continue;
                        int protocol = Convert.ToInt32(rt.InvokeMember("Protocol", BindingFlags.GetProperty, null, r, null));
                        if (protocol != 6 && protocol != 256) continue;
                        string localPorts = Convert.ToString(rt.InvokeMember("LocalPorts", BindingFlags.GetProperty, null, r, null));
                        if (!FirewallPortMatches(localPorts, port)) continue;
                        string app = Convert.ToString(rt.InvokeMember("ApplicationName", BindingFlags.GetProperty, null, r, null));
                        if (!string.IsNullOrEmpty(app) && !string.Equals(app.Trim(), exe, StringComparison.OrdinalIgnoreCase)) continue;
                        string remote = Convert.ToString(rt.InvokeMember("RemoteAddresses", BindingFlags.GetProperty, null, r, null));
                        if (!FirewallRemoteMatches(remote)) continue;
                        int action = Convert.ToInt32(rt.InvokeMember("Action", BindingFlags.GetProperty, null, r, null));
                        if (action == 0)
                        {
                            block = true;
                            blockName = Convert.ToString(rt.InvokeMember("Name", BindingFlags.GetProperty, null, r, null));
                        }
                        else if (action == 1) allow = true;
                    }
                    catch { }
                }
                if (block) return "被阻止（命中阻止规则：" + (blockName ?? "未知") + "；当前网络：" + pname + "）";
                if (allow) return "已放行（当前网络：" + pname + "）";
                return "未找到放行规则（可能被默认拦截；当前网络：" + pname + "）";
            }
            catch (Exception ex) { return "检测失败：" + ex.Message; }
        }

        private static bool FirewallPortMatches(string ports, int p)
        {
            if (string.IsNullOrEmpty(ports)) return true;
            string s = ports.Trim();
            if (s == "*" || s.Equals("Any", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string part in s.Split(','))
            {
                string x = part.Trim();
                int dash = x.IndexOf('-');
                if (dash > 0)
                {
                    int a, b;
                    if (int.TryParse(x.Substring(0, dash), out a) && int.TryParse(x.Substring(dash + 1), out b) && p >= a && p <= b) return true;
                }
                else
                {
                    int v;
                    if (int.TryParse(x, out v) && v == p) return true;
                }
            }
            return false;
        }

        private static bool FirewallRemoteMatches(string remote)
        {
            if (string.IsNullOrEmpty(remote)) return true;
            foreach (string part in remote.Split(','))
            {
                string s = part.Trim();
                if (s == "*" || s.Equals("Any", StringComparison.OrdinalIgnoreCase) || s.Equals("LocalSubnet", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private string LocalOpenUrl()
        {
            if (!string.IsNullOrEmpty(capturedUrl))
            {
                try
                {
                    Uri u = new Uri(capturedUrl);
                    UriBuilder b = new UriBuilder(u);
                    b.Host = "127.0.0.1";
                    b.Port = port;
                    return b.Uri.ToString();
                }
                catch { }
            }
            return "http://127.0.0.1:" + port + "/";
        }

        private void ReloadLanIps(bool interactive)
        {
            string oldIp = lanIp;
            List<LanAddr> list = new List<LanAddr>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    string desc = (ni.Description ?? "") + " " + (ni.Name ?? "");
                    bool isTailscale = desc.IndexOf("tailscale", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isTailscale)
                    {
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                        if (Regex.IsMatch(desc, @"virtual|vmware|hyper-v|vbox|virtualbox|tap|tun|wintun|clash|zerotier|docker|wsl|loopback|bluetooth|cfw", RegexOptions.IgnoreCase)) continue;
                    }
                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool hasGateway = false;
                    foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                    {
                        if (gw.Address.AddressFamily == AddressFamily.InterNetwork) { hasGateway = true; break; }
                    }
                    int rank = isTailscale ? 2 : ((ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                        || ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                        || ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet
                        || ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT
                        || ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetFx) ? 0 : 1);
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;
                        byte[] b = ua.Address.GetAddressBytes();
                        if (b[0] == 169 && b[1] == 254) continue;
                        if (isTailscale && !IsTailscaleIp(ua.Address.ToString())) continue;
                        LanAddr a = new LanAddr();
                        a.Ip = ua.Address.ToString();
                        a.Name = ni.Name;
                        a.HasGateway = hasGateway && !isTailscale;
                        a.Rank = rank;
                        a.IsTailscale = isTailscale;
                        if (isTailscale) a.DnsName = tailscaleDnsName;
                        bool dup = false;
                        foreach (LanAddr e in list) if (e.Ip == a.Ip) { dup = true; break; }
                        if (!dup) list.Add(a);
                    }
                }
            }
            catch { }
            list.Sort(delegate(LanAddr x, LanAddr y)
            {
                int c = x.HasGateway.CompareTo(y.HasGateway);
                if (c != 0) return -c;
                c = x.Rank.CompareTo(y.Rank);
                if (c != 0) return c;
                return string.Compare(x.Ip, y.Ip, StringComparison.Ordinal);
            });
            lanAddrs = list;
            syncingLanCombo = true;
            try
            {
                cmbLanIp.Items.Clear();
                foreach (LanAddr a in lanAddrs) cmbLanIp.Items.Add(a);
                LanAddr match = null;
                if (oldIp != null)
                    foreach (LanAddr a in lanAddrs) if (a.Ip == oldIp) { match = a; break; }
                if (match == null && oldIp != null)
                {
                    // 保存的地址暂时枚举不到（如 Tailscale 未连上）时保留它，
                    // 不要擅自切换到其他地址并覆盖注册表。
                    match = new LanAddr();
                    match.Ip = oldIp;
                    match.Name = "已保存";
                    match.IsTailscale = IsTailscaleIp(oldIp);
                    match.DnsName = tailscaleDnsName;
                    lanAddrs.Insert(0, match);
                    cmbLanIp.Items.Insert(0, match);
                }
                if (match == null && lanAddrs.Count > 0) match = lanAddrs[0];
                if (match != null)
                {
                    lanIp = match.Ip;
                    cmbLanIp.SelectedItem = match;
                }
                else
                {
                    lanIp = null;
                }
            }
            finally { syncingLanCombo = false; }
            if (oldIp != lanIp)
            {
                remoteArgsApplied = false;
                if (setRemoteEnabled) StopLanForwarder();
                SaveSettings();
                if (oldIp != null) Log("局域网地址已更新：" + (lanIp ?? "无可用地址"));
            }
            RefreshRemoteUi();
            FetchTailscaleDnsName();
            if (interactive && setRemoteEnabled && oldIp != lanIp && lanIp != null && IsListening() && !busy)
            {
                if (MessageBox.Show("检测到局域网地址变化，需要重启 DSH 才能生效。\n\n是否现在重启？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    RestartForRemote();
            }
        }

        private void RefreshRemoteUi()
        {
            if (lblRemoteStatus == null) return;
            string url = LanUrl();
            if (!setRemoteEnabled) lblRemoteStatus.Text = "远程访问：未开启";
            else if (remoteArgsBroken) lblRemoteStatus.Text = "远程访问：当前 DSH 不支持远程参数，已回退本机模式";
            else if (string.IsNullOrEmpty(lanIp)) lblRemoteStatus.Text = "远程访问：未找到可用地址";
            else if (lanForwarding) lblRemoteStatus.Text = "远程访问：运行中";
            else if (!string.IsNullOrEmpty(lanForwardError)) lblRemoteStatus.Text = "远程访问：监听启动失败（" + lanForwardError + "）";
            else if (IsListening()) lblRemoteStatus.Text = "远程访问：等待生效（请重启 DSH）";
            else lblRemoteStatus.Text = "远程访问：已开启（启动 DSH 后生效）";
            string dnsUrl = LanDnsUrl();
            if (setRemoteEnabled && dnsUrl != null)
                lblRemoteUrl.Text = dnsUrl + "/\n" + LanIpUrl() + "/";
            else
                lblRemoteUrl.Text = (setRemoteEnabled && url != null) ? url + "/" : "";
            if (btnCopyRemote != null)
            {
                bool dual = dnsUrl != null;
                btnCopyRemote.Text = dual ? "复制域名地址" : "复制局域网地址";
                btnCopyRemoteIp.Visible = dual;
                btnCheckLan.Location = new Point(dual ? 284 : 150, 172);
            }
            string ver = PluginVersion();
            lblPluginStatus.Text = ver != null ? "认证插件：已安装 " + ver : "认证插件：未安装";
            btnPlugin.Text = ver != null ? "卸载认证插件" : "安装认证插件";
            if (lblUrl != null && IsListening())
                lblUrl.Text = "http://127.0.0.1:" + port + (setRemoteEnabled && lanForwarding && url != null ? "   局域网：" + url : "");
        }

        private void OnRemoteToggle(bool v)
        {
            if (busy) { tsRemote.Checked = setRemoteEnabled; return; }
            if (v)
            {
                if (!PluginInstalled())
                {
                    if (MessageBox.Show("局域网访问需要认证插件 dsh-remote（账号密码登录，锁定版本 0.4.5）。\n\n是否现在安装？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    {
                        tsRemote.Checked = false;
                        return;
                    }
                    if (!InstallPlugin(false)) { tsRemote.Checked = false; return; }
                }
                ReloadLanIps(false);
                if (string.IsNullOrEmpty(lanIp))
                {
                    MessageBox.Show("没有找到可用的局域网地址。\n请确认电脑已连接 Wi-Fi 或网线，然后点「刷新」。", "DeepSeek 启动器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    tsRemote.Checked = false;
                    return;
                }
                setRemoteEnabled = true;
                remoteArgsBroken = false;
                EnsurePluginLanConfig();
                SaveSettings();
                Log("局域网访问已开启，地址：\n" + LanUrlsText());
                if (IsListening())
                {
                    if (remoteArgsApplied)
                    {
                        StartLanForwarder();
                        if (lanForwarding) NotifyLanUrl();
                    }
                    else if (MessageBox.Show("DSH 正在运行，开启局域网访问需要重启 DSH 才能生效（当前会话会断开）。\n\n是否现在重启？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        RestartForRemote();
                    else
                        Log("局域网访问将在下次启动 DSH 时生效");
                }
                else DoStart();
            }
            else
            {
                setRemoteEnabled = false;
                SaveSettings();
                StopLanForwarder();
                Log("局域网访问已关闭，DSH 本地运行不受影响");
            }
            RefreshRemoteUi();
        }

        // 查正在运行的 DSH 进程命令行是否已含当前远程参数
        // （--trusted-host 含 IP 与域名、--public-url 一致）。查不到返回 false。
        private bool RunningDshHasRemoteArgs()
        {
            string expected = RemoteArgs();
            if (string.IsNullOrEmpty(expected)) return false;
            string[] parts = expected.Split(new[] { " --" }, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT CommandLine FROM Win32_Process WHERE CommandLine LIKE '%--trusted-host%'"))
                {
                    foreach (ManagementObject mo in searcher.Get())
                    {
                        string cmd = mo["CommandLine"] as string;
                        if (string.IsNullOrEmpty(cmd)) continue;
                        cmd = cmd.Replace("\"", "");
                        bool all = true;
                        foreach (string part in parts)
                        {
                            string token = "--" + part.Trim();
                            if (cmd.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) { all = false; break; }
                        }
                        if (all) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private void RestartForRemote()
        {
            if (busy) return;
            if (IsListening()) DoStop();
            DoStart();
        }

        private string RemoteArgs()
        {
            if (!setRemoteEnabled || string.IsNullOrEmpty(lanIp) || remoteArgsBroken) return "";
            if (IsTailscaleIp(lanIp) && string.IsNullOrEmpty(tailscaleDnsName))
            {
                // 启动 DSH 前同步补取域名，避免后台获取未完成时 trusted-host 缺域名
                tailscaleDnsName = QueryTailscaleDnsName();
                if (!string.IsNullOrEmpty(tailscaleDnsName))
                    foreach (LanAddr a in lanAddrs) if (a.IsTailscale) a.DnsName = tailscaleDnsName;
            }
            string args = " --trusted-host " + lanIp + ":" + port;
            string host = lanIp;
            if (IsTailscaleIp(lanIp) && !string.IsNullOrEmpty(tailscaleDnsName))
            {
                args += " --trusted-host " + tailscaleDnsName + ":" + port;
                host = tailscaleDnsName;
            }
            return args + " --public-url http://" + host + ":" + port + "/";
        }

        private void StartLanForwarder()
        {
            StopLanForwarder();
            lanForwardError = null;
            if (!setRemoteEnabled || string.IsNullOrEmpty(lanIp) || remoteArgsBroken) return;
            if (!IsListening()) return;
            try
            {
                TcpListener listener = new TcpListener(IPAddress.Parse(lanIp), port);
                listener.Start();
                lanListener = listener;
                lanForwarding = true;
                Thread t = new Thread(delegate() { LanAcceptLoop(listener); });
                t.IsBackground = true;
                t.Start();
                Log("局域网访问已监听：\n" + LanUrlsText());
            }
            catch (Exception ex)
            {
                lanForwarding = false;
                lanListener = null;
                lanForwardError = ex.Message;
                Log("局域网监听启动失败：" + ex.Message + "（端口可能被占用）");
            }
            RefreshRemoteUi();
        }

        private void StopLanForwarder()
        {
            lanForwarding = false;
            try { if (lanListener != null) lanListener.Stop(); } catch { }
            lanListener = null;
            if (lblRemoteStatus != null) RefreshRemoteUi();
        }

        private void LanAcceptLoop(TcpListener listener)
        {
            while (lanForwarding)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch { break; }
                ThreadPool.QueueUserWorkItem(delegate(object state) { HandleLanClient((TcpClient)state); }, client);
            }
        }

        private void HandleLanClient(TcpClient client)
        {
            using (client)
            {
                TcpClient upstream = null;
                try
                {
                    upstream = new TcpClient();
                    upstream.Connect(IPAddress.Loopback, port);
                    NetworkStream cs = client.GetStream();
                    NetworkStream us = upstream.GetStream();
                    Thread back = new Thread(delegate()
                    {
                        CopyStream(us, cs);
                        try { client.Client.Shutdown(SocketShutdown.Send); } catch { }
                    });
                    back.IsBackground = true;
                    back.Start();
                    CopyStream(cs, us);
                    try { upstream.Client.Shutdown(SocketShutdown.Send); } catch { }
                    back.Join(3000);
                }
                catch { }
                finally
                {
                    try { if (upstream != null) upstream.Close(); } catch { }
                }
            }
        }

        private static void CopyStream(Stream from, Stream to)
        {
            try
            {
                byte[] buf = new byte[8192];
                int n;
                while ((n = from.Read(buf, 0, buf.Length)) > 0) to.Write(buf, 0, n);
            }
            catch { }
            try { to.Flush(); } catch { }
        }

        private string PluginPackageJson()
        {
            string p = Path.Combine(DshHomeDir(), "profiles", "web", "node_modules", "@xgone", "dsh-remote", "package.json");
            return File.Exists(p) ? p : null;
        }

        private bool PluginInstalled()
        {
            if (PluginPackageJson() != null) return true;
            try
            {
                string patch = ProfilePatchPath();
                if (File.Exists(patch) && File.ReadAllText(patch, Encoding.UTF8).IndexOf("dsh-remote", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                string pkg = Path.Combine(DshHomeDir(), "profiles", "web", "package.json");
                if (File.Exists(pkg) && File.ReadAllText(pkg, Encoding.UTF8).IndexOf("dsh-remote") >= 0) return true;
            }
            catch { }
            return false;
        }

        private string PluginVersion()
        {
            string p = PluginPackageJson();
            if (p == null) return PluginInstalled() ? "" : null;
            try
            {
                Match m = Regex.Match(File.ReadAllText(p, Encoding.UTF8), "\"version\"\\s*:\\s*\"([^\"]+)\"");
                return m.Success ? m.Groups[1].Value : "";
            }
            catch { return ""; }
        }

        private void BackupPatch()
        {
            try
            {
                string patch = ProfilePatchPath();
                if (File.Exists(patch))
                    File.Copy(patch, patch + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
            }
            catch { }
        }

        private string EnsurePnpmDir(string nodeExe)
        {
            string toolDir = Path.Combine(LauncherDataDir(), "pnpm-tool");
            string pnpmCmd = Path.Combine(toolDir, "node_modules", ".bin", "pnpm.cmd");
            if (File.Exists(pnpmCmd)) return Path.GetDirectoryName(pnpmCmd);
            if (FindInPath("pnpm.cmd") != null) return null;
            string nodeDir = Path.GetDirectoryName(nodeExe);
            if (File.Exists(Path.Combine(nodeDir, "pnpm.cmd"))) return nodeDir;
            Log("本机没有 pnpm，先装一份到启动器数据目录…");
            string npmCli = Path.Combine(nodeDir, "node_modules", "npm", "bin", "npm-cli.js");
            if (!File.Exists(npmCli)) return null;
            try
            {
                Directory.CreateDirectory(toolDir);
                ProcessStartInfo psi = new ProcessStartInfo(nodeExe,
                    "\"" + npmCli + "\" install --prefix \"" + toolDir + "\" pnpm@10 --registry=https://registry.npmmirror.com --no-fund --no-audit --loglevel=warn");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process proc = Process.Start(psi))
                {
                    proc.OutputDataReceived += delegate(object snd, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) Log(e.Data);
                    };
                    proc.ErrorDataReceived += delegate(object snd, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) Log(e.Data);
                    };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    Stopwatch sw = Stopwatch.StartNew();
                    while (!proc.HasExited)
                    {
                        Application.DoEvents();
                        if (sw.Elapsed.TotalSeconds > 300) { RunTaskkill(proc.Id, false); break; }
                        Thread.Sleep(200);
                    }
                    proc.WaitForExit();
                }
            }
            catch (Exception ex) { Log("pnpm 安装出错：" + ex.Message); }
            return File.Exists(pnpmCmd) ? Path.GetDirectoryName(pnpmCmd) : null;
        }

        private int RunDshPluginCommand(string args)
        {
            string nodeExe = ResolveNodeExeForLaunch();
            string binJs = FindBinJs();
            if (string.IsNullOrEmpty(nodeExe) || string.IsNullOrEmpty(binJs))
            {
                Log("未找到 DSH，先点「启动」完成 DSH 安装再装插件");
                return -1;
            }
            ProcessStartInfo psi = new ProcessStartInfo(nodeExe, "\"" + binJs + "\" plugin --profile web " + args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.WorkingDirectory = WorkspaceDir();
            string pnpmDir = EnsurePnpmDir(nodeExe);
            if (pnpmDir != null)
                psi.EnvironmentVariables["PATH"] = pnpmDir + ";" + (Environment.GetEnvironmentVariable("PATH") ?? "");
            try
            {
                using (Process p = Process.Start(psi))
                {
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) Log(e.Data);
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) Log(e.Data);
                    };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    Stopwatch sw = Stopwatch.StartNew();
                    while (!p.HasExited)
                    {
                        Application.DoEvents();
                        if (sw.Elapsed.TotalSeconds > 300)
                        {
                            Log("插件命令超过 5 分钟未完成，终止");
                            RunTaskkill(p.Id, false);
                            return -1;
                        }
                        Thread.Sleep(200);
                    }
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Log("插件命令出错：" + ex.Message);
                return -1;
            }
        }

        private bool InstallPlugin(bool askRestart)
        {
            if (busy) return false;
            if (FindBinJs() == null && !EnsureDsh()) return false;
            BackupPatch();
            SetBusy("状态：正在安装认证插件…");
            Log("安装认证插件 " + RemotePluginSpec + " …");
            int code;
            try { code = RunDshPluginCommand("add " + RemotePluginSpec); }
            finally { busy = false; RefreshStatus(); }
            if (code != 0 || !PluginInstalled())
            {
                Log("认证插件安装失败（退出码 " + code + "），看上面日志");
                RefreshRemoteUi();
                return false;
            }
            EnsurePluginLanConfig();
            Log("认证插件已安装。首次使用请先在本机打开 DSH 页面创建管理员账号");
            RefreshRemoteUi();
            if (askRestart && IsListening() &&
                MessageBox.Show("认证插件已安装，需要重启 DSH 才能生效。\n\n是否现在重启？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                RestartForRemote();
            return true;
        }

        private void RemovePlugin()
        {
            if (busy) return;
            if (MessageBox.Show("卸载认证插件后，远程访问将失去账号密码门禁，局域网访问开关会同时关闭。\n\n确定卸载？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            BackupPatch();
            setRemoteEnabled = false;
            if (tsRemote != null) tsRemote.Checked = false;
            SaveSettings();
            StopLanForwarder();
            SetBusy("状态：正在卸载认证插件…");
            int code;
            try { code = RunDshPluginCommand("remove @xgone/dsh-remote"); }
            finally { busy = false; RefreshStatus(); }
            Log(code == 0 ? "认证插件已卸载，重启 DSH 后门禁消失" : "认证插件卸载失败（退出码 " + code + "）");
            RefreshRemoteUi();
            if (IsListening() &&
                MessageBox.Show("是否现在重启 DSH 使卸载生效？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                DoStop();
                DoStart();
            }
        }

        // 局域网走 HTTP，插件会话 Cookie 不能带 Secure 标记，否则浏览器不会回传。
        // 旧版隧道模式曾强制写 secure: true，这里改回 false。
        private void EnsurePluginLanConfig()
        {
            try
            {
                string patch = ProfilePatchPath();
                if (!File.Exists(patch)) return;
                string text = File.ReadAllText(patch, Encoding.UTF8);
                List<string> entries = SplitPatchEntries(text);
                bool changed = false;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (EntryId(entries[i]) != "remote") continue;
                    string e = entries[i];
                    if (e.IndexOf("secure: true") >= 0)
                    {
                        entries[i] = e.Replace("secure: true", "secure: false");
                        changed = true;
                    }
                    break;
                }
                if (!changed) return;
                BackupPatch();
                string header = "";
                string[] rawLines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split(new char[] { '\n' });
                for (int i = 0; i < rawLines.Length; i++)
                    if (rawLines[i].StartsWith("- ")) { if (i > 0) header = string.Join("\n", rawLines, 0, i).TrimEnd(); break; }
                StringBuilder sb = new StringBuilder();
                if (header.Length > 0) sb.Append(header).Append("\n");
                foreach (string e in entries) sb.Append(e).Append("\n");
                File.WriteAllText(patch, sb.ToString(), new UTF8Encoding(false));
                Log("已将插件会话 Cookie 设为非 Secure（适配局域网 HTTP）");
            }
            catch (Exception ex)
            {
                Log("写插件会话 Cookie 配置失败（不影响启动）：" + ex.Message);
            }
        }

        private string JsonEscape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        private void NotifyLanUrl()
        {
            string url = LanUrl();
            string urlsText = LanUrlsText();
            if (url == null || urlsText == lastNotifiedUrl) return;
            if (string.IsNullOrEmpty(notifyUrl))
            {
                Log("未配置通知地址，局域网地址变化不会推送");
                lastNotifiedUrl = urlsText;
                return;
            }
            lastNotifiedUrl = urlsText;
            Thread t = new Thread(delegate()
            {
                // 等局域网转发就绪再发；超时也照样发。
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < 20)
                {
                    try
                    {
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url + "/");
                        req.Timeout = 5000;
                        req.UserAgent = "DeepSeekLauncher";
                        req.Proxy = null;
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        {
                            if ((int)resp.StatusCode < 500) break;
                        }
                    }
                    catch (WebException wex)
                    {
                        if (wex.Response != null && (int)((HttpWebResponse)wex.Response).StatusCode < 500) break;
                    }
                    catch { }
                    Thread.Sleep(2000);
                }
                SendNotify("DSH 远程访问地址：\n" + urlsText + "\n时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), url);
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SendNotifyAsync(string msg, string url)
        {
            Thread t = new Thread(delegate() { SendNotify(msg, url); });
            t.IsBackground = true;
            t.Start();
        }

        private void SendNotify(string msg, string url)
        {
            if (string.IsNullOrEmpty(notifyUrl))
            {
                Log("未配置通知地址，跳过通知");
                return;
            }
            string finalUrl = notifyUrl;
            string method = "POST";
            string body = null;
            string contentType = "application/json; charset=utf-8";
            string esc = JsonEscape(msg);
            if (notifyPreset == "Bark")
            {
                method = "GET";
                if (finalUrl.IndexOf("{url}") >= 0 || finalUrl.IndexOf("{msg}") >= 0)
                    finalUrl = finalUrl.Replace("{url}", Uri.EscapeDataString(url ?? ""))
                                       .Replace("{msg}", Uri.EscapeDataString(msg));
                else
                    finalUrl = finalUrl.TrimEnd(new char[] { '/' }) + "/" +
                        Uri.EscapeDataString("DSH 远程地址") + "/" + Uri.EscapeDataString(msg);
            }
            else if (notifyPreset == "ntfy")
            {
                body = msg;
                contentType = "text/plain; charset=utf-8";
            }
            else if (notifyPreset == "Telegram" || (notifyPreset == "自定义" && string.IsNullOrEmpty(notifyBody)))
            {
                body = "{\"text\":\"" + esc + "\"}";
            }
            else if (notifyPreset == "Discord")
            {
                body = "{\"content\":\"" + esc + "\"}";
            }
            else if (notifyPreset == "飞书")
            {
                body = "{\"msg_type\":\"text\",\"content\":{\"text\":\"" + esc + "\"}}";
            }
            else if (notifyPreset == "钉钉" || notifyPreset == "企业微信")
            {
                body = "{\"msgtype\":\"text\",\"text\":{\"content\":\"" + esc + "\"}}";
            }
            else if (notifyPreset == "Server酱")
            {
                body = "title=" + Uri.EscapeDataString("DSH 远程地址") + "&desp=" + Uri.EscapeDataString(msg);
                contentType = "application/x-www-form-urlencoded";
            }
            else
            {
                body = notifyBody.Replace("{msg}", esc).Replace("{url}", url ?? "");
            }

            string host = "";
            try { host = new Uri(finalUrl).Host; } catch { }
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(finalUrl);
                    req.Method = method;
                    req.Timeout = 10000;
                    req.UserAgent = "DeepSeekLauncher";
                    if (body != null)
                    {
                        byte[] data = Encoding.UTF8.GetBytes(body);
                        req.ContentType = contentType;
                        req.ContentLength = data.Length;
                        using (Stream st = req.GetRequestStream()) st.Write(data, 0, data.Length);
                    }
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        Log("通知已发送（" + notifyPreset + "，" + host + "，HTTP " + (int)resp.StatusCode + "）");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Log("通知发送失败（第 " + attempt + " 次，" + host + "）：" + ex.Message);
                    if (attempt < 3) Thread.Sleep(attempt * 5000);
                }
            }
        }

        private string ProtectText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try
            {
                byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(data);
            }
            catch { return ""; }
        }

        private string UnprotectText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try
            {
                byte[] data = ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch { return ""; }
        }

        private void BuildAboutPage()
        {
            Label title = new Label();
            title.Text = "关于";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(16, 14);
            pageAbout.Controls.Add(title);

            Panel card = new Panel();
            card.Location = new Point(16, 56);
            card.Size = new Size(402, 250);
            card.BackColor = Color.White;
            card.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Pen p = new Pen(Color.FromArgb(225, 226, 230)))
                using (System.Drawing.Drawing2D.GraphicsPath gp = Ui.RoundedRect(new Rectangle(0, 0, card.Width - 1, card.Height - 1), 10))
                    pe.Graphics.DrawPath(p, gp);
            };
            pageAbout.Controls.Add(card);

            Label name = new Label();
            name.Text = "DeepSeek 启动器";
            name.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            name.AutoSize = true;
            name.Location = new Point(18, 18);
            card.Controls.Add(name);

            Label ver = new Label();
            ver.Text = "版本 " + LauncherVersion;
            ver.ForeColor = Color.Gray;
            ver.AutoSize = true;
            ver.Location = new Point(18, 52);
            card.Controls.Add(ver);

            Label desc = new Label();
            desc.Text = "便携版单文件启动工具：一键启动 / 重启 / 关闭 DSH Web，未安装时自动安装 Node.js 与 DSH，支持模型供应商配置导出导入、托盘常驻、开机自启与掉线看护。";
            desc.Size = new Size(366, 60);
            desc.Location = new Point(18, 82);
            card.Controls.Add(desc);

            Label qqTitle = new Label();
            qqTitle.Text = "交流群";
            qqTitle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            qqTitle.AutoSize = true;
            qqTitle.Location = new Point(18, 150);
            card.Controls.Add(qqTitle);

            lblQq = new LinkLabel();
            lblQq.Text = "AI交流QQ群：37010871";
            lblQq.AutoSize = true;
            lblQq.Location = new Point(18, 174);
            lblQq.LinkClicked += delegate
            {
                try { Clipboard.SetText("37010871"); Log("已复制 QQ 群号：37010871"); }
                catch { }
            };
            card.Controls.Add(lblQq);

            Label ghTitle = new Label();
            ghTitle.Text = "GitHub";
            ghTitle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            ghTitle.AutoSize = true;
            ghTitle.Location = new Point(18, 202);
            card.Controls.Add(ghTitle);

            PictureBox ghIcon = new PictureBox();
            ghIcon.Location = new Point(18, 226);
            ghIcon.Size = new Size(18, 18);
            ghIcon.SizeMode = PictureBoxSizeMode.Zoom;
            try
            {
                Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("github.png");
                if (s != null) ghIcon.Image = Image.FromStream(s);
            }
            catch { }
            ghIcon.Cursor = Cursors.Hand;
            ghIcon.Click += delegate { OpenGitHub(); };
            card.Controls.Add(ghIcon);

            LinkLabel gh = new LinkLabel();
            gh.Text = "github.com/mobaiit/deepseek-launcher";
            gh.AutoSize = true;
            gh.Location = new Point(42, 226);
            gh.LinkClicked += delegate { OpenGitHub(); };
            card.Controls.Add(gh);
        }

        private void OpenGitHub()
        {
            try { Process.Start("https://github.com/mobaiit/deepseek-launcher"); } catch { }
        }
        private void AppendLog(string s)
        {
            if (txtLog == null) return;
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + "\r\n");
        }

        private void Log(string s)
        {
            try
            {
                if (txtLog.IsHandleCreated && txtLog.InvokeRequired)
                {
                    txtLog.BeginInvoke(new Action<string>(AppendLog), s);
                    return;
                }
            }
            catch { }
            AppendLog(s);
        }

        private void Dbg(string s)
        {
            if (Environment.GetEnvironmentVariable("DSH_LAUNCHER_DEBUG") != "1") return;
            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dsh-launcher-debug.txt"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n"); } catch { }
        }

        private bool IsListening()
        {
            try
            {
                foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                {
                    // 远程模式会在局域网 IP 上再开一个转发监听；这里只认 DSH 的 loopback 监听。
                    if (ep.Port == port && IPAddress.IsLoopback(ep.Address)) return true;
                }
            }
            catch { }
            return false;
        }

        private string FindInPath(string exeName)
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = path.Split(new char[] { ';' });
            foreach (string d in dirs)
            {
                if (d == null) continue;
                string dir = d.Trim();
                if (dir.Length == 0) continue;
                try
                {
                    string full = Path.Combine(dir, exeName);
                    if (File.Exists(full)) return full;
                }
                catch { }
            }
            return null;
        }

        // DSH 入口候选路径，按优先级排。externalOnly 时只看启动器目录之外的
        // 手动/全局安装（回滚时判断本机原有旧版用）。
        private List<string> BinJsCandidates(bool externalOnly)
        {
            List<string> candidates = new List<string>();
            if (!externalOnly)
            {
                string install = Environment.GetEnvironmentVariable("DSH_INSTALL_DIR");
                if (!string.IsNullOrEmpty(install)) candidates.Add(Path.Combine(install, "lib\\bin.js"));
                candidates.Add(RuntimeBinJs());
            }
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            candidates.Add(Path.Combine(exeDir, "node_modules\\@deepseek-ai\\dsh\\lib\\bin.js"));
            string node = FindInPath("node.exe");
            if (node != null)
            {
                string nd = Path.GetDirectoryName(node);
                candidates.Add(Path.Combine(nd, "node_modules\\@deepseek-ai\\dsh\\lib\\bin.js"));
                candidates.Add(Path.Combine(nd, "..\\node_modules\\@deepseek-ai\\dsh\\lib\\bin.js"));
            }
            string appdata = Environment.GetEnvironmentVariable("APPDATA");
            if (!string.IsNullOrEmpty(appdata)) candidates.Add(Path.Combine(appdata, "npm\\node_modules\\@deepseek-ai\\dsh\\lib\\bin.js"));
            return candidates;
        }

        private string FirstExisting(List<string> candidates)
        {
            foreach (string c in candidates)
            {
                try { if (File.Exists(c)) return Path.GetFullPath(c); }
                catch { }
            }
            return null;
        }

        private string FindBinJs()
        {
            return FirstExisting(BinJsCandidates(false));
        }

        // 启动器目录之外本机已有的 DSH（手动/全局安装），没有则 null。
        private string ExternalBinJs()
        {
            string found = FirstExisting(BinJsCandidates(true));
            if (found != null) return found;
            string cmd = FindInPath("dsh.cmd");
            if (cmd != null && string.Equals(Path.GetDirectoryName(Path.GetFullPath(cmd)), Path.GetFullPath(ShimBinDir()).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return null;
            return cmd;
        }

        private string WorkspaceDir()
        {
            string ws = Environment.GetEnvironmentVariable("DSH_WORKSPACE");
            if (!string.IsNullOrEmpty(ws) && Directory.Exists(ws)) return ws;
            string docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "deepseek-harness\\default-workspace");
            if (Directory.Exists(docs)) return docs;
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        private string DshRuntimeDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher", "dsh-runtime");
        }

        private string RuntimeBinJs()
        {
            return Path.Combine(DshRuntimeDir(), "node_modules\\@deepseek-ai\\dsh\\lib\\bin.js");
        }

        private string ShimBinDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher", "bin");
        }

        // 在 PATH 里放 dsh 转发脚本（和 npm 全局安装生成的同类），指向启动器
        // 管理的运行时。这样终端和 CC GUI 这类按 PATH 检测的工具能识别到
        // 启动器这份 DSH，系统里仍然只有一份。只在托管运行时存在时生成，
        // 避免盖住用户自己全局装的 dsh。
        private void EnsurePathShim()
        {
            try
            {
                if (!File.Exists(RuntimeBinJs())) return;
                string binDir = ShimBinDir();
                Directory.CreateDirectory(binDir);
                string cmd = "@echo off\r\n"
                    + "setlocal\r\n"
                    + "set \"DSH_LAUNCHER_HOME=%LOCALAPPDATA%\\DeepSeekLauncher\"\r\n"
                    + "for /d %%D in (\"%DSH_LAUNCHER_HOME%\\node-v*-win-x64\") do set \"DSH_NODE=%%D\\node.exe\"\r\n"
                    + "if not defined DSH_NODE set \"DSH_NODE=node\"\r\n"
                    + "\"%DSH_NODE%\" \"%DSH_LAUNCHER_HOME%\\dsh-runtime\\node_modules\\@deepseek-ai\\dsh\\lib\\bin.js\" %*\r\n"
                    + "exit /b %ERRORLEVEL%\r\n";
                WriteFileIfChanged(Path.Combine(binDir, "dsh.cmd"), cmd);
                string ps1 = "$launcherHome = Join-Path $env:LOCALAPPDATA 'DeepSeekLauncher'\r\n"
                    + "$node = Get-ChildItem (Join-Path $launcherHome 'node-v*-win-x64\\node.exe') -ErrorAction SilentlyContinue | Select-Object -Last 1\r\n"
                    + "$binJs = Join-Path $launcherHome 'dsh-runtime\\node_modules\\@deepseek-ai\\dsh\\lib\\bin.js'\r\n"
                    + "if ($node) { & $node.FullName $binJs @args } else { & node $binJs @args }\r\n"
                    + "exit $LASTEXITCODE\r\n";
                WriteFileIfChanged(Path.Combine(binDir, "dsh.ps1"), ps1);
                AddToUserPath(binDir);
            }
            catch (Exception ex) { Log("生成 dsh 命令入口失败：" + ex.Message); }
        }

        private void WriteFileIfChanged(string path, string content)
        {
            try
            {
                if (File.Exists(path) && File.ReadAllText(path) == content) return;
            }
            catch { }
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        private void AddToUserPath(string dir)
        {
            string userPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "";
            string[] parts = userPath.Split(new char[] { ';' });
            foreach (string part in parts)
            {
                if (string.Equals(part.Trim().TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
            }
            string newPath = userPath.Length == 0 ? dir : (userPath.EndsWith(";") ? userPath + dir : userPath + ";" + dir);
            Environment.SetEnvironmentVariable("PATH", newPath, EnvironmentVariableTarget.User);
            string procPath = Environment.GetEnvironmentVariable("PATH") ?? "";
            if (procPath.IndexOf(dir, StringComparison.OrdinalIgnoreCase) < 0)
                Environment.SetEnvironmentVariable("PATH", dir + ";" + procPath);
            IntPtr result;
            Native.SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment", 0x0002, 3000, out result);
            Log("已把 dsh 命令入口加入 PATH：" + dir + "（新开的终端和工具即可识别）");
        }

        private bool TryParseVersion(string s, out int major, out int minor, out int patch)
        {
            major = 0; minor = 0; patch = 0;
            if (string.IsNullOrEmpty(s)) return false;
            Match m = Regex.Match(s, @"(\d+)\.(\d+)\.(\d+)");
            if (!m.Success) return false;
            major = int.Parse(m.Groups[1].Value);
            minor = int.Parse(m.Groups[2].Value);
            patch = int.Parse(m.Groups[3].Value);
            return true;
        }

        private int CompareVersion(int major, int minor, int patch, int wantMajor, int wantMinor, int wantPatch)
        {
            if (major != wantMajor) return major.CompareTo(wantMajor);
            if (minor != wantMinor) return minor.CompareTo(wantMinor);
            return patch.CompareTo(wantPatch);
        }

        // DSH 当前版本要求 Node.js ^24.22.3 || >=26.13.1，版本不够装上了也跑不起来。
        private bool IsNodeVersionOk(string ver)
        {
            int major, minor, patch;
            if (!TryParseVersion(ver, out major, out minor, out patch)) return false;
            if (major == 24) return CompareVersion(major, minor, patch, 24, 22, 3) >= 0;
            if (major == 26) return CompareVersion(major, minor, patch, 26, 13, 1) >= 0;
            return major > 26;
        }

        private string GetNodeVersion(string nodeExe)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(nodeExe, "-v");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    return outp.Trim();
                }
            }
            catch { return null; }
        }

        private string FindInstalledNodeExe()
        {
            string best = null;
            int bestMajor = -1, bestMinor = -1, bestPatch = -1;
            try
            {
                string baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher");
                if (!Directory.Exists(baseDir)) return null;
                foreach (string d in Directory.GetDirectories(baseDir, "node-v*"))
                {
                    string exe = Path.Combine(d, "node.exe");
                    if (!File.Exists(exe)) continue;
                    int major, minor, patch;
                    if (!TryParseVersion(Path.GetFileName(d), out major, out minor, out patch))
                    {
                        if (best == null) best = exe;
                        continue;
                    }
                    if (best == null || CompareVersion(major, minor, patch, bestMajor, bestMinor, bestPatch) > 0)
                    {
                        best = exe;
                        bestMajor = major; bestMinor = minor; bestPatch = patch;
                    }
                }
            }
            catch { }
            return best;
        }

        private string resolvedNodeExe;

        // 启动也要查 Node 版本：DSH 的入口用了 import.meta.main，旧版 Node 上
        // 条件为假，进程直接以退出码 0 结束且没有任何输出，看起来像没启动。
        // 版本不够就改用便携版，没有便携版弹窗询问下载。
        private string ResolveNodeExeForLaunch()
        {
            if (resolvedNodeExe != null && File.Exists(resolvedNodeExe)) return resolvedNodeExe;
            List<string> candidates = new List<string>();
            string env = Environment.GetEnvironmentVariable("DSH_NODE_EXECUTABLE");
            if (!string.IsNullOrEmpty(env)) candidates.Add(env);
            string inPath = FindInPath("node.exe");
            if (inPath != null) candidates.Add(inPath);
            string portable = FindInstalledNodeExe();
            if (portable != null) candidates.Add(portable);
            foreach (string exe in candidates)
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;
                string ver = GetNodeVersion(exe);
                if (IsNodeVersionOk(ver))
                {
                    PrependPath(Path.GetDirectoryName(exe));
                    Log("使用 Node.js " + ver + "（" + exe + "）");
                    resolvedNodeExe = exe;
                    return exe;
                }
                Log("本机 Node.js 版本不够（" + (ver ?? "未知") + "，DSH 需要 24.22.3+ 的 24.x 或 26.13.1+），改用便携版");
            }
            if (!EnsureNode()) return null;
            string downloaded = FindInstalledNodeExe();
            if (downloaded != null && File.Exists(downloaded) && IsNodeVersionOk(GetNodeVersion(downloaded)))
            {
                PrependPath(Path.GetDirectoryName(downloaded));
                resolvedNodeExe = downloaded;
                return downloaded;
            }
            return null;
        }

        private string ResolveNodeExeForInstall()
        {
            List<string> candidates = new List<string>();
            string env = Environment.GetEnvironmentVariable("DSH_NODE_EXECUTABLE");
            if (!string.IsNullOrEmpty(env)) candidates.Add(env);
            string inPath = FindInPath("node.exe");
            if (inPath != null) candidates.Add(inPath);
            string portable = FindInstalledNodeExe();
            if (portable != null) candidates.Add(portable);
            foreach (string exe in candidates)
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;
                string ver = GetNodeVersion(exe);
                if (IsNodeVersionOk(ver))
                {
                    PrependPath(Path.GetDirectoryName(exe));
                    Log("使用 Node.js " + ver + "（" + exe + "）");
                    return exe;
                }
                Log("本机 Node.js 版本不够（" + (ver ?? "未知") + "，DSH 需要 24.22.3+ 的 24.x 或 26.13.1+），改用便携版");
            }
            if (!EnsureNode()) return null;
            string downloaded = FindInstalledNodeExe();
            if (downloaded != null && File.Exists(downloaded))
            {
                PrependPath(Path.GetDirectoryName(downloaded));
                return downloaded;
            }
            return null;
        }

        private void PrependPath(string dir)
        {
            string old = Environment.GetEnvironmentVariable("PATH") ?? "";
            if (old.IndexOf(dir, StringComparison.OrdinalIgnoreCase) < 0)
                Environment.SetEnvironmentVariable("PATH", dir + ";" + old);
        }

        private bool EnsureNode()
        {
            string exe = FindInstalledNodeExe();
            if (exe != null && IsNodeVersionOk(GetNodeVersion(exe)))
            {
                PrependPath(Path.GetDirectoryName(exe));
                return true;
            }
            if (MessageBox.Show("未检测到可用的 Node.js（DSH 需要 24.22.3+ 的 24.x，或 26.13.1+）。\n\n是否自动下载安装 Node.js 便携版（约 30 MB，解压到 %LOCALAPPDATA%\\DeepSeekLauncher）？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return false;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
                string json;
                using (WebClient wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    json = wc.DownloadString("https://nodejs.org/dist/index.json");
                }
                Match m = Regex.Match(json, "\"version\"\\s*:\\s*\"(v[0-9.]+)\"[^{}]*?\"lts\"\\s*:\\s*\"");
                if (!m.Success) { Log("无法获取 Node.js 版本列表"); return false; }
                string ver = m.Groups[1].Value;
                string url = "https://nodejs.org/dist/" + ver + "/node-" + ver + "-win-x64.zip";
                string baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher");
                Directory.CreateDirectory(baseDir);
                string zip = Path.Combine(baseDir, "node-" + ver + "-win-x64.zip");
                Log("下载 Node.js " + ver + " …");
                using (WebClient wc = new WebClient())
                {
                    wc.DownloadProgressChanged += delegate(object s, DownloadProgressChangedEventArgs e)
                    {
                        if (e.ProgressPercentage % 10 == 0) Log("下载进度 " + e.ProgressPercentage + "%");
                    };
                    wc.DownloadFile(new Uri(url), zip);
                }
                Log("解压 Node.js …");
                string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
                bool ok = false;
                if (File.Exists(tar))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(tar, "-xf \"" + zip + "\" -C \"" + baseDir + "\"");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi)) { p.WaitForExit(180000); ok = (p.ExitCode == 0); }
                }
                if (!ok)
                {
                    ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Expand-Archive -LiteralPath '" + zip + "' -DestinationPath '" + baseDir + "' -Force\"");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi)) { p.WaitForExit(180000); ok = (p.ExitCode == 0); }
                }
                try { File.Delete(zip); } catch { }
                exe = Path.Combine(baseDir, "node-" + ver + "-win-x64", "node.exe");
                if (!File.Exists(exe)) exe = FindInstalledNodeExe();
                if (exe == null) { Log("Node.js 安装失败"); return false; }
                PrependPath(Path.GetDirectoryName(exe));
                Log("Node.js 已安装：" + Path.GetDirectoryName(exe));
                return true;
            }
            catch (Exception ex)
            {
                Log("安装 Node.js 失败：" + ex.Message);
                return false;
            }
        }

        private void CleanRuntimeInstall()
        {
            CleanInstallDir(DshRuntimeDir());
        }

        private void CleanInstallDir(string runtime)
        {
            if (runtime.IndexOf("DeepSeekLauncher\\dsh-runtime", StringComparison.OrdinalIgnoreCase) < 0) return;
            try
            {
                string nm = Path.Combine(runtime, "node_modules");
                if (Directory.Exists(nm)) Directory.Delete(nm, true);
                string lockFile = Path.Combine(runtime, "package-lock.json");
                if (File.Exists(lockFile)) File.Delete(lockFile);
            }
            catch (Exception ex)
            {
                Log("清理上次安装残留失败：" + ex.Message);
            }
        }

        private bool TryInstallDsh(string nodeExe, string registry)
        {
            return TryInstallDshTo(nodeExe, registry, DshRuntimeDir());
        }

        private bool TryInstallDshTo(string nodeExe, string registry, string runtime, string versionSpec = "latest")
        {
            // 日志里写清装的是哪个版本：latest 先查出具体版本号再装。
            string displayVersion = versionSpec == "latest" ? (FetchLatestDshVersion() ?? "latest") : versionSpec;
            Log("开始安装 DSH " + displayVersion + "（源：" + registry + "）…");
            SetStatus("状态：正在安装 DSH " + displayVersion + "…");
            try { Directory.CreateDirectory(runtime); }
            catch (Exception ex) { Log("创建安装目录失败：" + ex.Message); return false; }
            string pkgJson = Path.Combine(runtime, "package.json");
            try
            {
                if (!File.Exists(pkgJson))
                    File.WriteAllText(pkgJson, "{\"name\":\"dsh-runtime\",\"private\":true,\"version\":\"1.0.0\"}\r\n", new UTF8Encoding(false));
            }
            catch { }

            // 写死 @latest 标签并指定源：裸包名走本机默认源时，镜像元数据缺 latest
            // 标签会退到 @* 范围，而 DSH 全是 rc 预发布版，匹配不上就报 ETARGET。
            string installArgs = "install --prefix \"" + runtime + "\" @deepseek-ai/dsh@" + versionSpec
                + " --registry=" + registry + " --no-fund --no-audit --loglevel=warn";
            string nodeDir = Path.GetDirectoryName(nodeExe);
            string npmCli = Path.Combine(nodeDir, "node_modules\\npm\\bin\\npm-cli.js");
            ProcessStartInfo psi;
            if (File.Exists(npmCli))
            {
                psi = new ProcessStartInfo(nodeExe, "\"" + npmCli + "\" " + installArgs);
            }
            else
            {
                string npmCmd = Path.Combine(nodeDir, "npm.cmd");
                if (!File.Exists(npmCmd)) npmCmd = FindInPath("npm.cmd");
                if (npmCmd == null) { Log("未找到 npm，无法自动安装 DSH"); return false; }
                psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + npmCmd + "\" " + installArgs + "\"");
            }
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.WorkingDirectory = runtime;
            try
            {
                using (Process p = Process.Start(psi))
                {
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) Log(e.Data);
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) Log(e.Data);
                    };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    Stopwatch sw = Stopwatch.StartNew();
                    double lastHeartbeat = 0;
                    bool timedOut = false;
                    while (!p.HasExited)
                    {
                        Application.DoEvents();
                        double elapsed = sw.Elapsed.TotalSeconds;
                        if (elapsed > 600)
                        {
                            timedOut = true;
                            Log("安装超过 10 分钟未完成，终止本次安装");
                            RunTaskkill(p.Id, false);
                            break;
                        }
                        if (elapsed - lastHeartbeat >= 20)
                        {
                            lastHeartbeat = elapsed;
                            Log("正在安装 DSH " + displayVersion + "，已等待 " + (int)elapsed + " 秒，首次安装需要几分钟…");
                            SetStatus("状态：正在安装 DSH " + displayVersion + "（已等待 " + (int)elapsed + " 秒）…");
                        }
                        Thread.Sleep(200);
                    }
                    p.WaitForExit();
                    if (timedOut) return false;
                    if (p.ExitCode != 0)
                    {
                        Log("DSH " + displayVersion + " 安装失败（退出码 " + p.ExitCode + "，源：" + registry + "）");
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("自动安装 DSH 出错：" + ex.Message);
                return false;
            }
            string binJs = Path.Combine(runtime, "node_modules\\@deepseek-ai\\dsh\\lib\\bin.js");
            if (!File.Exists(binJs))
            {
                Log("npm 报告成功，但没找到 " + binJs);
                return false;
            }
            Log("DSH " + (DshVersionAt(binJs) ?? displayVersion) + " 安装完成");
            return true;
        }

        private bool EnsureDsh()
        {
            if (FindBinJs() != null) return true;
            if (FindInPath("dsh.cmd") != null) return true;
            string nodeExe = ResolveNodeExeForInstall();
            if (nodeExe == null)
            {
                Log("没有可用的 Node.js，无法自动安装 DSH");
                return false;
            }
            Log("未检测到 DSH，开始自动安装（首次需要联网，约几分钟）…");
            List<string> registries = NpmRegistries();
            for (int i = 0; i < registries.Count; i++)
            {
                Log("使用 npm 源：" + registries[i]);
                CleanRuntimeInstall();
                if (TryInstallDsh(nodeExe, registries[i]))
                {
                    Log("DSH " + (InstalledDshVersion() ?? "") + " 已自动安装到 " + DshRuntimeDir());
                    EnsurePathShim();
                    return true;
                }
                if (i + 1 < registries.Count) Log("该源安装失败，换下一个源重试…");
            }
            Log("DSH 自动安装失败：所有 npm 源都没装上。请检查网络/代理后重试，或手动执行 npm install -g @deepseek-ai/dsh@latest");
            return false;
        }


        private List<string> NpmRegistries()
        {
            List<string> registries = new List<string>();
            string custom = Environment.GetEnvironmentVariable("DSH_NPM_REGISTRY");
            if (!string.IsNullOrEmpty(custom)) registries.Add(custom.Trim());
            if (!registries.Contains("https://registry.npmmirror.com")) registries.Add("https://registry.npmmirror.com");
            if (!registries.Contains("https://registry.npmjs.org/")) registries.Add("https://registry.npmjs.org/");
            return registries;
        }

        private string InstalledDshVersion()
        {
            return DshVersionAt(RuntimeBinJs());
        }

        // 从某个 bin.js 路径读它所属包的版本号（...\\@deepseek-ai\\dsh\\lib\\bin.js）。
        private string DshVersionAt(string binJs)
        {
            try
            {
                if (string.IsNullOrEmpty(binJs)) return null;
                string pkg = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(binJs)), "package.json");
                if (!File.Exists(pkg)) return null;
                Match m = Regex.Match(File.ReadAllText(pkg), "\"version\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) return m.Groups[1].Value;
            }
            catch { }
            return null;
        }

        // 本机实际会用的那份 DSH 的版本：包括以前手动/全局装的旧版，
        // 不只启动器自己目录里那份。都没有才返回 null。
        private string EffectiveDshVersion()
        {
            string v = DshVersionAt(FindBinJs());
            if (v != null) return v;
            string cmd = FindInPath("dsh.cmd");
            if (cmd != null)
                return DshVersionAt(Path.Combine(Path.GetDirectoryName(cmd), "node_modules\\@deepseek-ai\\dsh\\lib\\bin.js"));
            return null;
        }

        private void UpdateVersionLabel()
        {
            if (lblVersion == null) return;
            string managed = InstalledDshVersion();
            string v = EffectiveDshVersion();
            string txt = "DSH 版本：" + (v ?? "未安装（启动时自动安装）");
            if (v != null && managed == null) txt += "（本机已有）";
            string pending = PendingDshVersion();
            if (pending != null && (v == null || CompareSemver(pending, v) > 0)) txt += "（新版 " + pending + " 已下载，下次启动时应用）";
            else if (availableDshVersion != null) txt += "（有新版 " + availableDshVersion + "）";
            if (availableLauncherVersion != null) txt += "  启动器可更新到 " + availableLauncherVersion;
            if (lblVersion.Text != txt) lblVersion.Text = txt;
        }

        // 返回 >0 表示 a 比 b 新。处理 0.3.0-rc.4 这类预发布号。
        private int CompareSemver(string a, string b)
        {
            if (a == b) return 0;
            if (a == null) return -1;
            if (b == null) return 1;
            string[] pa = a.Split(new char[] { '-' }, 2);
            string[] pb = b.Split(new char[] { '-' }, 2);
            int amaj, amin, apat, bmaj, bmin, bpat;
            if (!TryParseVersion(pa[0], out amaj, out amin, out apat)) return string.Compare(a, b, StringComparison.Ordinal);
            if (!TryParseVersion(pb[0], out bmaj, out bmin, out bpat)) return string.Compare(a, b, StringComparison.Ordinal);
            int c = CompareVersion(amaj, amin, apat, bmaj, bmin, bpat);
            if (c != 0) return c;
            string preA = pa.Length > 1 ? pa[1] : null;
            string preB = pb.Length > 1 ? pb[1] : null;
            if (preA == null && preB == null) return 0;
            if (preA == null) return 1;
            if (preB == null) return -1;
            string[] ia = preA.Split(new char[] { '.' });
            string[] ib = preB.Split(new char[] { '.' });
            for (int i = 0; i < Math.Min(ia.Length, ib.Length); i++)
            {
                int na, nb;
                bool isNumA = int.TryParse(ia[i], out na);
                bool isNumB = int.TryParse(ib[i], out nb);
                if (isNumA && isNumB) { if (na != nb) return na.CompareTo(nb); }
                else if (isNumA) return -1;
                else if (isNumB) return 1;
                else { int sc = string.Compare(ia[i], ib[i], StringComparison.Ordinal); if (sc != 0) return sc; }
            }
            return ia.Length.CompareTo(ib.Length);
        }

        private string HttpGet(string url, string accept, int timeoutMs)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "DeepSeekLauncher";
            if (accept != null) req.Accept = accept;
            using (WebResponse resp = req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        // 依次试各 npm 源拉 DSH 元数据，任一成功就返回。
        private string FetchNpmMetadata(string accept, int timeoutMs)
        {
            foreach (string registry in NpmRegistries())
            {
                try
                {
                    return HttpGet(registry.TrimEnd(new char[] { '/' }) + "/@deepseek-ai%2fdsh", accept, timeoutMs);
                }
                catch { }
            }
            return null;
        }

        private string FetchLatestDshVersion()
        {
            string json = FetchNpmMetadata(null, 8000);
            if (json == null) return null;
            Match m = Regex.Match(json, "\"dist-tags\"\\s*:\\s*\\{[^}]*\"latest\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        private string StagingDir() { return DshRuntimeDir() + "-new"; }

        // 把指定版本重新下载到临时目录，回退时用，不长期存备份。
        private bool DownloadDshVersion(string version)
        {
            string nodeExe = ResolveNodeExeForInstall();
            if (nodeExe == null) { Log("没有可用的 Node.js，无法下载 DSH " + version); return false; }
            string staging = StagingDir();
            foreach (string registry in NpmRegistries())
            {
                Log("使用 npm 源：" + registry);
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                if (TryInstallDshTo(nodeExe, registry, staging, version)) return true;
                Log("该源下载失败，换下一个源重试…");
            }
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            return false;
        }
        private string BackupDir() { return DshRuntimeDir() + "-old"; }

        // 已下载好、等下次启动时应用的新版版本号，没有则 null。
        private string PendingDshVersion()
        {
            return DshVersionAt(Path.Combine(StagingDir(), "node_modules\\@deepseek-ai\\dsh\\lib\\bin.js"));
        }

        // 把临时目录里的新版换到正式目录。旧版先留在备份目录，
        // 新版确认能启动后才删；启动失败直接本地回退，不用下载。
        // 正常启动后旧版已删，之后手动回退才重新下载。
        private bool SwapInStaging()
        {
            string runtime = DshRuntimeDir();
            string backup = BackupDir();
            try
            {
                if (Directory.Exists(backup)) Directory.Delete(backup, true);
                if (Directory.Exists(runtime)) Directory.Move(runtime, backup);
                Directory.Move(StagingDir(), runtime);
                return true;
            }
            catch (Exception ex)
            {
                Log("替换 DSH 目录失败：" + ex.Message + "，尝试恢复旧版");
                try
                {
                    if (!Directory.Exists(runtime) && Directory.Exists(backup)) Directory.Move(backup, runtime);
                }
                catch { }
                return false;
            }
        }

        // 服务没在运行时，把已下载的新版应用上。自动更新关闭时不应用，
        // 等手动点「检查更新」。返回 true 表示已应用。
        private bool ApplyPendingDshUpdate(bool manual)
        {
            if (IsListening()) return false;
            string pending = PendingDshVersion();
            if (pending == null) return false;
            string current = EffectiveDshVersion();
            if (current != null && CompareSemver(pending, current) == 0)
            {
                try { Directory.Delete(StagingDir(), true); } catch { }
                return false;
            }
            // 待应用的是更旧的版本（回退下载的），不自动应用，等手动回退处理。
            if (current != null && CompareSemver(pending, current) < 0) return false;
            if (!setAutoUpdateDsh && !manual) return false;
            Log("应用已下载的 DSH 新版 " + pending + "…");
            if (!SwapInStaging()) return false;
            availableDshVersion = null;
            previousDshVersion = current;
            rolledBackFromVersion = null;
            SaveSettings();
            Log("DSH 已更新到 " + (InstalledDshVersion() ?? pending) + "，旧版保留到新版确认可启动，也可在设置里安装指定版本");
            UpdateVersionLabel();
            RefreshRollbackButton();
            return true;
        }

        // 新版确认能启动后，删掉旧版备份。之后手动回退靠重新下载。
        private void CleanupBackupAfterStart()
        {
            try
            {
                string backup = BackupDir();
                if (!Directory.Exists(backup)) return;
                string binJs = FindBinJs();
                if (binJs != null && string.Equals(binJs, Path.GetFullPath(RuntimeBinJs()), StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(backup, true);
                    Log("新版已确认可启动，已清理旧版");
                    RefreshRollbackButton();
                }
            }
            catch { }
        }

        private string BackupDshVersion()
        {
            return DshVersionAt(Path.Combine(BackupDir(), "node_modules\\@deepseek-ai\\dsh\\lib\\bin.js"));
        }

        // 新版启动失败时回滚：刚更新完旧版还在本地，直接换回来；
        // 本机有手动/全局装的旧版也直接切回去；都没有才重新下载。
        private bool RollbackDsh()
        {
            string runtime = DshRuntimeDir();
            string current = InstalledDshVersion();
            try
            {
                if (Directory.Exists(BackupDir()))
                {
                    if (Directory.Exists(runtime)) Directory.Delete(runtime, true);
                    Directory.Move(BackupDir(), runtime);
                    rolledBackFromVersion = current;
                    previousDshVersion = current;
                    SaveSettings();
                    Log("新版启动失败，已直接回退到本地旧版 " + (InstalledDshVersion() ?? ""));
                    UpdateVersionLabel();
                    RefreshRollbackButton();
                    return true;
                }
                if (Directory.Exists(runtime) && ExternalBinJs() != null)
                {
                    Directory.Delete(runtime, true);
                    rolledBackFromVersion = current;
                    SaveSettings();
                    Log("新版启动失败，已回滚到本机原有旧版 " + (EffectiveDshVersion() ?? ""));
                    UpdateVersionLabel();
                    RefreshRollbackButton();
                    return true;
                }
                if (previousDshVersion != null && previousDshVersion != current)
                {
                    Log("新版启动失败，重新下载旧版 " + previousDshVersion + " 回滚…");
                    if (!DownloadDshVersion(previousDshVersion))
                    {
                        Log("旧版下载失败，保留新版");
                        return false;
                    }
                    if (!SwapInStaging()) return false;
                    rolledBackFromVersion = current;
                    previousDshVersion = current;
                    SaveSettings();
                    Log("已回滚到旧版 " + (InstalledDshVersion() ?? ""));
                    UpdateVersionLabel();
                    RefreshRollbackButton();
                    return true;
                }
            }
            catch (Exception ex) { Log("回滚失败：" + ex.Message); }
            return false;
        }

        // 检查并更新到 latest。先装到临时目录验证成功再替换，
        // 更新失败保留旧版继续用。服务正在运行且是自动检查时，
        // 只下载不应用，等下次启动或停止服务时再换，不打断使用；
        // 手动点「检查更新」则立即应用。返回 true 表示已应用更新。
        private bool TryAutoUpdateDsh(bool manual)
        {
            string installDir = Environment.GetEnvironmentVariable("DSH_INSTALL_DIR");
            if (!string.IsNullOrEmpty(installDir) && File.Exists(Path.Combine(installDir, "lib\\bin.js")))
            {
                if (manual) Log("已设置 DSH_INSTALL_DIR，DSH 由该目录管理，跳过自动更新");
                return false;
            }
            string current = EffectiveDshVersion();
            string latest = FetchLatestDshVersion();
            if (latest == null)
            {
                dshCheckOutcome = "failed";
                if (manual) Log("检查更新失败：连不上 npm 源");
                return false;
            }
            if (current != null && CompareSemver(latest, current) <= 0)
            {
                dshCheckOutcome = "latest";
                availableDshVersion = null;
                Log("DSH 已是最新版（" + current + "）");
                UpdateVersionLabel();
                return false;
            }
            if (current != null && !setAutoUpdateDsh && !manual)
            {
                if (availableDshVersion != latest)
                {
                    availableDshVersion = latest;
                    Log("检测到 DSH 新版 " + latest + "（当前 " + current + "），自动更新已关闭，点「检查更新」可手动更新");
                    UpdateVersionLabel();
                }
                return false;
            }
            if (!manual && rolledBackFromVersion != null && latest == rolledBackFromVersion)
            {
                if (availableDshVersion != latest)
                {
                    availableDshVersion = latest;
                    Log("DSH " + latest + " 是你手动切走的版本，自动更新跳过，点「检查更新」可手动更新");
                    UpdateVersionLabel();
                }
                return false;
            }
            dshCheckOutcome = "newer";
            if (current != null)
            {
                if (!manual && declinedDshVersion == latest) return false;
                bool yes = ConfirmUpdate("DeepSeek Harness 有新版",
                    "检测到 DeepSeek Harness 新版 " + latest + "（当前 " + current + "）。" + (IsListening() ? "立即更新会让服务短暂重启。" : "") + (manual ? "" : "取消后本次运行不再提示这个版本。"));
                if (!yes)
                {
                    if (!manual) declinedDshVersion = latest;
                    availableDshVersion = latest;
                    Log("已取消本次更新 DSH " + latest + "，点「检查更新」可随时手动更新");
                    UpdateVersionLabel();
                    return false;
                }
            }
            string pending = PendingDshVersion();
            if (pending != null && CompareSemver(pending, current) > 0)
            {
                if (IsListening() && !manual)
                {
                    if (availableDshVersion != pending)
                    {
                        availableDshVersion = pending;
                        Log("DSH 新版 " + pending + " 已下载，下次启动时自动应用");
                        UpdateVersionLabel();
                    }
                    return false;
                }
                return ApplyPendingDshUpdate(manual);
            }
            availableDshVersion = null;
            Log(current == null
                ? "检测到 DSH 最新版 " + latest + "，开始自动安装…"
                : "检测到 DSH 新版 " + latest + "（当前 " + current + "），开始更新…");
            string nodeExe = ResolveNodeExeForInstall();
            if (nodeExe == null) { Log("没有可用的 Node.js，跳过更新"); return false; }
            string staging = DshRuntimeDir() + "-new";
            bool installed = false;
            foreach (string registry in NpmRegistries())
            {
                Log("使用 npm 源：" + registry);
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                if (TryInstallDshTo(nodeExe, registry, staging)) { installed = true; break; }
                Log("该源更新失败，换下一个源重试…");
            }
            if (!installed)
            {
                Log("DSH 更新失败，继续使用旧版" + (current != null ? " " + current : ""));
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                return false;
            }
            bool wasRunning = IsListening();
            if (wasRunning)
            {
                Log("更新前先停止正在运行的 DSH…");
                int pid = FindPid();
                if (pid != 0) { RunTaskkill(pid, false); WaitClosed(5); }
                if (IsListening()) { Log("无法停止 DSH，新版已下载，下次启动时自动应用"); UpdateVersionLabel(); return false; }
            }
            if (!SwapInStaging()) return false;
            previousDshVersion = current;
            rolledBackFromVersion = null;
            declinedDshVersion = null;
            SaveSettings();
            Log("DSH 已更新到 " + (InstalledDshVersion() ?? latest) + "，旧版保留到新版确认可启动，也可在设置里安装指定版本");
            UpdateVersionLabel();
            RefreshRollbackButton();
            if (wasRunning) desiredRunning = true;
            return true;
        }


        private string ownSha256;

        // 本机 exe 的 sha256，算一次缓存。同版本号附件被替换时靠它发现更新。
        private string OwnSha256()
        {
            if (ownSha256 != null) return ownSha256;
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = File.OpenRead(Application.ExecutablePath))
                {
                    byte[] h = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder();
                    foreach (byte b in h) sb.Append(b.ToString("x2"));
                    ownSha256 = sb.ToString();
                }
            }
            catch { ownSha256 = ""; }
            return ownSha256;
        }

        private static string FileSha256(string path)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] h = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder();
                    foreach (byte b in h) sb.Append(b.ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return null; }
        }

        // 版本号不同，或同版本号但线上附件 sha 与本机不同，都算有更新。
        private bool LauncherUpdateAvailable(string latest, string remoteSha)
        {
            if (CompareSemver(latest, LauncherVersion) != 0) return true;
            if (string.IsNullOrEmpty(remoteSha)) return false;
            string own = OwnSha256();
            return own.Length > 0 && !string.Equals(own, remoteSha, StringComparison.OrdinalIgnoreCase);
        }

        // 查启动器最新版。返回 false 表示没查到（网络失败等）。
        // 先走 github.com 的 latest 跳转拿版本号，不受 api.github.com
        // 未登录限流（60 次/小时/IP，代理共享出口很容易被打满返回 403）影响；
        // 跳转拿到版本号后仍尽力调 API 补附件 sha（同版本换附件靠它发现）；
        // API 被限流时不影响版本号检查。
        private bool FetchLauncherUpdate(out string latest, out string downloadUrl, out string remoteSha, bool manual)
        {
            latest = null;
            downloadUrl = null;
            remoteSha = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://github.com/mobaiit/deepseek-launcher/releases/latest");
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.UserAgent = "DeepSeekLauncher";
                req.AllowAutoRedirect = false;
                using (WebResponse resp = req.GetResponse())
                {
                    string loc = resp.Headers["Location"] ?? "";
                    Match tm = Regex.Match(loc, @"/releases/tag/v?([^/]+)$");
                    if (tm.Success)
                    {
                        latest = tm.Groups[1].Value;
                        downloadUrl = "https://github.com/mobaiit/deepseek-launcher/releases/download/v" + latest + "/DeepSeekLauncher.exe";
                    }
                }
            }
            catch (Exception ex)
            {
                if (manual) Log("跳转方式检查启动器更新失败，改用 API：" + ex.Message);
            }
            try
            {
                string json = HttpGet("https://api.github.com/repos/mobaiit/deepseek-launcher/releases/latest", "application/vnd.github+json", 8000);
                Match tm = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([^\"]+)\"");
                if (tm.Success) latest = tm.Groups[1].Value;
                Match dm = Regex.Match(json, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"[\\s\\S]{0,600}?\"browser_download_url\"\\s*:\\s*\"([^\"]+/DeepSeekLauncher\\.exe)\"");
                if (dm.Success)
                {
                    remoteSha = dm.Groups[1].Value.ToLowerInvariant();
                    downloadUrl = dm.Groups[2].Value;
                }
                else
                {
                    Match um = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+/DeepSeekLauncher\\.exe)\"");
                    if (um.Success) downloadUrl = um.Groups[1].Value;
                }
            }
            catch (Exception ex)
            {
                // 跳转已拿到版本号时，API 失败（多为限流 403）不算检查失败，
                // 只是这次拿不到附件 sha，同版本附件同步等下次 API 可用时再说。
                if (latest == null)
                {
                    if (manual) Log("检查启动器更新失败：" + ex.Message);
                    return false;
                }
            }
            return latest != null && downloadUrl != null;
        }

        // 下载新版 exe 替换自己并重启。返回 true 表示已开始重启。
        private bool ApplyLauncherUpdate(string latest, string downloadUrl, string remoteSha)
        {
            availableLauncherVersion = null;
            Log("开始更新启动器到 " + latest + "…");
            SetStatus("状态：正在更新启动器到 " + latest + "…");
            string exePath = Application.ExecutablePath;
            string newPath = exePath + ".new";
            string oldPath = exePath + ".old";
            try
            {
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "DeepSeekLauncher");
                    wc.DownloadFile(downloadUrl, newPath);
                }
                FileInfo fi = new FileInfo(newPath);
                if (!fi.Exists || fi.Length < 50000)
                {
                    Log("启动器更新包下载不完整，取消更新");
                    try { File.Delete(newPath); } catch { }
                    return false;
                }
                if (!string.IsNullOrEmpty(remoteSha))
                {
                    string got = FileSha256(newPath);
                    if (!string.Equals(got, remoteSha, StringComparison.OrdinalIgnoreCase))
                    {
                        Log("启动器更新包 sha256 校验不一致，取消更新");
                        try { File.Delete(newPath); } catch { }
                        return false;
                    }
                }
                try { if (File.Exists(oldPath)) File.Delete(oldPath); } catch { }
                File.Move(exePath, oldPath);
                try
                {
                    File.Move(newPath, exePath);
                }
                catch
                {
                    try { File.Move(oldPath, exePath); } catch { }
                    throw;
                }
                try
                {
                    string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher", "DeepSeekLauncher.exe");
                    if (File.Exists(installed) && !string.Equals(installed, exePath, StringComparison.OrdinalIgnoreCase))
                        File.Copy(exePath, installed, true);
                }
                catch { }
                Log("启动器已更新到 " + latest + "，正在重启…");
                ProcessStartInfo psi = new ProcessStartInfo(exePath, startHidden ? "--tray" : "");
                psi.UseShellExecute = true;
                Process.Start(psi);
                exiting = true;
                if (trayIcon != null) trayIcon.Visible = false;
                Close();
                return true;
            }
            catch (Exception ex)
            {
                Log("启动器更新失败：" + ex.Message + "，继续使用当前版本");
                try { if (File.Exists(newPath)) File.Delete(newPath); } catch { }
                return false;
            }
        }

        // 自动检查启动器更新：开关开启静默更新，关闭只提示。
        private bool TrySelfUpdate(bool manual)
        {
            string latest, downloadUrl, remoteSha;
            if (!FetchLauncherUpdate(out latest, out downloadUrl, out remoteSha, manual)) return false;
            if (!LauncherUpdateAvailable(latest, remoteSha))
            {
                if (manual) Log("启动器已是最新版（" + LauncherVersion + "）");
                return false;
            }
            if (!setAutoUpdateLauncher && !manual)
            {
                string availKey = latest + ":" + (remoteSha ?? "");
                if (availableLauncherVersion != availKey)
                {
                    availableLauncherVersion = availKey;
                    Log("检测到启动器版本 " + latest + "（当前 " + LauncherVersion + "），自动更新已关闭，在设置里点「检查更新」可手动更新");
                    UpdateVersionLabel();
                    try { if (trayIcon != null) trayIcon.ShowBalloonTip(3000, "DeepSeek 启动器", "版本 " + latest + " 可用，在设置里点「检查更新」更新", ToolTipIcon.Info); } catch { }
                }
                return false;
            }
            Log("检测到启动器版本 " + latest + "（当前 " + LauncherVersion + "）");
            return ApplyLauncherUpdate(latest, downloadUrl, remoteSha);
        }

        private void ManualUpdateCheck(bool manual)
        {
            if (busy) return;
            bool wasRunning = IsListening();
            SetBusy("状态：检查更新中…");
            bool updated = false;
            try
            {
                if (!manual)
                {
                    if (TrySelfUpdate(false)) return;
                    updated = TryAutoUpdateDsh(false);
                }
                else
                {
                    // 手动检查：启动器和 Harness 分开弹窗确认，互不影响。
                    bool launcherNewer = false;
                    string latest, downloadUrl, remoteSha;
                    if (FetchLauncherUpdate(out latest, out downloadUrl, out remoteSha, true))
                    {
                        if (LauncherUpdateAvailable(latest, remoteSha))
                        {
                            launcherNewer = true;
                            bool sameVer = CompareSemver(latest, LauncherVersion) == 0;
                            bool yes = ConfirmUpdate("启动器更新",
                                (sameVer
                                    ? "启动器 " + latest + " 的附件已更新（同版本号，内容有变化）。"
                                    : "检测到启动器版本 " + latest + "（当前 " + LauncherVersion + "）。")
                                + "立即更新后启动器会重启，DSH 服务不受影响；取消则继续检查 DeepSeek Harness。");
                            if (yes)
                            {
                                if (ApplyLauncherUpdate(latest, downloadUrl, remoteSha)) return;
                            }
                            else Log("已取消本次更新启动器 " + latest);
                        }
                        else Log("启动器已是最新版（" + LauncherVersion + "）");
                    }
                    dshCheckOutcome = null;
                    updated = TryAutoUpdateDsh(true);
                    if (!launcherNewer && dshCheckOutcome == "latest")
                    {
                        MessageBox.Show(this,
                            "启动器（" + LauncherVersion + "）和 DeepSeek Harness（" + (EffectiveDshVersion() ?? "未安装") + "）都是最新版。",
                            "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            finally { busy = false; RefreshStatus(); }
            if (updated && wasRunning && !IsListening()) DoStart();
        }

        private void PeriodicUpdateCheck()
        {
            if (busy) return;
            if (!startupUpdateChecked)
            {
                startupUpdateChecked = true;
                nextUpdateCheck = DateTime.Now.AddHours(6);
                ManualUpdateCheck(false);
                return;
            }
            if (DateTime.Now < nextUpdateCheck) return;
            nextUpdateCheck = DateTime.Now.AddHours(6);
            ManualUpdateCheck(false);
        }

        private LaunchSpec BuildLaunch()
        {
            string nodeExe = ResolveNodeExeForLaunch();
            string binJs = FindBinJs();
            if (!string.IsNullOrEmpty(nodeExe) && File.Exists(nodeExe) && !string.IsNullOrEmpty(binJs))
            {
                LaunchSpec spec = new LaunchSpec();
                spec.FileName = nodeExe;
                spec.Arguments = "\"" + binJs + "\" web --no-open --port " + port + RemoteArgs();
                spec.WorkingDirectory = WorkspaceDir();
                return spec;
            }
            if (string.IsNullOrEmpty(nodeExe)) return null;
            string dshCmd = FindInPath("dsh.cmd");
            if (dshCmd != null)
            {
                LaunchSpec spec = new LaunchSpec();
                spec.FileName = "cmd.exe";
                spec.Arguments = "/c \"\"" + dshCmd + "\" web --no-open --port " + port + RemoteArgs() + "\"";
                spec.WorkingDirectory = WorkspaceDir();
                return spec;
            }
            // 没装 DSH 时返回 null，由 DoStart 走 EnsureDsh 自动安装，不再用 npx 临时拉取。
            return null;
        }

        private int FindPid()
        {
            try
            {
                int ownPid = Process.GetCurrentProcess().Id;
                int fallback = 0;
                ProcessStartInfo psi = new ProcessStartInfo("netstat.exe", "-ano -p tcp");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    string[] lines = outp.Split(new char[] { '\n' });
                    foreach (string raw in lines)
                    {
                        string line = raw.Trim();
                        if (!line.StartsWith("TCP")) continue;
                        if (line.IndexOf("LISTENING") < 0) continue;
                        string[] parts = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 5) continue;
                        string local = parts[1];
                        int idx = local.LastIndexOf(':');
                        if (idx < 0) continue;
                        int pnum;
                        if (!int.TryParse(local.Substring(idx + 1), out pnum)) continue;
                        if (pnum != port) continue;
                        int pid;
                        if (!int.TryParse(parts[parts.Length - 1], out pid)) continue;
                        if (pid == ownPid) continue;
                        // 局域网转发监听也在同一个端口上，优先取 DSH 的 loopback 监听。
                        if (local.StartsWith("127.") || local.StartsWith("[::1]")) return pid;
                        if (fallback == 0) fallback = pid;
                    }
                }
                return fallback;
            }
            catch { }
            return 0;
        }

        private string LauncherDataDir()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        private void PumpLog()
        {
            PumpLog(false);
        }

        // flush=true 时连最后一行没换行结尾的内容也输出，启动失败看报错用。
        private void PumpLog(bool flush)
        {
            if (string.IsNullOrEmpty(dshLogPath)) return;
            try
            {
                if (!File.Exists(dshLogPath)) return;
                using (FileStream fs = new FileStream(dshLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length <= logOffset) return;
                    long len = fs.Length - logOffset;
                    if (len > 65536) { logOffset = fs.Length - 65536; len = 65536; }
                    fs.Seek(logOffset, SeekOrigin.Begin);
                    byte[] buf = new byte[(int)len];
                    int read = fs.Read(buf, 0, (int)len);
                    int lastNl = Array.LastIndexOf(buf, (byte)10, read - 1);
                    if (lastNl < 0 && !flush) return;
                    int take = flush ? read : lastNl + 1;
                    string chunk = Encoding.UTF8.GetString(buf, 0, take);
                    logOffset += take;
                    string[] lines = chunk.Split(new char[] { '\n' });
                    foreach (string raw in lines)
                    {
                        string line = raw.TrimEnd(new char[] { '\r' });
                        if (line.Length == 0) continue;
                        if (capturedUrl == null && line.StartsWith("dsh web: http"))
                            capturedUrl = line.Substring("dsh web: ".Length).Trim();
                        Log(Regex.Replace(line, @"([?&]token=)[^&\s]+", "$1***"));
                    }
                }
            }
            catch { }
        }

        // 杀掉启动器拉起的整棵进程树（cmd 外壳 + 里面的 node），不留残留。
        private void KillServerTree()
        {
            try
            {
                if (serverProc != null && !serverProc.HasExited)
                    RunTaskkill(serverProc.Id, false);
            }
            catch { }
        }

        private void DoStart()
        {
            if (busy) return;
            if (IsListening()) { desiredRunning = true; Log("已在运行"); RefreshStatus(); return; }
            StopLanForwarder();
            remoteArgsApplied = false;
            SetBusy("状态：启动中…");
            try
            {
                ApplyPendingDshUpdate(false);
                TryAutoUpdateDsh(false);
                LaunchSpec spec = BuildLaunch();
                if (spec == null && FindBinJs() == null && EnsureDsh()) spec = BuildLaunch();
                if (spec == null)
                {
                    Log("DSH 未就绪，启动取消");
                    return;
                }
                Log("启动中…");
                bool ok = false;
                bool usedRemoteArgs = RemoteArgs().Length > 0;
                bool rolledBack = false;
                for (int round = 0; round < 3 && !ok; round++)
                {
                    if (round > 0)
                    {
                        spec = BuildLaunch();
                        if (spec == null) break;
                    }
                    for (int attempt = 1; attempt <= 3 && !ok; attempt++)
                    {
                        if (attempt > 1)
                        {
                            Log("启动失败，2 秒后重试（第 " + attempt + " 次）…");
                            KillServerTree();
                            Thread.Sleep(2000);
                        }
                        ok = TryStartOnce(spec);
                    }
                    if (ok) break;
                    if (usedRemoteArgs && !remoteArgsBroken)
                    {
                        // 旧版 DSH 可能不认远程参数：去掉远程参数重试，不触发版本回滚。
                        remoteArgsBroken = true;
                        Log("带远程参数启动失败，改用本地参数重试（远程暂不可用，升级 DSH 后重开远程开关）");
                        continue;
                    }
                    if (!rolledBack)
                    {
                        rolledBack = true;
                        if (!RollbackDsh()) break;
                        Log("回滚后重新启动…");
                        continue;
                    }
                    break;
                }
                if (ok)
                {
                    CleanupBackupAfterStart();
                    desiredRunning = true;
                    watchdogFails = 0;
                    watchdogNext = DateTime.MinValue;
                    Log("已启动（PID " + cachedPid + "）");
                    Log("本地地址：http://127.0.0.1:" + port);
                    remoteArgsApplied = usedRemoteArgs && !remoteArgsBroken;
                    if (remoteArgsApplied)
                    {
                        StartLanForwarder();
                        if (lanForwarding)
                        {
                            Log("局域网地址：\n" + LanUrlsText());
                            NotifyLanUrl();
                        }
                    }
                    RefreshRemoteUi();
                }
                else
                {
                    PumpLog(true);
                    KillServerTree();
                    Log("启动失败（端口未监听），DSH 日志文件：" + dshLogPath);
                    ShowError("启动失败：端口未监听，原因看日志最后几行。");
                }
            }
            finally
            {
                busy = false;
                RefreshStatus();
            }
        }

        private bool TryStartOnce(LaunchSpec spec)
        {
            capturedUrl = null;
            Dbg("TryStart port=" + port + " file=" + spec.FileName + " args=" + spec.Arguments);
            string dataDir = LauncherDataDir();
            dshLogPath = Path.Combine(dataDir, "dsh-web-" + port + ".log");
            logOffset = 0;
            try { if (File.Exists(dshLogPath)) File.Delete(dshLogPath); } catch { }

            // 用批处理把 DSH 的输出重定向到日志文件，而不是管道回启动器：
            // 即使启动器退出、管道关闭，DSH 也不会因写 stdout/stderr 触发 EPIPE 崩溃。
            string bat = Path.Combine(dataDir, "run-dsh-" + port + ".cmd");
            StringBuilder sb = new StringBuilder();
            sb.Append("@echo off\r\n");
            sb.Append("cd /d \"" + spec.WorkingDirectory + "\"\r\n");
            sb.Append("\"" + spec.FileName + "\" " + spec.Arguments + " >> \"" + dshLogPath + "\" 2>&1\r\n");
            try { File.WriteAllText(bat, sb.ToString(), new ASCIIEncoding()); }
            catch (Exception ex) { Log("写入启动脚本失败：" + ex.Message); return false; }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "cmd.exe";
            psi.Arguments = "/c \"\"" + bat + "\"\"";
            psi.WorkingDirectory = spec.WorkingDirectory;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            try
            {
                serverProc = Process.Start(psi);
                Dbg("started pid=" + serverProc.Id);
            }
            catch (Exception ex)
            {
                Log("启动失败：" + ex.Message);
                return false;
            }
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 240)
            {
                Application.DoEvents();
                PumpLog();
                if (IsListening()) break;
                try { if (serverProc.HasExited) break; } catch { }
                Thread.Sleep(200);
            }
            bool exitedNow = false;
            try { exitedNow = serverProc.HasExited; } catch { }
            Dbg("wait done listening=" + IsListening() + " exited=" + exitedNow + " url=" + capturedUrl);
            if (!IsListening())
            {
                Thread.Sleep(500);
                PumpLog(true);
                if (exitedNow)
                {
                    int code = -1;
                    try { code = serverProc.ExitCode; } catch { }
                    Log("DSH 进程已退出（退出码 " + code + "），上面是它的输出");
                }
                else
                {
                    Log("DSH 进程还在但端口未监听，清理后重试");
                    KillServerTree();
                }
                return false;
            }
            sw.Restart();
            while (sw.Elapsed.TotalSeconds < 10 && capturedUrl == null)
            {
                Application.DoEvents();
                PumpLog();
                Thread.Sleep(100);
            }
            PumpLog();
            currentUrl = capturedUrl != null ? capturedUrl : "http://127.0.0.1:" + port;
            cachedPid = FindPid();
            Dbg("pid=" + cachedPid + " url=" + currentUrl);
            return true;
        }
        private string DshHomeDir()
        {
            string h = Environment.GetEnvironmentVariable("DSH_HOME");
            if (!string.IsNullOrEmpty(h)) return h;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
        }

        private string ProfilePatchPath()
        {
            return Path.Combine(DshHomeDir(), "profiles", "web", "cordis.patch.yml");
        }

        private string CredentialsPath()
        {
            return Path.Combine(DshHomeDir(), ".credentials.yaml");
        }

        private List<string> SplitPatchEntries(string text)
        {
            List<string> entries = new List<string>();
            string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split(new char[] { '\n' });
            StringBuilder cur = null;
            foreach (string line in lines)
            {
                if (line.StartsWith("- "))
                {
                    if (cur != null) entries.Add(cur.ToString().TrimEnd(new char[] { '\n' }));
                    cur = new StringBuilder();
                }
                if (cur != null) { cur.Append(line); cur.Append('\n'); }
            }
            if (cur != null) entries.Add(cur.ToString().TrimEnd(new char[] { '\n' }));
            return entries;
        }

        private string EntryId(string entry)
        {
            string[] lines = entry.Split(new char[] { '\n' });
            foreach (string l in lines)
            {
                if (l.StartsWith("- id:")) return l.Substring(5).Trim();
            }
            return "";
        }

        private bool IsProviderEntry(string entry)
        {
            return EntryId(entry).StartsWith("llm");
        }

        private List<string> FindApiKeyEnvs(List<string> entries)
        {
            List<string> keys = new List<string>();
            foreach (string e in entries)
            {
                foreach (Match m in Regex.Matches(e, @"apiKeyEnv\s*:\s*([A-Za-z0-9_\-\.]+)"))
                {
                    string k = m.Groups[1].Value;
                    if (!keys.Contains(k)) keys.Add(k);
                }
            }
            return keys;
        }

        private Dictionary<string, string> ReadCredentialRefs()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            string path = CredentialsPath();
            if (!File.Exists(path)) return d;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            bool inRefs = false;
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                if (line == "refs:") { inRefs = true; continue; }
                if (inRefs)
                {
                    if (line.Length > 0 && !char.IsWhiteSpace(line[0])) { inRefs = false; continue; }
                    int i = line.IndexOf(':');
                    if (i > 0)
                    {
                        string k = line.Substring(0, i).Trim();
                        string v = line.Substring(i + 1).Trim();
                        if (v.Length >= 2 && ((v.StartsWith("\"") && v.EndsWith("\"")) || (v.StartsWith("'") && v.EndsWith("'"))))
                            v = v.Substring(1, v.Length - 2);
                        if (k.Length > 0 && v.Length > 0) d[k] = v;
                    }
                }
            }
            return d;
        }

        private void MergeCredentialRefs(Dictionary<string, string> refs)
        {
            string path = CredentialsPath();
            List<string> lines = new List<string>();
            if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path, Encoding.UTF8));
            int refsIdx = -1;
            for (int i = 0; i < lines.Count; i++) { if (lines[i].TrimEnd() == "refs:") { refsIdx = i; break; } }
            if (refsIdx < 0) { lines.Add("refs:"); refsIdx = lines.Count - 1; }
            int end = refsIdx + 1;
            while (end < lines.Count && (lines[end].Length == 0 || char.IsWhiteSpace(lines[end][0]))) end++;
            foreach (KeyValuePair<string, string> kv in refs)
            {
                int idx = -1;
                for (int i = refsIdx + 1; i < end; i++)
                {
                    string s = lines[i].TrimStart();
                    if (s.StartsWith(kv.Key + ":")) { idx = i; break; }
                }
                string newLine = "  " + kv.Key + ": " + kv.Value;
                if (idx >= 0) lines[idx] = newLine;
                else { lines.Insert(end, newLine); end++; }
            }
            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
        }

        public string ExportProvidersTo(string path, bool includeCreds)
        {
            string patchPath = ProfilePatchPath();
            if (!File.Exists(patchPath)) throw new Exception("未找到 DSH 配置文件：" + patchPath);
            string text = File.ReadAllText(patchPath, Encoding.UTF8);
            List<string> all = SplitPatchEntries(text);
            List<string> providers = new List<string>();
            foreach (string e in all) if (IsProviderEntry(e)) providers.Add(e);
            if (providers.Count == 0) throw new Exception("当前配置里没有模型供应商（llm-*）条目。");
            List<string> keyNames = FindApiKeyEnvs(providers);
            Dictionary<string, string> refs = ReadCredentialRefs();
            Dictionary<string, string> exportCreds = new Dictionary<string, string>();
            foreach (string k in keyNames) if (refs.ContainsKey(k)) exportCreds[k] = refs[k];

            Dictionary<string, object> obj = new Dictionary<string, object>();
            obj["tool"] = "DeepSeekLauncher";
            obj["type"] = "providers";
            obj["version"] = 1;
            obj["exportedAt"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
            List<Dictionary<string, string>> list = new List<Dictionary<string, string>>();
            foreach (string e in providers)
            {
                Dictionary<string, string> d = new Dictionary<string, string>();
                d["id"] = EntryId(e);
                d["yaml"] = e;
                list.Add(d);
            }
            obj["entries"] = list;
            if (includeCreds && exportCreds.Count > 0) obj["credentials"] = exportCreds;
            JavaScriptSerializer ser = new JavaScriptSerializer();
            File.WriteAllText(path, ser.Serialize(obj), new UTF8Encoding(false));
            return "已导出 " + providers.Count + " 个供应商条目" + (includeCreds && exportCreds.Count > 0 ? "、" + exportCreds.Count + " 个密钥" : "（不含密钥）");
        }

        public string ImportProvidersFrom(string path)
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            object raw = ser.DeserializeObject(json);
            Dictionary<string, object> obj = raw as Dictionary<string, object>;
            if (obj == null || !obj.ContainsKey("type") || (obj["type"] as string) != "providers")
                throw new Exception("不是有效的供应商配置文件。");
            List<string> entries = new List<string>();
            object entriesObj = obj.ContainsKey("entries") ? obj["entries"] : null;
            object[] arr = entriesObj as object[];
            if (arr != null)
            {
                foreach (object item in arr)
                {
                    Dictionary<string, object> e = item as Dictionary<string, object>;
                    if (e != null && e.ContainsKey("yaml")) entries.Add(Convert.ToString(e["yaml"]));
                }
            }
            if (entries.Count == 0) throw new Exception("文件里没有可导入的供应商条目。");
            Dictionary<string, string> creds = new Dictionary<string, string>();
            object credsObj = obj.ContainsKey("credentials") ? obj["credentials"] : null;
            Dictionary<string, object> credsDict = credsObj as Dictionary<string, object>;
            if (credsDict != null)
            {
                foreach (KeyValuePair<string, object> kv in credsDict) creds[kv.Key] = Convert.ToString(kv.Value);
            }

            string patchPath = ProfilePatchPath();
            string patchDir = Path.GetDirectoryName(patchPath);
            if (!Directory.Exists(patchDir)) Directory.CreateDirectory(patchDir);
            string ts = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string patchText = File.Exists(patchPath) ? File.ReadAllText(patchPath, Encoding.UTF8) : "";
            if (File.Exists(patchPath)) File.Copy(patchPath, patchPath + ".bak-" + ts, true);
            if (File.Exists(CredentialsPath())) File.Copy(CredentialsPath(), CredentialsPath() + ".bak-" + ts, true);

            List<string> existing = SplitPatchEntries(patchText);
            foreach (string e in entries)
            {
                string id = EntryId(e);
                bool replaced = false;
                for (int i = 0; i < existing.Count; i++)
                {
                    if (EntryId(existing[i]) == id) { existing[i] = e; replaced = true; break; }
                }
                if (!replaced) existing.Add(e);
            }
            string header = "";
            int firstEntry = -1;
            string[] rawLines = patchText.Replace("\r\n", "\n").Replace("\r", "\n").Split(new char[] { '\n' });
            for (int i = 0; i < rawLines.Length; i++) if (rawLines[i].StartsWith("- ")) { firstEntry = i; break; }
            if (firstEntry > 0) header = string.Join("\n", rawLines, 0, firstEntry).TrimEnd();
            StringBuilder sb = new StringBuilder();
            if (header.Length > 0) sb.Append(header).Append("\n");
            foreach (string e in existing) sb.Append(e).Append("\n");
            File.WriteAllText(patchPath, sb.ToString(), new UTF8Encoding(false));
            if (creds.Count > 0) MergeCredentialRefs(creds);
            return "已导入 " + entries.Count + " 个供应商条目、" + creds.Count + " 个密钥（原配置已备份为 .bak-" + ts + "）";
        }

        private void ExportProviders()
        {
            try
            {
                string patchPath = ProfilePatchPath();
                if (!File.Exists(patchPath)) { Log("未找到配置文件：" + patchPath); ShowError("未找到 DSH 配置文件：\n" + patchPath); return; }
                string text = File.ReadAllText(patchPath, Encoding.UTF8);
                List<string> providers = new List<string>();
                foreach (string e in SplitPatchEntries(text)) if (IsProviderEntry(e)) providers.Add(e);
                if (providers.Count == 0) { Log("没有可导出的模型供应商配置"); ShowError("当前配置里没有模型供应商（llm-*）条目。"); return; }
                List<string> keyNames = FindApiKeyEnvs(providers);
                Dictionary<string, string> refs = ReadCredentialRefs();
                int keyCount = 0;
                foreach (string k in keyNames) if (refs.ContainsKey(k)) keyCount++;

                SaveFileDialog sfd = new SaveFileDialog();
                sfd.Filter = "JSON 文件|*.json";
                sfd.FileName = "deepseek-providers-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".json";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                bool includeCreds = false;
                if (keyCount > 0)
                {
                    DialogResult dr = MessageBox.Show(this,
                        "导出的文件可包含 API 密钥（明文保存）。\n\n是：包含密钥（" + keyCount + " 个）\n否：只导出供应商/模型配置\n取消：中止导出",
                        "DeepSeek 启动器", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (dr == DialogResult.Cancel) return;
                    includeCreds = (dr == DialogResult.Yes);
                }
                string msg = ExportProvidersTo(sfd.FileName, includeCreds);
                Log(msg + "：" + sfd.FileName);
                MessageBox.Show(this, "导出成功：\n" + sfd.FileName + "\n\n" + msg, "DeepSeek 启动器", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log("导出失败：" + ex.Message);
                ShowError("导出失败：" + ex.Message);
            }
        }

        private void ImportProviders()
        {
            try
            {
                OpenFileDialog ofd = new OpenFileDialog();
                ofd.Filter = "JSON 文件|*.json|所有文件|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                string msg = ImportProvidersFrom(ofd.FileName);
                Log(msg);
                MessageBox.Show(this, "导入成功。\n\n" + msg + "\n\n建议点“重启”使配置生效。", "DeepSeek 启动器", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log("导入失败：" + ex.Message);
                ShowError("导入失败：" + ex.Message);
            }
        }
        private const string RunKeyPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        private const string RunValueName = "DeepSeekLauncher";

        private void LoadSettings()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\DeepSeekLauncher"))
                {
                    if (k != null)
                    {
                        setMinimizeToTray = Convert.ToInt32(k.GetValue("MinimizeToTray", 1)) == 1;
                        setAutoStartDsh = Convert.ToInt32(k.GetValue("AutoStartDsh", 1)) == 1;
                        setWatchdog = Convert.ToInt32(k.GetValue("Watchdog", 1)) == 1;
                        setAutoUpdateDsh = Convert.ToInt32(k.GetValue("AutoUpdateDsh4", 0)) == 1;
                        setAutoUpdateLauncher = Convert.ToInt32(k.GetValue("AutoUpdateLauncher2", 1)) == 1;
                        setRemoteEnabled = Convert.ToInt32(k.GetValue("RemoteEnabled", 0)) == 1;
                        lanIp = k.GetValue("RemoteLanIp", null) as string;
                        tailscaleDnsName = k.GetValue("RemoteDnsName", null) as string;
                        if (string.IsNullOrEmpty(tailscaleDnsName)) tailscaleDnsName = null;
                        if (string.IsNullOrEmpty(lanIp)) lanIp = null;
                        notifyPreset = k.GetValue("NotifyPreset", "Bark") as string ?? "Bark";
                        notifyUrl = UnprotectText(k.GetValue("NotifyUrlEnc", "") as string);
                        notifyBody = k.GetValue("NotifyBody", "") as string ?? "";
                        rolledBackFromVersion = k.GetValue("RolledBackFromVersion", null) as string;
                        previousDshVersion = k.GetValue("PreviousDshVersion", null) as string;
                    }
                }
            }
            catch { }
            setAutoStart = IsAutoStartRegistered();
        }

        private void SaveSettings()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\DeepSeekLauncher"))
                {
                    k.SetValue("MinimizeToTray", setMinimizeToTray ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("AutoStartDsh", setAutoStartDsh ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Watchdog", setWatchdog ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("AutoUpdateDsh4", setAutoUpdateDsh ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("AutoUpdateLauncher2", setAutoUpdateLauncher ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("AutoStart", setAutoStart ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("RemoteEnabled", setRemoteEnabled ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("RemoteLanIp", lanIp ?? "", RegistryValueKind.String);
                    k.SetValue("RemoteDnsName", tailscaleDnsName ?? "", RegistryValueKind.String);
                    k.SetValue("NotifyPreset", notifyPreset ?? "Bark", RegistryValueKind.String);
                    k.SetValue("NotifyUrlEnc", ProtectText(notifyUrl), RegistryValueKind.String);
                    k.SetValue("NotifyBody", notifyBody ?? "", RegistryValueKind.String);
                    if (rolledBackFromVersion != null) k.SetValue("RolledBackFromVersion", rolledBackFromVersion, RegistryValueKind.String);
                    else try { k.DeleteValue("RolledBackFromVersion", false); } catch { }
                    if (previousDshVersion != null) k.SetValue("PreviousDshVersion", previousDshVersion, RegistryValueKind.String);
                    else try { k.DeleteValue("PreviousDshVersion", false); } catch { }
                }
            }
            catch { }
        }

        private bool IsAutoStartRegistered()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    if (k == null) return false;
                    return k.GetValue(RunValueName) != null;
                }
            }
            catch { return false; }
        }

        public bool SettingAutoStart
        {
            get { return setAutoStart; }
            set { SetAutoStart(value); }
        }

        public bool SettingMinimizeToTray
        {
            get { return setMinimizeToTray; }
            set { setMinimizeToTray = value; SaveSettings(); }
        }

        public bool SettingAutoStartDsh
        {
            get { return setAutoStartDsh; }
            set { setAutoStartDsh = value; SaveSettings(); }
        }

        public bool SettingWatchdog
        {
            get { return setWatchdog; }
            set { setWatchdog = value; SaveSettings(); }
        }

        public bool SettingAutoUpdateDsh
        {
            get { return setAutoUpdateDsh; }
            set { setAutoUpdateDsh = value; SaveSettings(); }
        }

        public bool SettingAutoUpdateLauncher
        {
            get { return setAutoUpdateLauncher; }
            set { setAutoUpdateLauncher = value; SaveSettings(); }
        }

        private void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (on)
                    {
                        string target = Application.ExecutablePath;
                        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher", "DeepSeekLauncher.exe");
                        if (!string.Equals(target, installed, StringComparison.OrdinalIgnoreCase))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(installed));
                            File.Copy(target, installed, true);
                            target = installed;
                        }
                        k.SetValue(RunValueName, "\"" + target + "\" --tray", RegistryValueKind.String);
                    }
                    else
                    {
                        if (k.GetValue(RunValueName) != null) k.DeleteValue(RunValueName, false);
                    }
                }
                setAutoStart = on;
                SaveSettings();
                Log(on ? "已开启开机自启动" : "已关闭开机自启动");
            }
            catch (Exception ex)
            {
                Log("设置开机自启动失败：" + ex.Message);
                ShowError("设置开机自启动失败：" + ex.Message);
            }
        }

        private void InitTray()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("显示主界面", null, delegate { ShowMainWindow(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("启动 DSH", null, delegate { DoStart(); });
            trayMenu.Items.Add("重启 DSH", null, delegate { DoStop(); DoStart(); });
            trayMenu.Items.Add("关闭 DSH", null, delegate { DoStop(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("退出", null, delegate { ExitApp(); });
            trayIcon = new NotifyIcon();
            trayIcon.Icon = this.Icon != null ? this.Icon : SystemIcons.Application;
            trayIcon.Text = "DeepSeek 启动器";
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { ShowMainWindow(); };
        }

        private void ShowMainWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void ExitApp()
        {
            exiting = true;
            if (trayIcon != null) { trayIcon.Visible = false; }
            Close();
        }

        private void ShowError(string msg)
        {
            try
            {
                if (txtLog != null && txtLog.IsHandleCreated)
                    MessageBox.Show(this, msg, "DeepSeek 启动器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch { }
        }

        private void WaitClosed(int seconds)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds && IsListening())
            {
                Application.DoEvents();
                Thread.Sleep(200);
            }
        }

        private string RunTaskkill(int pid, bool elevate)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("taskkill.exe", "/PID " + pid + " /T /F");
                psi.UseShellExecute = elevate;
                if (elevate)
                {
                    psi.Verb = "runas";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                }
                else
                {
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                }
                using (Process p = Process.Start(psi))
                {
                    string err = "";
                    if (!elevate)
                    {
                        err = p.StandardError.ReadToEnd();
                        p.WaitForExit(5000);
                    }
                    else
                    {
                        p.WaitForExit(30000);
                    }
                    return err;
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private void DoStop()
        {
            StopLanForwarder();
            remoteArgsApplied = false;
            int pid = IsListening() ? FindPid() : 0;
            Dbg("DoStop pid=" + pid);
            if (pid == 0)
            {
                cachedPid = 0;
                desiredRunning = false;
                Log("未在运行");
                RefreshStatus();
                return;
            }
            SetBusy("状态：正在关闭…");
            Log("正在关闭中…");
            string err = RunTaskkill(pid, false);
            WaitClosed(5);
            if (IsListening())
            {
                Log("普通权限无法结束 PID " + pid + "，正在请求管理员权限（UAC）…");
                err = RunTaskkill(pid, true);
                WaitClosed(20);
            }
            if (IsListening())
            {
                string msg = "无法结束 PID " + pid + "。";
                if (!string.IsNullOrEmpty(err) && err.Trim().Length > 0) msg += "\n" + err.Trim();
                msg += "\n\n请右键启动器选择“以管理员身份运行”后再试。";
                Log(msg);
                ShowError(msg);
            }
            else
            {
                cachedPid = 0;
                desiredRunning = false;
                watchdogFails = 0;
                watchdogNext = DateTime.MinValue;
                Log("已关闭");
                ApplyPendingDshUpdate(false);
            }
            busy = false;
            RefreshStatus();
        }

        // 忙碌期间更新状态文字，让状态和实际在做的事一致（检查/安装/更新分开显示）。
        private void SetStatus(string text)
        {
            if (!busy) return;
            lblStatus.Text = text;
            lblStatus.ForeColor = Color.FromArgb(0, 100, 200);
        }

        private void SetBusy(string text)
        {
            busy = true;
            lblStatus.Text = text;
            lblStatus.ForeColor = Color.FromArgb(0, 100, 200);
            btnStart.Enabled = false;
            btnRestart.Enabled = false;
            btnStop.Enabled = false;
            btnOpen.Enabled = false;
            if (btnUpdate != null) btnUpdate.Enabled = false;
        }

        private void RefreshStatus()
        {
            if (busy) return;
            if (btnUpdate != null) btnUpdate.Enabled = true;
            UpdateVersionLabel();
            bool up = IsListening();
            if (up)
            {
                watchdogFails = 0;
                watchdogNext = DateTime.MinValue;
                desiredRunning = true;
                if (cachedPid == 0) cachedPid = FindPid();
                string txt = "状态：运行中" + (cachedPid != 0 ? "   PID " + cachedPid : "");
                if (lblStatus.Text != txt)
                {
                    lblStatus.Text = txt;
                    lblStatus.ForeColor = Color.FromArgb(0, 128, 0);
                    lblUrl.Text = "http://127.0.0.1:" + port + (setRemoteEnabled && lanForwarding && LanUrl() != null ? "   局域网：" + LanUrl() : "");
                    btnStart.Enabled = false;
                    btnRestart.Enabled = true;
                    btnStop.Enabled = true;
                    btnOpen.Enabled = true;
                }
            }
            else
            {
                cachedPid = 0;
                remoteArgsApplied = false;
                if (lanForwarding) StopLanForwarder();
                if (lblStatus.Text != "状态：已停止")
                {
                    lblStatus.Text = "状态：已停止";
                    lblStatus.ForeColor = Color.FromArgb(160, 0, 0);
                    lblUrl.Text = "http://127.0.0.1:" + port;
                    btnStart.Enabled = true;
                    btnRestart.Enabled = false;
                    btnStop.Enabled = false;
                    btnOpen.Enabled = false;
                }
                if (setWatchdog && desiredRunning && !busy && DateTime.Now >= watchdogNext)
                {
                    watchdogFails++;
                    if (watchdogFails <= 5)
                    {
                        Log("检测到 DSH 已停止，自动重启（第 " + watchdogFails + " 次）…");
                        watchdogNext = DateTime.Now.AddSeconds(Math.Min(60, 5 * watchdogFails));
                        DoStart();
                    }
                    else
                    {
                        desiredRunning = false;
                        Log("DSH 自动重启次数过多，已停止看护");
                    }
                }
            }
        }

        public void SelfTest(string outFile)
        {
            if (setRemoteEnabled && PluginInstalled()) EnsurePluginLanConfig();
            DoStart();
            string extra = "";
            if (lanForwarding && LanUrl() != null)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LanUrl() + "/");
                    req.Timeout = 8000;
                    req.UserAgent = "DeepSeekLauncher";
                    req.Proxy = null;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        extra = "lanHttp=" + (int)resp.StatusCode + "\r\n";
                }
                catch (Exception ex) { extra = "lanHttp=ERR " + ex.Message + "\r\n"; }
            }
            extra += "firewall=" + CheckFirewallStatus() + "\r\n";
            File.WriteAllText(outFile, "listening=" + IsListening() + "\r\nurl=" + currentUrl + "\r\nlanUrl=" + (LanUrl() ?? "") + "\r\nforwarding=" + lanForwarding + "\r\n" + extra);
            DoStop();
            File.AppendAllText(outFile, "after=" + IsListening() + "\r\n");
        }
    }

    internal static class Ui
    {
        public static System.Drawing.Drawing2D.GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath p = new System.Drawing.Drawing2D.GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    public class ToggleSwitch : Control
    {
        private bool isOn = false;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(46, 24);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
        }

        public bool Checked
        {
            get { return isOn; }
            set { if (isOn != value) { isOn = value; Invalidate(); } }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            isOn = !isOn;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (System.Drawing.Drawing2D.GraphicsPath path = Ui.RoundedRect(r, Height / 2))
            using (SolidBrush b = new SolidBrush(isOn ? Color.FromArgb(0, 120, 212) : Color.FromArgb(205, 205, 205)))
                g.FillPath(b, path);
            int d = Height - 6;
            int x = isOn ? Width - d - 3 : 3;
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillEllipse(b, x, 3, d, d);
        }
    }

    internal static class Native
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, int Msg, IntPtr wParam, string lParam, int fuFlags, int uTimeout, out IntPtr lpdwResult);
    }
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            int port = 3080;
            bool selftest = false;
            bool tray = false;
            bool openSettings = false;
            int startPage = 0;
            string outFile = null;
            string cliExport = null;
            string cliImport = null;
            foreach (string a in args)
            {
                if (a == "--selftest") selftest = true;
                else if (a == "--tray") tray = true;
                else if (a == "--settings") openSettings = true;
                else if (a.StartsWith("--page=")) { int pg; if (int.TryParse(a.Substring(7), out pg) && pg >= 0 && pg <= 2) startPage = pg; }
                else if (a.StartsWith("--out=")) outFile = a.Substring(6);
                else if (a.StartsWith("--export=")) cliExport = a.Substring(9);
                else if (a.StartsWith("--import=")) cliImport = a.Substring(9);
                else
                {
                    int p;
                    if (int.TryParse(a, out p) && p > 0 && p < 65536) port = p;
                }
            }
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                MainForm form = new MainForm(port, tray);
                form.ShowSettingsOnStart = openSettings;
                form.StartPage = startPage;
                if (selftest)
                {
                    form.SelfTest(outFile != null ? outFile : Path.Combine(Path.GetTempPath(), "dsh-launcher-selftest.txt"));
                    return;
                }
                if (cliExport != null || cliImport != null)
                {
                    string res;
                    try
                    {
                        res = cliExport != null ? form.ExportProvidersTo(cliExport, true) : form.ImportProvidersFrom(cliImport);
                    }
                    catch (Exception ex)
                    {
                        res = "ERROR: " + ex.Message;
                    }
                    File.WriteAllText(outFile != null ? outFile : Path.Combine(Path.GetTempPath(), "dsh-launcher-cli.txt"), res, new UTF8Encoding(false));
                    return;
                }
                bool createdNew;
                using (Mutex mtx = new Mutex(true, "DeepSeekLauncher_SingleInstance", out createdNew))
                {
                    if (!createdNew)
                    {
                        IntPtr hwnd = Native.FindWindow(null, "DeepSeek 启动器");
                        if (hwnd != IntPtr.Zero) { Native.ShowWindow(hwnd, 5); Native.SetForegroundWindow(hwnd); }
                        return;
                    }
                    Application.Run(form);
                }
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dsh-launcher-crash.txt"), ex.ToString()); } catch { }
                throw;
            }
        }
    }
}
