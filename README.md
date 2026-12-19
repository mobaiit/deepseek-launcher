# DeepSeek 启动器

一个约 140 KB 的 Windows 单文件启动器，用来一键 **启动 / 重启 / 关闭** DSH（DeepSeek Harness）Web 服务。

![screenshot](screenshot.png)

## 功能

- 左侧导航：**Harness 状态** / **设置** / **关于**
- 托盘常驻：关闭窗口默认最小化到托盘，托盘菜单可启动/重启/关闭/退出
- 设置页：开机自启动、关闭窗口最小化到托盘、启动时自动启动 DSH、DSH 掉线自动重启、自动更新 DeepSeek Harness（默认关闭）、自动更新启动器（默认开启，开关即时生效并保存到注册表）

- 一键启动 / 重启 / 关闭 DSH Web，实时显示运行状态与 PID
- 未安装 DSH 时自动安装：写死 `@deepseek-ai/dsh@latest`，先试 npmmirror 镜像源、失败自动换 npm 官方源，装到 `%LOCALAPPDATA%\DeepSeekLauncher\dsh-runtime`，之后启动直接用本地这份，不再联网拉包
- 自动更新：启动时和每 6 小时检查 DSH（npm `latest`）与启动器自身（GitHub Release）的新版，两个开关分开设置：启动器自动更新默认开启、静默更新不弹窗；DeepSeek Harness 自动更新默认关闭，只在界面和日志里提示有新版，不自动安装，在设置页点「检查更新」手动检查时，启动器和 DeepSeek Harness 分别弹窗确认是否更新；开启开关后自动检测到新版也弹窗确认立即更新还是稍后更新（选稍后本次运行不再提示该版本）。DSH 先装到临时目录验证成功再替换，失败保留旧版；立即更新时若服务正在运行会短暂重启。刚更新完旧版先留在本地，新版确认能启动后才删除；新版启动失败直接本地回退旧版，不用下载。正常启动后旧版已删，之后在设置页手动回退时联网拉取 npm 全部历史版本列表、自己选择要回退的版本再重新下载（需要联网；回退后自动更新不会把刚回退掉的版本装回来）；启动器下载新版 exe 替换自己并自动重启。主界面显示当前 DSH 版本，「检查更新」和回退按钮在设置页底部。本机以前手动/全局装的旧版 DSH 也会被识别并按同一开关逻辑处理：自动更新关闭时只提示、继续用旧版，手动更新或开启开关后才把新版装到启动器管理的目录（旧版不删除）；完全没装时才自动安装。设置了 `DSH_INSTALL_DIR` 时 DSH 由该目录管理，启动器不自动更新它
- 启动就绪后自动抓取带 token 的登录地址，点击"打开界面"即可进入
- 内嵌 DeepSeek 鲸鱼图标与 logo，无黑框、无外部脚本依赖
- 一键导出 / 导入模型供应商配置（`cordis.patch.yml` 中的 `llm-*` 条目，可选是否包含 API 密钥）
- 仅依赖 Windows 自带的 .NET Framework 4.x（Win10/11 内置）

## 使用

