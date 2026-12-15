using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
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
        private int port = 3080;
        private Label lblStatus;
        private Label lblUrl;
        private TextBox txtLog;
        private Button btnStart, btnRestart, btnStop, btnOpen, btnExport, btnImport;
        private PictureBox picLogo;
        private LinkLabel lblQq;
        private System.Windows.Forms.Timer timer;
        private string currentUrl;
        private int cachedPid = 0;
        private Process serverProc;
        private volatile string capturedUrl = null;
        private bool busy = false;

        public MainForm(int p)
        {
            port = p;
            currentUrl = "http://127.0.0.1:" + port;
            BuildUi();
        }

        private void BuildUi()
        {
            Text = "DeepSeek 启动器";
            Size = new Size(520, 500);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 10f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            picLogo = new PictureBox();
            picLogo.Location = new Point(20, 14);
            picLogo.Size = new Size(56, 56);
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            try
            {
                Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("deepseek-logo.png");
                if (s != null) { picLogo.Image = Image.FromStream(s); }
            }
            catch { }
            Controls.Add(picLogo);

            lblStatus = new Label();
            lblStatus.AutoSize = true;
            lblStatus.Location = new Point(88, 18);
            lblStatus.Text = "状态：检测中…";
            Controls.Add(lblStatus);

            lblUrl = new Label();
            lblUrl.AutoSize = true;
            lblUrl.Location = new Point(88, 50);
            lblUrl.ForeColor = Color.DimGray;
            lblUrl.Text = "http://127.0.0.1:" + port;
            Controls.Add(lblUrl);

            btnStart = NewButton("启动", 20);
            btnRestart = NewButton("重启", 138);
            btnStop = NewButton("关闭", 256);
            btnOpen = NewButton("打开界面", 374);
            btnExport = NewButton("导出配置", 20);
            btnExport.Location = new Point(20, 132);
            btnImport = NewButton("导入配置", 138);
            btnImport.Location = new Point(138, 132);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Location = new Point(20, 182);
            txtLog.Size = new Size(462, 210);
            txtLog.Font = new Font("Consolas", 9f);
            Controls.Add(txtLog);

            lblQq = new LinkLabel();
            lblQq.AutoSize = true;
            lblQq.Location = new Point(20, 402);
            lblQq.Text = "AI交流QQ群：37010871";
            lblQq.Font = new Font("Microsoft YaHei UI", 9f);
            lblQq.LinkClicked += delegate
            {
                try { Clipboard.SetText("37010871"); Log("已复制 QQ 群号：37010871"); }
                catch { }
            };
            Controls.Add(lblQq);

            btnStart.Click += delegate { DoStart(); };
            btnExport.Click += delegate { ExportProviders(); };
            btnImport.Click += delegate { ImportProviders(); };
            btnRestart.Click += delegate { DoStop(); DoStart(); };
            btnStop.Click += delegate { DoStop(); };
            btnOpen.Click += delegate
            {
                if (!IsListening()) { Log("未在运行，先点启动"); return; }
                Log("正在打开界面…");
                try { Process.Start(currentUrl); } catch (Exception ex) { Log("打开失败：" + ex.Message); }
            };

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 2000;
            timer.Tick += delegate { RefreshStatus(); };
            Shown += delegate { RefreshStatus(); timer.Start(); };
            FormClosed += delegate { timer.Stop(); };
        }

        private Button NewButton(string text, int x)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(108, 36);
            b.Location = new Point(x, 90);
            Controls.Add(b);
            return b;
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
                    if (ep.Port == port) return true;
                }
            }
            catch { }
            return false;
        }

        private string FindInPath(string exeName)
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = path.Split(';');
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

        private string FindBinJs()
        {
            List<string> candidates = new List<string>();
            string install = Environment.GetEnvironmentVariable("DSH_INSTALL_DIR");
            if (!string.IsNullOrEmpty(install)) candidates.Add(Path.Combine(install, "lib\\bin.js"));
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
            foreach (string c in candidates)
            {
                try { if (File.Exists(c)) return Path.GetFullPath(c); }
                catch { }
            }
            return null;
        }

        private string WorkspaceDir()
        {
            string ws = Environment.GetEnvironmentVariable("DSH_WORKSPACE");
            if (!string.IsNullOrEmpty(ws) && Directory.Exists(ws)) return ws;
            string docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "deepseek-harness\\default-workspace");
            if (Directory.Exists(docs)) return docs;
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        private string FindInstalledNodeExe()
        {
            try
            {
                string baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepSeekLauncher");
                if (!Directory.Exists(baseDir)) return null;
                foreach (string d in Directory.GetDirectories(baseDir, "node-v*"))
                {
                    string exe = Path.Combine(d, "node.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
            catch { }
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
            if (exe != null)
            {
                PrependPath(Path.GetDirectoryName(exe));
                return true;
            }
            if (MessageBox.Show("未检测到 Node.js。\n\n是否自动下载安装 Node.js 便携版（约 30 MB，解压到 %LOCALAPPDATA%\\DeepSeekLauncher）？", "DeepSeek 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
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
                exe = FindInstalledNodeExe();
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

        private LaunchSpec BuildLaunch()
        {
            string nodeExe = Environment.GetEnvironmentVariable("DSH_NODE_EXECUTABLE");
            if (string.IsNullOrEmpty(nodeExe) || !File.Exists(nodeExe)) nodeExe = FindInPath("node.exe");
            string binJs = FindBinJs();
            if (!string.IsNullOrEmpty(nodeExe) && File.Exists(nodeExe) && !string.IsNullOrEmpty(binJs))
            {
                LaunchSpec spec = new LaunchSpec();
                spec.FileName = nodeExe;
                spec.Arguments = "\"" + binJs + "\" web --no-open --port " + port;
                spec.WorkingDirectory = WorkspaceDir();
                return spec;
            }
            string dshCmd = FindInPath("dsh.cmd");
            if (dshCmd != null)
            {
                LaunchSpec spec = new LaunchSpec();
                spec.FileName = "cmd.exe";
                spec.Arguments = "/c \"\"" + dshCmd + "\" web --no-open --port " + port + "\"";
                spec.WorkingDirectory = WorkspaceDir();
                return spec;
            }
            string npx = FindInPath("npx.cmd");
            if (npx != null)
            {
                LaunchSpec spec = new LaunchSpec();
                spec.FileName = "cmd.exe";
                spec.Arguments = "/c \"npx -y @deepseek-ai/dsh web --no-open --port " + port + "\"";
                spec.WorkingDirectory = WorkspaceDir();
                return spec;
            }
            return null;
        }

        private int FindPid()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netstat.exe", "-ano -p tcp");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    string[] lines = outp.Split('\n');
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
                        if (int.TryParse(parts[parts.Length - 1], out pid)) return pid;
                    }
                }
            }
            catch { }
            return 0;
        }

        private void OnOutput(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            string line = e.Data;
            Dbg("OUT: " + line);
            if (line.StartsWith("dsh web: http"))
            {
                capturedUrl = line.Substring("dsh web: ".Length).Trim();
            }
            Log(line);
        }

        private void OnError(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            Dbg("ERR: " + e.Data);
            Log(e.Data);
        }

        private void DoStart()
        {
            if (IsListening()) { Log("已在运行"); RefreshStatus(); return; }
            LaunchSpec spec = BuildLaunch();
            if (spec == null)
            {
                string localNode = FindInstalledNodeExe();
                if (localNode != null)
                {
                    PrependPath(Path.GetDirectoryName(localNode));
                    spec = BuildLaunch();
                }
                if (spec == null && EnsureNode()) spec = BuildLaunch();
                if (spec == null)
                {
                    Log("未找到 DSH：请安装 Node.js 后执行 npx @deepseek-ai/dsh，或设置 DSH_INSTALL_DIR");
                    return;
                }
            }
            SetBusy("状态：启动中…");
            Log("启动中…");
            bool ok = false;
            for (int attempt = 1; attempt <= 3 && !ok; attempt++)
            {
                if (attempt > 1)
                {
                    Log("启动失败，2 秒后重试（第 " + attempt + " 次）…");
                    try { if (serverProc != null && !serverProc.HasExited) serverProc.Kill(); } catch { }
                    Thread.Sleep(2000);
                }
                ok = TryStartOnce(spec);
            }
            if (ok)
            {
                Log("已启动（PID " + cachedPid + "）");
                Log("地址：" + currentUrl);
            }
            else
            {
                Log("启动失败（端口未监听），请查看上面的日志");
                ShowError("启动失败：端口未监听，请查看日志。");
            }
            busy = false;
            RefreshStatus();
        }

        private bool TryStartOnce(LaunchSpec spec)
        {
            capturedUrl = null;
            Dbg("TryStart port=" + port + " file=" + spec.FileName + " args=" + spec.Arguments);
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = spec.FileName;
            psi.Arguments = spec.Arguments;
            psi.WorkingDirectory = spec.WorkingDirectory;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            try
            {
                serverProc = new Process();
                serverProc.StartInfo = psi;
                serverProc.OutputDataReceived += OnOutput;
                serverProc.ErrorDataReceived += OnError;
                serverProc.Start();
                Dbg("started pid=" + serverProc.Id);
                serverProc.BeginOutputReadLine();
                serverProc.BeginErrorReadLine();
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
                return false;
            }
            sw.Restart();
            while (sw.Elapsed.TotalSeconds < 10 && capturedUrl == null)
            {
                Application.DoEvents();
                Thread.Sleep(100);
            }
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
            string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            StringBuilder cur = null;
            foreach (string line in lines)
            {
                if (line.StartsWith("- "))
                {
                    if (cur != null) entries.Add(cur.ToString().TrimEnd('\n'));
                    cur = new StringBuilder();
                }
                if (cur != null) { cur.Append(line); cur.Append('\n'); }
            }
            if (cur != null) entries.Add(cur.ToString().TrimEnd('\n'));
            return entries;
        }

        private string EntryId(string entry)
        {
            string[] lines = entry.Split('\n');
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
            string[] rawLines = patchText.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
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
            int pid = IsListening() ? FindPid() : 0;
            Dbg("DoStop pid=" + pid);
            if (pid == 0)
            {
                cachedPid = 0;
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
                Log("已关闭");
            }
            busy = false;
            RefreshStatus();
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
        }

        private void RefreshStatus()
        {
            if (busy) return;
            bool up = IsListening();
            if (up)
            {
                if (cachedPid == 0) cachedPid = FindPid();
                string txt = "状态：运行中" + (cachedPid != 0 ? "   PID " + cachedPid : "");
                if (lblStatus.Text != txt)
                {
                    lblStatus.Text = txt;
                    lblStatus.ForeColor = Color.FromArgb(0, 128, 0);
                    lblUrl.Text = currentUrl;
                    btnStart.Enabled = false;
                    btnRestart.Enabled = true;
                    btnStop.Enabled = true;
                    btnOpen.Enabled = true;
                }
            }
            else
            {
                cachedPid = 0;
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
            }
        }

        public void SelfTest(string outFile)
        {
            DoStart();
            File.WriteAllText(outFile, "listening=" + IsListening() + "\r\nurl=" + currentUrl + "\r\n");
            DoStop();
            File.AppendAllText(outFile, "after=" + IsListening() + "\r\n");
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            int port = 3080;
            bool selftest = false;
            string outFile = null;
            string cliExport = null;
            string cliImport = null;
            foreach (string a in args)
            {
                if (a == "--selftest") selftest = true;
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
                MainForm form = new MainForm(port);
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
                Application.Run(form);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dsh-launcher-crash.txt"), ex.ToString()); } catch { }
                throw;
            }
        }
    }
}