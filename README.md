# 狂人日记

Windows x64 桌面日记与便签。打开即写今天的日记，也可以用彩色书签整理长期笔记。支持实时 Markdown、七天日期导航和贴边隐藏。

[下载 Windows x64 版](https://github.com/lonple/kuangrenriji/releases/latest) · [界面设计](source/doc/需求与界面设计.md)

![狂人日记界面示例](source/doc/preview.png)

## 运行

从 Releases 下载 Windows x64 压缩包，完整解压到可写目录，双击 `狂人日记.exe`。请将同目录 DLL 一起保留。需要 .NET Framework 4.6.2 或更新版本及 Microsoft Edge WebView2 Runtime。软件未数字签名。

- 初次启动为空白日历便签，直接输入 Markdown。光标进入相应文字时显示格式标记。右上角书本按钮打开速查。
- 七天栏默认以今天居中，点日期切换，点日历图标跳转。左侧加号新建普通便签，点书签切换。普通便签删除确认后无法从界面撤销。
- 拖动顶部空白处至屏幕顶部或右侧后松开，切换到其他窗口后收起。顶部窄条与窗口等宽，右侧窄条与窗口等高。悬停展开，仅查看时移开鼠标再次收起。拖回桌面内部取消吸附。贴边按钮默认收至右侧。
- 拖动窗口边框和四角调整大小，重启后保留尺寸。靠右时从左边调整宽度，靠上时从下边调整高度。
- 关闭后常驻托盘，单击恢复，右键退出。齿轮可为当前 Windows 用户启用登录时启动。移动程序前先关闭开机启动，移动后再开启。
- 本地明文数据保存在 程序同级的 data\notes.json。notes.json.bak 为前一次写入的副本，不能替代长期备份。退出程序后可复制 data 里的 notes.json、notes.json.bak 和 position.txt 备份日记和窗口设置。WebView 子目录是运行缓存。更新时保留 data 目录，发布压缩包不含个人数据。请将程序放在可写目录。保存失败时点击底部提示重试。
- 构建后可在浏览器打开 `source/prototype.html` 体验演示。示例内容刷新后清空，不与正式版共享数据。

## 构建与自测

在 Windows x64、Node.js 和 PowerShell 环境下，从项目根目录运行 ./source/build.ps1。编译前请先从托盘退出狂人日记。构建中间文件位于 source/.build，程序和压缩包输出到 app。首次构建从 NuGet 获取 WebView2 SDK 并使用 npm ci 安装编辑器依赖。使用系统 .NET Framework C# 编译器构建。执行 app/狂人日记.exe --test 可用临时目录进行两轮窗口初始化、编辑和恢复测试，退出码 0 表示通过。

## 项目目录

- [源码与构建脚本](source/)
- [需求与界面设计](source/doc/需求与界面设计.md) · [默认界面](source/doc/preview.png) · [展开界面](source/doc/expanded.png)
- `app/` 为本地构建输出目录，不纳入版本控制。


