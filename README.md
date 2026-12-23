# 提醒助手（RemindAssistant）

一个无边框、透明背景的 Windows 桌面宠物式提醒工具：屏幕右下角的小人会定时提醒你喝水、站立活动、护眼和做提肛训练，并用立绘动画和对话气泡陪伴你完成。

程序为单文件、零第三方依赖的 C# WinForms 应用（.NET Framework 4.8，Windows 10/11 自带），全部素材以嵌入资源形式打包进 `RemindAssistant.exe`。

---

## 1. 功能特性

- **桌面宠物**：透明分层窗口（`UpdateLayeredWindow`），无边框、不占任务栏，可拖动到屏幕任意位置并自动记住坐标。
- **定时提醒**：
  - 内置四条默认提醒：喝水（60 分钟）、站立活动（45 分钟）、护眼（40 分钟）、提肛训练（120 分钟）；
  - 支持新增、删除、启用/禁用、自定义名称/内容/间隔（1～1440 分钟）；
  - 同一时间只展示一条提醒，当前提醒处理完后才会继续触发下一条。
- **动作化展示**：不同提醒对应不同桌宠动作（喝水、站立伸懒腰、揉眼/远眺、提肛训练节奏动画等），切换动作使用交叉溶解过渡。
- **提肛训练计时**：按「准备 3 秒 → 每组收缩 N 秒 → 放松 M 秒 → 循环完成设定组数 → 完成停留」的节奏展示进度与引导。
- **免打扰时段**：支持跨午夜时段（如 23:00～08:00），期间到期的提醒自动顺延到免打扰结束后触发。
- **提示音与稍后提醒**：可选系统/内置柔和音色或自定义音频文件（wav/mp3/wma 等），设置中支持试听；普通提醒气泡提供「已完成 / N 分钟后再提醒 / 跳过」，稍后提醒时长 1～60 分钟可调。
- **设置界面**：独立设置窗口，支持修改未保存直接「立即试一下」预览；保存后按新间隔重新排期。
- **开机自启**：通过当前用户注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 实现，无需管理员权限。
- **角色头像图标**：托盘图标、设置窗口标题栏图标、exe 文件图标均使用角色头像（由 `pet_idle.png` 头部裁剪生成多尺寸 ICO）。
- **单实例运行**：重复启动会弹提示并退出，不会出现多个桌宠。

---

## 2. 使用方式

### 2.1 与桌宠互动

| 操作 | 效果 |
| --- | --- |
| 左键拖动人物 | 移动桌宠位置（自动限制在虚拟屏幕范围内并保存坐标） |
| 左键双击人物 | 打开设置窗口 |
| 右键任意位置 | 弹出右键菜单 |
| 点击气泡按钮 | 执行「已完成 / 稍后提醒 / 跳过 / 跳过训练」等操作 |

### 2.2 托盘菜单

- 打开设置…
- 立即演示提醒（用第一条可用提醒直接触发一次预览）
- 暂停全部提醒 / 恢复提醒（恢复时重新排期，避免积压提醒集中弹出）
- 开机自启（勾选开关）
- 退出

托盘双击也可打开设置窗口。

### 2.3 设置界面

**提醒项**

- 列表：左侧显示每条提醒（`●` 启用 / `○` 停用，末尾标注「（提肛）」）；
- 字段：名称、启用、提醒内容、触发间隔（分钟）、提醒类型（普通提醒 / 提肛训练）；
- 提肛训练参数：收缩秒数（1～60）、放松秒数（1～60）、组数（1～100）；
- 按钮：新增、删除、立即试一下（不保存直接预览）；
- 底部：保存（生效并重排期）、取消。

**全局设置**

- 提示音：开关 + 提示音音色下拉（柔和铃声默认 / 清脆木琴 / 清亮叮咚 / 系统提示音 / 自定义文件…）+ 「试听」+ 「选择文件…」，自定义支持 wav（原生播放）与 mp3/wma 等（系统 MCI 解码）；
- 免打扰：开关 + 起止时间（支持跨午夜）；
- 稍后提醒：分钟数（1～60）；
- 开机自动启动：写入/移除当前用户 Run 注册表项。

### 2.4 启动参数

```text
RemindAssistant.exe            正常启动
RemindAssistant.exe --settings 启动后立即打开设置窗口
```

> 由于单实例互斥体限制，`--settings` 仅在程序尚未运行时生效；如果已在运行，请双击托盘图标或桌宠打开设置。

---

## 3. 桌宠动作

`ReminderItem.Action` 可显式指定 `drink | stand | eye | kegel | alert`，留空或为 `auto` 时自动推断：

