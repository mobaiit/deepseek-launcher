# DeepSeek 启动器

一个约 145 KB 的 Windows 单文件启动器，用来一键 **启动 / 重启 / 关闭** DSH（DeepSeek Harness）Web 服务。没装 DSH 时会自动装好，之后也能自己更新和切换版本。

![screenshot](screenshot.png)

## 下载

到 [Releases](https://github.com/mobaiit/deepseek-launcher/releases) 下载 `DeepSeekLauncher.exe`，双击运行，点「启动」。仓库里只放源码，exe 只随 Release 发布。

只依赖 Windows 自带的 .NET Framework 4.x（Win10/11 内置），不用另外装运行时。

## 功能

- 左侧导航：**Harness 状态** / **设置** / **远程访问** / **关于**，主界面显示运行状态、PID 和当前 DSH 版本
- 远程访问：支持局域网访问和 Tailscale 远程访问两种入口 + 账号密码登录，手机浏览器打开就能用（见下文）
- 托盘常驻：关闭窗口默认最小化到托盘，托盘菜单可启动 / 重启 / 关闭 / 退出
- 启动就绪后自动抓取带 token 的登录地址，点「打开界面」即可进入
- 一键导出 / 导入模型供应商配置（见下文）
- 内嵌 DeepSeek 鲸鱼图标与 logo，无黑框、无外部脚本依赖

## 自动安装

本机没有 DSH 时，点「启动」会自动安装，不用自己敲命令：

- 写死 `@deepseek-ai/dsh@latest`，先试 npmmirror 镜像源，失败自动换 npm 官方源
- 装到 `%LOCALAPPDATA%\DeepSeekLauncher\dsh-runtime`，之后启动直接用本地这份，不再联网拉包
- Node.js 没装或版本不够（DSH 需要 24.22.3+ 的 24.x，或 26.13.1+）时弹窗询问，确认后自动下载 Node.js 便携版（约 30 MB，解压到 `%LOCALAPPDATA%\DeepSeekLauncher`，免管理员权限）

首次安装需要联网，约几分钟，日志里有进度。本机以前手动或全局装的旧版 DSH 会被识别（界面显示「本机已有」）并继续使用，不会重复安装。

启动器管理的 DSH 会在 `%LOCALAPPDATA%\DeepSeekLauncher\bin` 生成 `dsh.cmd` / `dsh.ps1` 转发脚本并把该目录加入用户 PATH（和 npm 全局安装生成的入口同类），这样终端和 CC GUI 这类按 PATH 检测的工具能识别到启动器这份 DSH，系统里仍然只有一份。

## 更新与切换版本

启动时和每 6 小时检查一次新版，DSH 查 npm 的 `latest`，启动器查 GitHub Release（先走 `releases/latest` 跳转拿版本号，不受 GitHub API 未登录限流影响；再尽力调 API 补附件 sha，同版本号换附件也能发现，API 被限流时只按版本号判断）。两个自动更新开关分开设置，在设置页：

- **自动更新启动器**（默认开启）：和 GitHub 最新版不一致就静默下载替换并自动重启，不弹窗（版本号重置、最新版比当前低时也会切过去）；关掉后只在界面和日志提示
- **自动更新 DeepSeek Harness**（默认关闭）：关闭时只提示有新版，不自动安装；开启后检测到新版会弹窗问立即更新还是取消，取消表示本次检查不更新，本次运行不再提示该版本

设置页底部有两个按钮：

- **检查更新**：手动检查。启动器和 DSH 都有新版时分别弹窗确认，各自可以立即更新或取消，互不影响；都是最新版时会提示已是最新版
- **安装 DSH 指定版本**：联网从 npm 拉取全部历史版本列表，自己选择安装哪个版本，选好后重新下载换上

DSH 更新先装到临时目录验证成功再替换，失败保留旧版；立即更新时若服务正在运行会短暂重启。刚更新完旧版先留在本地，新版确认能启动后才删除；新版启动失败直接本地回退旧版，不用下载。正常启动后旧版已删，之后手动安装指定版本才重新下载。切到旧版后自动更新不会把刚切走的版本装回来。

设置了 `DSH_INSTALL_DIR` 时 DSH 由该目录管理，启动器不自动更新它。

## 设置

设置页的开关即时生效并保存到注册表：

- 开机自启动
- 关闭窗口最小化到托盘
- 启动时自动启动 DSH
- DSH 掉线自动重启
- 自动更新 DeepSeek Harness（默认关闭）
- 自动更新启动器（默认开启）

## 远程访问

「远程访问」页打开开关并选择访问地址后，启动器会在该地址上监听并把请求转发给只监听 `127.0.0.1` 的 DSH，手机/电脑用浏览器打开对应地址、账号密码登录即可使用。支持两种入口，同一时间选一种（单监听限制：切换入口后需重启 DSH，另一个入口不监听）。

### 局域网访问

同一 Wi-Fi 下使用：选择局域网 IP（如 `192.168.x.x`），手机浏览器打开 `http://<局域网IP>:3080/`。不需要域名、Cloudflare 账号或任何外网隧道，也不能从公网访问。

- 启动器会自动列出 WLAN/以太网等物理网卡的 IPv4 地址（过滤 TUN/TAP、VPN、虚拟网卡），多网卡时可手动选择或点「刷新」
- Windows 防火墙默认可能拦截：首次开启时在弹窗里允许访问，或手动放行 TCP 3080 入站（建议只允许本地子网）；手机打不开时还可能是路由器开了 AP 隔离/访客网络隔离
- 安全提示：局域网直连使用明文 HTTP，仅适合可信的家庭/内网；公共 Wi-Fi 不建议开启

### Tailscale 远程访问

异地使用：电脑和手机都安装 Tailscale 并登录同一账号（免费个人版足够；电脑没装时远程页会提示并提供「一键安装 Tailscale」按钮，从官方地址下载安装，装完登录即可；已装未连接时可点按钮打开 Tailscale 登录），在远程页选择带 `(Tailscale)` 标注的地址，手机在外面用移动数据打开 `http://<MagicDNS域名>:3080/`（如 `http://<电脑名>.<tailnet>.ts.net:3080/`）或 `http://<100.x地址>:3080/` 即可登录，域名和 IP 两个入口同时可用，界面和地址通知里都会同时显示。

- 不需要公网 IP、端口映射或域名，服务只对自己 tailnet 内的设备可见，不对公网开放；也不需要开启 Tailscale Serve/Funnel
- 地址走明文 HTTP，但流量全程在 Tailscale 的 WireGuard 加密隧道内传输，不裸奔
- 域名自动从本机 Tailscale 客户端读取（MagicDNS），读不到时回退只显示 IP；手机需保持 Tailscale 开启

### 通用说明

- 登录门禁由认证插件 `@xgone/dsh-remote`（锁定版本 0.4.5）提供，开启时按提示安装；首次使用请先在本机点「打开界面」创建管理员账号（本机走 `127.0.0.1`，插件只允许回环地址创建首个管理员）。插件可在远程页卸载，卸载会同时关闭远程访问
- 地址变化通知（可选）：配置后地址变化且确认可达时会自动推送，支持 Bark、ntfy、Telegram、Discord、飞书、钉钉、企业微信、Server酱 和自定义 Webhook，地址加密保存在本机；选 Tailscale 地址时通知同时带域名和 IP
- 本地使用不受影响：DSH 仍只监听 `127.0.0.1`，启动器在所选地址上做转发；关闭开关立即停止监听
- 「检测访问」按钮会检查 DSH 是否运行、转发是否监听、本机经所选地址能否访问；选局域网地址时还会检查 Windows 防火墙放行状态，选 Tailscale 地址时跳过防火墙检查

## 导出 / 导入模型供应商配置

- **导出配置**：把 `%USERPROFILE%\.dsh\profiles\web\cordis.patch.yml` 中的模型供应商条目（`llm-*`，如 `llm-pi-ai` 的 providers/models）导出为 JSON；可勾选是否把对应的 API 密钥（`.credentials.yaml` 的 `refs`）以明文一并写入
- **导入配置**：选择之前导出的 JSON，按 `id` 合并进 `cordis.patch.yml`（同 id 替换、新 id 追加），并合并密钥；写入前自动备份为 `.bak-时间戳`。导入后点「重启」使其生效
- 命令行同样可用：`DeepSeekLauncher.exe --export=providers.json`、`DeepSeekLauncher.exe --import=providers.json`

## 查找顺序

启动时按这个顺序找 DSH 入口，找到就用，都没有才自动安装：

1. 环境变量 `DSH_INSTALL_DIR` 指向的目录
2. 自动安装目录 `%LOCALAPPDATA%\DeepSeekLauncher\dsh-runtime`
3. exe 同目录的 `node_modules\@deepseek-ai\dsh`
4. `node.exe` 旁边（同目录或上一级）的 `node_modules\@deepseek-ai\dsh`
5. `%APPDATA%\npm` 全局目录
6. PATH 中的 `dsh.cmd`

## 可选参数 / 环境变量

| 项目 | 说明 |
| --- | --- |
| `DeepSeekLauncher.exe 3081` | 指定端口（默认 3080） |
| `DSH_NODE_EXECUTABLE` | 指定 Node.js 可执行文件路径 |
| `DSH_INSTALL_DIR` | 指定 DSH 安装目录；设置后启动器不自动更新这份 DSH |
| `DSH_WORKSPACE` | 指定工作目录；否则用 `文档\deepseek-harness\default-workspace`，不存在时退回 exe 所在目录 |
| `DSH_NPM_REGISTRY` | 安装 / 更新 DSH 时优先使用的 npm 源；不设置则先试 npmmirror、失败换 npm 官方源 |
| `DSH_LAUNCHER_DEBUG=1` | 在 exe 同目录输出调试日志 `dsh-launcher-debug.txt` |

## 掉线说明

- DSH 以独立日志文件方式启动（`%LOCALAPPDATA%\DeepSeekLauncher\dsh-web-<端口>.log`），不把输出接到启动器管道上，启动器退出不会导致 DSH 写日志时 EPIPE 崩溃
- 若 DSH 掉线且启动器仍在运行（托盘），会按设置自动重启；手动点「关闭」不会触发自动重启

## 常见问题

- **点「关闭」提示「无法结束 PID」**：DSH 进程若以管理员身份运行，普通权限结束不了；启动器会自动请求 UAC 提权，允许即可
- **启动报 `ETARGET ... @deepseek-ai/dsh@*`**：用 `npx -y @deepseek-ai/dsh` 裸包名拉取时，本机 npm 源的元数据缺 `latest` 标签会退到 `@*` 范围，而 DSH 全是 rc 预发布版匹配不上。本启动器改为自动安装并写死 `@latest` 标签、指定 npm 源，不走这条路
- **CC GUI 能识别 DSH，但接管启动器启动的宿主报 404**：识别靠 PATH 里的 `dsh.cmd` 转发脚本，这部分正常；接管时 CC GUI 调用的是它预期的接口，与当前 DSH 版本对不上属于插件与 DSH 的协议兼容问题，启动器这边无法处理。等 CC GUI 更新适配后再试，或让 CC GUI 自己启动宿主
- **启动报 `EPERM ... cordis.yml`**：exe 所在目录若被设置了低完整性级别（Low integrity，常见于某些沙箱工作区），从该目录启动的 exe 也会以低权限运行，写不了 `%USERPROFILE%\.dsh`。把 exe 复制到桌面或其他普通目录再运行，或执行 `icacls DeepSeekLauncher.exe /setintegritylevel Medium`

## 从源码构建

`DeepSeekLauncher.cs` 可用 .NET Framework 自带的 `csc.exe` 编译：

```bat
csc /optimize+ /target:winexe /out:DeepSeekLauncher.exe ^
  /win32icon:deepseek.ico /resource:deepseek-logo.png,deepseek-logo.png ^
  /resource:github.png,github.png ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ^
  /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:System.Management.dll DeepSeekLauncher.cs
```

图标与 logo 资源（`deepseek.ico`、`deepseek-logo.png`、`github.png`）已随仓库提供，clone 后在仓库根目录执行上面的命令即可编译，无需另行下载。图标取自 `https://www.deepseek.com/favicon.ico`，为多尺寸 ico（PNG 压缩）。

## 说明

- 非 DeepSeek 官方工具；图标与 logo 版权归深度求索所有
- 启动器只负责启动 DSH Web，模型与 API key 需在 DSH 页面内配置

## 交流

AI交流QQ群：37010871

## 免责声明

- 本项目为个人开源项目，与 DeepSeek（深度求索）官方无关，非官方工具；DeepSeek 名称、图标与 logo 的权利归其权利人所有。
- 本项目仅用于学习研究，请勿用于生产环境或商业用途。
- 本项目按「现状」提供，不作任何明示或默示的担保，包括但不限于可用性、稳定性、安全性及对特定用途的适用性。
- 使用本项目即表示你自行承担全部风险。因使用或无法使用本项目造成的任何损失，包括但不限于数据丢失、配置损坏、账号异常、API 费用支出、服务中断，作者不承担责任。
- 远程访问功能会把 DSH 服务暴露到局域网或 Tailscale 网络，请自行设置强密码、妥善保管账号与 API key，不要在不可信网络开启；因配置不当造成的未授权访问，作者不承担责任。
- 请遵守所在地法律法规及 DeepSeek、所用模型供应商的服务条款，不得将本项目用于违法或侵权用途。

## 许可证

本项目以 [MIT 许可证](LICENSE) 开源。仓库内的 DeepSeek 图标与 logo 版权归深度求索所有，不在 MIT 许可证覆盖范围内。

本项目在 [LINUX DO](https://linux.do) 社区分享，感谢社区佬友的反馈与建议。
