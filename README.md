# Ally Hub

Ally Hub 是适用于 ROG Xbox Ally X 的全屏游戏和应用启动器。支持手柄、触屏和鼠标，可读取本机已安装的 Steam 游戏，也可启动本地游戏和 Windows 应用。当前源码基于 1.0.0。适用于 Windows 11 x64，使用 .NET Framework 4.8 或更新版本。

Ally Hub 是独立项目，与 ASUS、Microsoft、Xbox 和 Valve 无隶属关系。

## 使用

1. 首次安装时，在「选择目标位置」点击「浏览」选择当前账户有写入权限的安装目录。安装后从 Windows 桌面或开始菜单打开 Ally Hub。已有安装会原位升级。卸载入口在「Windows 设置 → 应用 → 已安装的应用」，收藏、游玩记录和隐藏库资料会保留在当前账户中。
   使用免安装版时，双击应用 EXE 即可。若旧版仍在运行，请先从「设置 → 启动与返回 → 退出 Ally Hub」退出，再安装或启动新版。曾在旧位置启用登录自启的用户，可在新版中重新开启这项设置。
2. 从「游戏库」上下滚动，选择游戏进入详情，可以启动和收藏。独立游戏通过「添加本地游戏」选择游戏主程序 EXE。重新插入存储卡后可刷新游戏库。进入「应用」可直接搜索并打开 Windows 开始菜单中的应用。
3. 方向键、十字键或左摇杆移动焦点，A 确认、B 返回，LB/RB 切换页面。首页将焦点移到游戏封面时，主视觉和启动按钮会切换至该游戏。选中封面按 A 进入详情。鼠标和触屏可直接操作。
4. 「设置 → 启动与返回」可开启当前用户登录自启。登录后由 Windows 安排启动时机，桌面可能先出现。如果掌机登录后先进入 Xbox 模式，在该页打开系统的 Xbox 模式设置并关闭「启动时进入 Xbox 模式」。「返回 Windows 桌面」会最小化 Ally Hub，可从任务栏或双击桌面快捷方式回到首页。

目前支持在 Windows 桌面环境运行和登录自启。Xbox 模式的系统主页由 Windows 提供的候选列表决定，Ally Hub 尚未在 RC73XA 真机的「选择主应用」中出现。

## 画面

首页优先使用本机 Steam 游戏的主视觉，超宽主图按较宽的视野呈现，减少人物被裁掉的情况。缺少主视觉时使用卡西尼号拍摄的《In Saturn’s Shadow》。来源为 NASA/JPL-Caltech/Space Science Institute，原图见 [素材鸣谢](assets/CREDITS.txt)。「设置 → 外观」提供曜石红、冷雾蓝和琥珀金三套主题，玻璃可选通透、均衡和浓雾，也可关闭游戏背景。

## 隐藏游戏

打开「设置 → 隐私」，第一次进入时创建并确认六位密码。解锁后在隐藏库点击「添加游戏」，从当前游戏库选择要隐藏的游戏。隐藏库也可启动游戏或移回公开库。离开隐藏库、启动隐藏游戏、窗口失焦、锁屏或休眠会重新上锁。连续输错 5 次须等候 60 秒。

隐藏和密码控制适用于 Ally Hub 内的入口。Steam 客户端、文件管理器及 Windows 快捷方式仍可自行启动游戏。收藏、隐藏和密码校验资料保存在当前账户的 %LOCALAPPDATA%\AllyHub\profile.dat，并用 Windows DPAPI 保护。忘记密码后，当前版本没有找回入口。

## 游戏记录

最近游玩记录从 Ally Hub 确认启动游戏时开始统计。Steam 游戏使用 AppID 启动，本地游戏建议选择游戏主程序。Ally Hub 等待匹配的游戏窗口出现，并在自己仍位于前台时请求切换。游戏结束后准备好首页。第三方启动器、游戏自己的窗口行为和 Windows 焦点规则会影响切换效果。

## 从源码构建

用 Windows PowerShell 5.1 在仓库根目录执行以下命令。构建脚本使用 .NET Framework 自带的 C# 编译器。

```powershell
.\build.ps1
.\build.ps1 -Test
.\tests\ui-check.ps1 -OutputDirectory .\ui-results
.\tests\game-window-check.ps1
```

默认生成 `bin\AllyHub.exe`。测试使用独立临时目录、程序生成的测试背景和临时编译的游戏进程。WPF 界面测试会在指定目录输出原生渲染图。窗口测试使用真实进程和窗口，模拟系统的前台切换结果。Steam 游戏、内置手柄和唤醒行为须在掌机上进一步验证。

如果需要安装包，先构建应用，再用 [Inno Setup](https://jrsoftware.org/isinfo.php) 编译 `install.iss`。编译需要 Inno Setup 所附的简体中文语言文件 `Languages\ChineseSimplified.isl`。输出位于 `bin` 目录。

## 许可

项目源码、文档和项目图标采用 [MIT 许可证](LICENSE)。默认土星照片遵循 [素材鸣谢](assets/CREDITS.txt) 中链接的使用条款，游戏美术由本机 Steam 客户端提供。