1. 到 [Releases](https://github.com/mobaiit/deepseek-launcher/releases) 下载 `DeepSeekLauncher.exe`，双击运行。仓库里只放源码，exe 只随 Release 发布。
2. 点"启动"：
   - 本机已安装 DSH（`dsh` 在 PATH 中，或设置了 `DSH_INSTALL_DIR`）→ 直接启动；
   - 未检测到 DSH → 自动安装到 `%LOCALAPPDATA%\DeepSeekLauncher\dsh-runtime`（`npm install --prefix … @deepseek-ai/dsh@latest`，先试 npmmirror、失败换 npm 官方源），装好后直接启动。Node.js 版本不够（DSH 需要 24.22.3+ 的 24.x，或 26.13.1+）或没装时，会弹窗询问，确认后自动下载 Node.js 便携版（约 30 MB，解压到 `%LOCALAPPDATA%\DeepSeekLauncher`，免管理员权限）。
3. 首次使用需联网下载 Node / DSH，安装约几分钟，日志里有进度；之后直接用本地安装，无需重复下载。


> 如果 DSH 进程是以管理员权限运行的，点「关闭/重启」时会弹出 UAC 提示请求管理员权限，允许即可。
## 导出 / 导入模型供应商配置

- **导出配置**：把 `%USERPROFILE%\.dsh\profiles\web\cordis.patch.yml` 中的模型供应商条目（`llm-*`，如 `llm-pi-ai` 的 providers/models）导出为 JSON；可勾选是否把对应的 API 密钥（`.credentials.yaml` 的 `refs`）以明文一并写入。
- **导入配置**：选择之前导出的 JSON，按 `id` 合并进 `cordis.patch.yml`（同 id 替换、新 id 追加），并合并密钥；写入前自动备份为 `.bak-时间戳`。导入后点“重启”使其生效。
- 命令行同样可用：`DeepSeekLauncher.exe --export=providers.json`、`DeepSeekLauncher.exe --import=providers.json`。

## 查找顺序

1. 环境变量 `DSH_NODE_EXECUTABLE` / `DSH_INSTALL_DIR`
2. 自动安装目录 `%LOCALAPPDATA%\DeepSeekLauncher\dsh-runtime\node_modules\@deepseek-ai\dsh\lib\bin.js`
3. `node.exe`（PATH、exe 同目录、`%APPDATA%\npm`）旁边的 `node_modules\@deepseek-ai\dsh\lib\bin.js`
4. PATH 中的 `dsh.cmd`
5. 都没有 → 自动安装 DSH（见上），不再用 `npx` 临时拉取

## 可选参数 / 环境变量

| 项目 | 说明 |
| --- | --- |
| `DeepSeekLauncher.exe 3081` | 指定端口（默认 3080） |
| `DSH_WORKSPACE` | 指定工作目录；否则用 `文档\deepseek-harness\default-workspace`，不存在时退回 exe 所在目录 |
| `DSH_LAUNCHER_DEBUG=1` | 在 exe 同目录输出调试日志 `dsh-launcher-debug.txt` |
| `DSH_NPM_REGISTRY` | 自动安装 DSH 时优先使用的 npm 源；不设置则先试 npmmirror、失败换 npm 官方源 |

## 从源码构建

`DeepSeekLauncher.cs` 可用 .NET Framework 自带的 `csc.exe` 编译：

```bat
csc /target:winexe /out:DeepSeekLauncher.exe ^
  /win32icon:deepseek.ico /resource:deepseek-logo.png,deepseek-logo.png ^
  /resource:github.png,github.png ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ^
  /reference:System.Web.Extensions.dll DeepSeekLauncher.cs
```

图标与 logo 分别取自 `https://www.deepseek.com/favicon.ico`，构建时转成多尺寸 ico 与 png 后嵌入。

## 说明

- 非 DeepSeek 官方工具；图标与 logo 版权归深度求索所有。
- 启动器只负责启动 DSH Web，模型与 API key 需在 DSH 页面内配置。

## 常见问题

- **点“关闭”提示“无法结束 PID”**：DSH 进程若以管理员身份运行，普通权限结束不了；新版会自动请求 UAC 提权，允许即可。
- **启动报 `ETARGET ... @deepseek-ai/dsh@*`**：用 `npx -y @deepseek-ai/dsh` 裸包名拉取时，本机 npm 源的元数据缺 `latest` 标签会退到 `@*` 范围，而 DSH 全是 rc 预发布版匹配不上。本启动器改为自动安装并写死 `@latest` 标签、指定 npm 源，不走这条路。
- **启动报 `EPERM ... cordis.yml`**：exe 所在目录若被设置了低完整性级别（Low integrity，常见于某些沙箱工作区），从该目录启动的 exe 也会以低权限运行，写不了 `%USERPROFILE%\.dsh`。解决方法：把 exe 复制到桌面或其他普通目录再运行，或执行 `icacls DeepSeekLauncher.exe /setintegritylevel Medium`。

## 交流

AI交流QQ群：37010871

## 掉线说明

- DSH 以独立日志文件方式启动（`%LOCALAPPDATA%\DeepSeekLauncher\dsh-web-<端口>.log`），不再把 stdout/stderr 接到启动器管道上；启动器退出不会导致 DSH 写日志时 EPIPE 崩溃。
- 若 DSH 掉线且启动器仍在运行（托盘），会按设置自动重启；手动点「关闭」不会触发自动重启。