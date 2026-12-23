# 提醒助手（RemindAssistant）部署文档

本文档覆盖环境要求、构建、打包分发、安装部署、配置迁移、升级卸载与故障排查。项目功能与配置字段说明见 [README.md](README.md)。

---

## 1. 环境要求

### 1.1 运行环境

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 10（1903 及以上）或 Windows 11，x64/x86 均可 |
| 运行时 | .NET Framework 4.8（Windows 10 1903+ / Windows 11 系统自带，无需额外安装） |
| 权限 | 普通用户权限即可；无需管理员权限 |
| 网络 | 不需要联网 |
| 依赖 | 无第三方库；全部素材已内嵌在 exe 中 |

### 1.2 构建环境

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows（Windows 10/11） |
| 编译器 | .NET Framework 4.x 自带 `csc.exe`：`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（64 位不存在时脚本自动回退到 `Framework` 目录） |
| 脚本环境 | Windows PowerShell 5.1 |
| 额外依赖 | 无（不需要 Visual Studio、.NET SDK 或 NuGet） |
| 参考程序集 | `System.dll`、`System.Drawing.dll`、`System.Windows.Forms.dll`、`System.Web.Extensions.dll`（均为系统自带） |

---

## 2. 构建

在项目根目录 `D:\quest\Remind Assistant` 执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

构建脚本执行内容：

1. 调用系统 `csc.exe`，参数包括 `/target:winexe /optimize+ /codepage:65001`；
2. 通过 `/win32icon:assets\app.ico` 写入 exe 文件图标（角色头像）；
3. 通过 `/resource:...` 将以下 9 张素材内嵌进 exe：

   ```text
   pet_idle.png
   pet_alert.png
   pet_bg.png
   pet_sittype2.png
   pet_sitthink2.png
   pet_drink1.png
   pet_stand1.png
   pet_eye1.png
   pet_eye2.png
   ```

4. 编译 `src\*.cs` 输出到 `dist\RemindAssistant.exe`（约 2.14 MB）。

### 构建注意事项

- **必须先退出正在运行的提醒助手**（托盘右键退出，或结束 `RemindAssistant` 进程），否则 `csc` 会因输出文件被占用报 `CS0016`。脚本本身不会自动结束进程。
- 不要删除 `assets\app.ico`，否则 `/win32icon` 编译失败。
- 修改 `src` 代码或 `assets` 中任意图片后都必须重新执行 `build.ps1`，否则运行的是旧资源。
- 素材更新流程：先替换/修复 `assets\raw\*_raw.png`，再运行 `tools\run-cutout.ps1` 生成 `assets\pet_*.png`，最后执行 `build.ps1`。示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\run-cutout.ps1 `
  -Src assets\raw\pet_stand1_raw.png -Out assets\pet_stand1.png -TargetH 480
