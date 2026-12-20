# MusicianIDV

Windows 上的轻量 MIDI 悬浮演奏器。支持 21 键和 36 键布局、音轨选择、移调、变速和本地试听。内置示例曲《歌声与微笑》。

## 快速开始

1. 安装 [Windows x64 的 .NET 8 桌面运行时](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)，从 [Releases](https://github.com/bpmiea/MusicianIDV/releases/latest) 下载发行包，解压运行 `MusicianIDV.exe`。
2. 程序会查找 `dwrg.exe`。也可以手动选择窗口。建议使用窗口化或无边框模式。
3. 在「选曲」中打开单个文件，或选择目录。曲库会记住目录，每次打开自动扫描其中及子目录中的 .mid 和 .midi 文件。可搜索曲名、相对路径，点击 ↻ 重新扫描。点击曲目即可载入。
4. 先试听并确认键位。打开游戏乐器并关闭聊天输入框，点击「自动演奏」或按 F9。目标窗口获得焦点后立即开始，保留原谱休止时间。如果系统未允许切换，请切到目标窗口再按 F9。

## 多选音轨

选择 MIDI 后，点击「音轨」勾选要合奏的声部。点「仅此轨」可单独选中一轨，再勾选其他轨道。支持全选、清空。点击「完成」后即可试听或自动演奏，两者共用所选轨道。切换曲目默认全选有音符的轨道，保留文件原始轨号与全曲速度变化。若鼓组未发声，请检查「忽略鼓组」设置。

## 按键发送方式

在「演奏与外观设置」里切换。默认使用 SendInput 扫描码，另外提供 SendInput 虚拟键、兼容键盘事件和 PostMessage 窗口消息。选择会自动保存。所有方式均检查前台窗口，目标程序可能不接收模拟输入。

仅在允许模拟键盘输入的场景使用。切出目标窗口会停止自动演奏。

## 快捷操作

| 操作 | 功能 |
| --- | --- |
| 右 Shift | 收起或展开主面板 |
| F9 | 开始自动演奏，灵动岛状态下也可用 |
| F7 | 暂停或继续 |
| F8 | 停止并释放按键 |

空闲或暂停时，5 秒未操作会自动收起。点击灵动岛主体即可展开。未播放时显示「就绪」。

## 从源码构建

在 Windows 上使用 .NET 8 SDK，进入仓库根目录运行以下命令。

```powershell
dotnet run --project checks
dotnet publish MusicianIDV/MusicianIDV.csproj -c Release -o publish
```

界面使用 WPF，MIDI 解析使用 [DryWetMIDI](https://github.com/melanchall/drywetmidi)。依赖许可见 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。