1. `Kind == "kegel"` → `kegel`
2. 名称包含「喝」或「水」→ `drink`
3. 名称包含「站」「活动」「走」→ `stand`
4. 名称包含「眼」→ `eye`
5. 其它 → `alert`

| 动作 | 表现 |
| --- | --- |
| 待机 `sit` | 工位场景（桌、电脑、椅子）固定不动；人物层循环「敲键盘 3 秒 → 抬头思考 1 秒」，敲键盘仅双手在键盘上交替起落，思考时头顶冒出跳动的省略号 |
| 喝水 `drink` | 喝水立绘，轻缓上下浮动 + 轻微左右摆动 |
| 站立活动 `stand` | 站立伸懒腰立绘，纵向拉伸起伏、微微上浮与左右舒展 |
| 护眼 `eye` | 「揉眼睛 2 秒 ⇄ 远眺 2 秒」循环，揉眼时双手画圈，远眺时缓缓抬头并向前探身 |
| 提肛训练 `kegel` | 气泡按时间轴展示准备、收缩、放松、组数与进度，结束后自动收起 |
| 通用 `alert` | 兜底立绘 + 弹跳/摇摆动效 |

动作切换时新旧姿势进行 0.34 秒交叉溶解淡入淡出。

---

## 4. 目录结构

```text
Remind Assistant/
├─ build.ps1                  编译脚本（调用系统自带 csc 生成 dist\RemindAssistant.exe）
├─ README.md                  项目说明文档（本文件）
├─ DEPLOY.md                  部署与运维文档
├─ src/                       源码
│  ├─ Program.cs              入口、单实例、托盘与右键菜单、提醒调度回调、设置打开与保存
│  ├─ PetWindow.cs            桌宠透明窗口：渲染、动画、气泡/按钮、提肛流程、拖动交互
│  ├─ SettingsForm.cs         设置窗口：提醒项编辑、全局设置、DPI 适配
│  ├─ Config.cs               配置模型、默认值、加载/保存/校验、动作推断
│  ├─ ReminderScheduler.cs    每秒调度：到期判定、免打扰顺延、忙碌排队
│  ├─ AutoStart.cs            HKCU Run 注册表开机自启
│  ├─ SoundService.cs         提示音播放：内置合成音色 + 自定义音频文件
│  ├─ Assets.cs               内嵌资源加载、角色头像多尺寸 ICO 生成、托盘图标
│  └─ NativeMethods.cs        分层窗口、GDI、DPI 相关 P/Invoke
├─ assets/                    运行时素材（会被编进 exe）
│  ├─ app.ico                 应用/窗体图标（角色头像多尺寸 ICO）
│  ├─ pet_idle.png            待机立绘（也用于生成头像图标）
│  ├─ pet_alert.png           通用提醒立绘
│  ├─ pet_bg.png              待机工位背景分层素材
│  ├─ pet_sittype2.png        敲键盘人物层素材
│  ├─ pet_sitthink2.png       思考人物层素材
│  ├─ pet_drink1.png          喝水动作素材
│  ├─ pet_stand1.png          站立活动动作素材
│  ├─ pet_eye1.png / pet_eye2.png  护眼揉眼/远眺素材
│  └─ raw/                    绿幕原始立绘（素材再加工用，不参与打包）
├─ tools/                     素材处理工具（不参与运行时）
│  ├─ Cutout.cs               绿幕泛洪抠图 + 裁剪缩放工具
│  └─ run-cutout.ps1          在内存中编译并调用 Cutout 的 PowerShell 脚本
└─ dist/                      构建与运行产物目录
   ├─ RemindAssistant.exe     主程序（单文件，内嵌全部素材）
   └─ config.json             运行配置（首次运行自动生成）
```

---

## 5. 技术架构

- **运行形态**：单进程 WinForms 应用；`Application.Run(_pet)` 以桌宠窗口为主消息循环，设置窗口以模态对话框方式打开。
- **窗口渲染**：
  - 使用 `WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` 样式，配合 `UpdateLayeredWindow` 实现逐像素透明与置顶；
  - 所有画面用 GDI+ 绘制到离屏位图后整帧提交；
  - 进程声明 DPI 感知，界面尺寸按系统 DPI 缩放。
- **动画循环**：定时器驱动逐帧重绘，按时间而非帧序号计算呼吸、起伏、交叉溶解、手部敲击与思考省略号等连续动画。
- **素材与图标**：所有 PNG 以 `/resource` 方式内嵌；`PetAssets` 支持按需加载，头像由 `pet_idle.png` 头部裁切后编码为多尺寸（16/20/24/32/40/48/64/128）32bpp ICO。
- **调度模型**：`ReminderScheduler.Tick` 每秒执行一次；未初始化项从当前时间起算一个完整间隔；免打扰期间到期项顺延至结束时间；有提醒正在展示时其余到期项等待。
- **配置持久化**：JSON 序列化（`JavaScriptSerializer`，UTF-8 BOM）；优先写到 exe 同目录 `config.json`，写入失败自动回退到 `%AppData%\RemindAssistant\config.json`。