```

- 构建成功后脚本会输出「编译成功」并列出 `dist\RemindAssistant.exe` 路径与大小。

---

## 3. 打包与分发

### 3.1 最小交付物

| 文件 | 是否必需 | 说明 |
| --- | --- | --- |
| `dist\RemindAssistant.exe` | 必需 | 单文件主程序，已内嵌全部素材与角色头像图标 |
| `dist\config.json` | 可选 | 已有配置。不随包分发时，首次启动会自动生成默认配置（喝水 60 分钟 / 站立活动 45 分钟 / 护眼 40 分钟 / 提肛训练 120 分钟） |

> 分发时不建议带上开发机的 `dist\config.json`（其中含个人提醒设置和桌宠坐标），除非明确需要预置配置。也不要把 `assets/`、`src/`、`tools/`、`debug.log` 打包给最终用户。

### 3.2 推荐部署目录

部署到当前用户或所有用户可写、路径固定不变（不要放在桌面或临时目录）的位置，例如：

```text
D:\Tools\RemindAssistant\RemindAssistant.exe
D:\Tools\RemindAssistant\config.json
```

**不要部署到 `C:\Program Files` 等只读目录**：程序默认把 `config.json` 写在 exe 同目录，写入失败时虽会临时回退到 `%AppData%\RemindAssistant\config.json`，但下次启动仍会优先读取 exe 同目录配置，导致设置无法跨重启保留。

---

## 4. 安装部署步骤

1. 将 `RemindAssistant.exe` 复制到目标目录（如 `D:\Tools\RemindAssistant\`）；
2. 如需保留原有设置，将备份的 `config.json` 一并复制到 exe 同目录；
3. 双击运行 `RemindAssistant.exe`：
   - 首次启动生成 `config.json`；
   - 桌面右下区域出现桌宠，同时托盘出现角色头像图标；
   - 默认显示一条启动问候气泡；
4. 需要立即打开设置时：
   - 双击托盘图标，或左键双击桌宠，或托盘/桌宠右键菜单选择「打开设置…」；
   - 也可以先退出程序，再执行 `RemindAssistant.exe --settings` 启动后自动弹出设置窗口；
5. 在设置中按需调整提醒项、免打扰时段、提示音、稍后提醒、开机自启，点击「保存」生效；
6. 将桌宠拖到习惯的位置，坐标会自动保存到 `config.json`；
7. 需要开机自启时，在设置界面勾选「开机自动启动」或托盘菜单勾选「开机自启」，保存后写入：

   ```text
   HKCU\Software\Microsoft\Windows\CurrentVersion\Run
   值名称：RemindAssistant
   值数据："<exe 完整路径>"
   ```

   无需管理员权限；如果系统「任务管理器 → 启动应用」或第三方安全软件禁用了该项，开机自启不会生效。

---

## 5. 配置与数据管理

### 5.1 配置文件位置

1. 优先：`<exe 所在目录>\config.json`（UTF-8 with BOM）；
2. 回退：`%AppData%\RemindAssistant\config.json`（仅当 exe 同目录写入失败时由 `Save()` 尝试写入）。

### 5.2 备份 / 恢复 / 重置

- 备份：退出程序后复制 `config.json`；
- 恢复：退出程序后覆盖 `config.json`，重新启动；
- 重置为默认配置：退出程序后删除 `config.json`，重新启动会自动生成默认配置并重建四条默认提醒。

### 5.3 迁移到新电脑或新目录

1. 在旧机器退出程序，复制 `config.json`；
2. 在新位置放置 `RemindAssistant.exe` 与 `config.json`；
3. 启动新位置程序后，若开启了 `AutoStart`，程序启动时会自动把 Run 注册表值更新为新 exe 路径；请先确认旧位置程序已退出且旧自启项已被覆盖；
4. 桌宠坐标 `PetX` / `PetY` 是屏幕绝对坐标，换机器或换分辨率后首次启动可能会被自动钳制回可见区域，按需要重新拖动摆位即可；
5. 若使用了自定义提示音，`SoundFile` 为音频文件的绝对路径，迁移时需同步复制音频文件并在设置中重新选择（或保持相同路径），否则播放时会自动回退到默认柔和铃声。

---

## 6. 升级

1. 托盘右键「退出」确认程序已关闭（不要直接覆盖正在运行的 exe）；
2. 备份 `config.json`；
3. 用新版 `RemindAssistant.exe` 覆盖旧版；
4. 启动新版，确认托盘图标、设置界面头像、提醒触发与配置内容正常；
5. 新版本若新增配置字段，缺失字段会按程序默认值处理（`EnsureDefaults` 只补齐关键缺省项），不影响已有提醒。

---

## 7. 卸载

1. 托盘右键退出程序；
2. 若开启过开机自启，可先在设置/托盘菜单取消勾选；也可在 PowerShell 中移除注册表项：

   ```powershell
   Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "RemindAssistant" -ErrorAction SilentlyContinue
   ```

3. 删除部署目录（含 `RemindAssistant.exe`、`config.json`，如存在 `debug.log` 一并删除）；
4. 如曾出现配置回退，可一并删除 `%AppData%\RemindAssistant` 目录。

---

## 8. 部署验收清单

- [ ] 双击 exe 后桌宠正常显示在屏幕右下区域，透明背景无黑底、无边框、不出现在任务栏；
- [ ] 托盘中显示角色头像图标，设置窗口标题栏左上角显示角色头像；
- [ ] 文件资源管理器中 exe 图标为角色头像；
- [ ] 重复运行 exe 时弹出「提醒助手已经在运行啦…」提示，不会启动第二个实例；
- [ ] 正常待机为固定工位 + 敲键盘/思考循环，工位不抖动、人物不穿模；
- [ ] 在设置界面点击「立即试一下」，对应动作与气泡正常展示（喝水/站立/护眼/提肛）；
- [ ] 修改提醒间隔并保存后，`config.json` 内容更新，重启后设置与桌宠坐标保留；
- [ ] 「稍后提醒」、免打扰时段、提示音（含各内置音色试听与自定义音频文件）、开机自启开关按预期生效；
- [ ] 托盘「暂停全部提醒」后不再弹出提醒，恢复后重新排期；
- [ ] 退出程序后进程已结束，重新启动一切正常。

---

## 9. 故障排查

| 现象 | 可能原因与处理 |
| --- | --- |
| 编译报 `CS0016`：无法写入输出文件 | 旧 `RemindAssistant.exe` 仍在运行占用文件。先从托盘退出或结束进程后再执行 `build.ps1` |
| 编译报找不到 `csc.exe` | 系统缺少 .NET Framework 4.x；安装 .NET Framework 4.8 后重试 |
| 启动提示「已经在运行」 | 单实例互斥体 `RemindAssistant_SingleInstance` 已存在；检查托盘或任务管理器中的已有实例 |
| 修改代码/图片后界面没变化 | 忘记重新执行 `build.ps1`，或运行的是旧目录中的 exe；重新构建并确认运行的是最新 `dist\RemindAssistant.exe` |
| 开机自启不生效 | 检查 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下 `RemindAssistant` 的值是否指向当前 exe 路径；检查任务管理器启动项/安全软件是否禁用；移动过目录后需手动启动一次新位置程序以刷新注册表路径 |
| 设置重启后丢失 | exe 所在目录不可写（如 `Program Files`）。移动到可写目录后重试；检查是否被安全软件拦截写入 |
| 提醒不触发 | 检查该项是否启用、全局是否暂停、当前是否处于免打扰时段、是否已有气泡等待处理；可先用托盘「立即演示提醒」或设置「立即试一下」验证动作 |
| 自定义提示音无声/变回默认铃声 | 检查 `config.json` 中 `SoundFile` 指向的文件是否存在且路径正确；wav 直接播放，mp3/wma 依赖系统 MCI 解码，格式不支持或解码失败时自动回退为默认柔和铃声 |
| 提肛训练提前/延后结束 | 训练总时长 = 准备 3 秒 + 组数 ×（收缩 + 放松）+ 完成停留 2.2 秒；使用「跳过训练」可提前结束 |
| 有异常但界面只弹提示 | 查看 exe 同目录下的 `debug.log`，最多记录约 40 条异常堆栈 |
| exe 图标或设置图标不显示 | Windows 图标缓存或未重新编译；确认使用最新 `build.ps1` 构建产物；必要时重启资源管理器或刷新图标缓存 |
| 高 DPI 下窗口大小/位置异常 | 程序已声明 DPI 感知并按系统 DPI 缩放；若多显示器不同缩放，可将桌宠拖回主屏后重新摆位保存坐标 |
| 托盘图标/桌宠消失 | 可能被系统折叠到托盘溢出区，或被其他全屏窗口覆盖；查看托盘溢出区或重启程序 |