---

## 6. 配置文件说明

默认路径：`<exe 所在目录>\config.json`。删除该文件后重新启动会生成默认配置。

```json
{
  "Reminders": [
    {
      "Id": "32位GUID",
      "Name": "喝水",
      "Message": "该喝水啦～ 喝几口水，补充身体水分吧！",
      "Enabled": true,
      "Kind": "normal",
      "Action": "",
      "IntervalMinutes": 30,
      "KegelContractSec": 5,
      "KegelRelaxSec": 5,
      "KegelSets": 10,
      "NextDueTicks": 0
    }
  ],
  "SoundEnabled": true,
  "SoundPreset": "soft",
  "SoundFile": "",
  "DoNotDisturbEnabled": false,
  "DndStart": "23:00",
  "DndEnd": "08:00",
  "AutoStart": false,
  "SnoozeMinutes": 5,
  "PetX": 3748,
  "PetY": 1653,
  "GlobalPaused": false,
  "StartupGreeting": true
}
```

| 字段 | 说明 |
| --- | --- |
| `Reminders[].Id` | 提醒唯一标识（32 位十六进制 GUID，缺失时自动补齐） |
| `Name` / `Message` | 提醒名称与气泡正文 |
| `Enabled` | 是否启用 |
| `Kind` | `normal` 普通提醒 / `kegel` 提肛训练 |
| `Action` | `drink / stand / eye / kegel / alert`，留空或 `auto` 按名称推断 |
| `IntervalMinutes` | 触发间隔（分钟，1～1440，小于 1 时回退 60） |
| `KegelContractSec` / `KegelRelaxSec` / `KegelSets` | 提肛收缩秒数、放松秒数、组数（小于 1 时分别回退 5、5、10） |
| `NextDueTicks` | 下次到期时间的本地 `DateTime.Ticks`；`0` 表示未初始化，调度器会从当前时间起算一个完整间隔 |
| `SoundEnabled` | 是否播放提示音 |
| `SoundPreset` | 提示音音色：`soft`（柔和铃声，默认）/ `marimba`（清脆木琴）/ `ding`（清亮叮咚）/ `system`（系统提示音）/ `custom`（自定义文件）；缺失或为空时默认 `soft` |
| `SoundFile` | 自定义提示音文件路径（`SoundPreset=custom` 时生效，支持 wav / mp3 / wma 等；文件缺失时播放默认柔和铃声） |
| `DoNotDisturbEnabled` / `DndStart` / `DndEnd` | 免打扰开关与起止时间（`HH:mm`，起止相同表示不生效） |
| `AutoStart` | 是否开机自启 |
| `SnoozeMinutes` | 「稍后提醒」分钟数（1～60） |
| `PetX` / `PetY` | 桌宠窗口坐标；默认 `-99999` 表示未设置，首次自动放到屏幕右下区域 |
| `GlobalPaused` | 托盘「暂停全部提醒」状态 |
| `StartupGreeting` | 启动时是否显示问候气泡 |

---

## 7. 素材处理与构建

- 素材来源：`assets/raw/*_raw.png` 为绿幕底原始立绘；
- 抠图命令（示例）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\run-cutout.ps1 `
  -Src assets\raw\pet_stand1_raw.png -Out assets\pet_stand1.png -TargetH 480
```

- 编译：参见 [DEPLOY.md](DEPLOY.md)。修改源码或 `assets` 中任意资源后，必须重新执行 `build.ps1` 才会生效。
- `assets/app.ico` 参与 `csc /win32icon`，运行时代码也会用同一套裁剪逻辑生成头像图标。

---

## 8. 注意事项

- 程序不联网、不依赖第三方运行库、不写系统目录（除用户主动开启开机自启时写 HKCU 注册表项）。
- 配置文件保存在 exe 同目录，建议将程序放在有写入权限的目录（如 `D:\Tools\RemindAssistant\`），不要放在 `Program Files` 等受保护目录。
- 单实例互斥体名为 `RemindAssistant_SingleInstance`。
- 运行日志：发生未捕获异常时会在 exe 同目录尝试写入 `debug.log`（最多约 40 条）便于排查，正常使用不会生成。
- 当前版本仅支持 Windows（WinForms + `UpdateLayeredWindow`）。
