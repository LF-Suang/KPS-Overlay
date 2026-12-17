<p align="center"><img src="kps-overlay.svg" width="78" alt=""></p>
<h1 align="center">KPS Overlay</h1>
<p align="center">在 osu! 游戏画面或 OBS 直播中显示按键轨迹、每秒按键次数和实时曲线。</p>

<p align="center">
  <a href="https://github.com/Shuanjwd/KPS-Overlay/releases/download/v1.0.0/KPS-Overlay-v1.0.0-Windows-x64.zip"><img src="docs/images/download.svg" width="292" alt="下载 KPS Overlay v1.0.0 Windows x64 压缩包"></a>
</p>
<p align="center"><a href="https://github.com/Shuanjwd/KPS-Overlay/releases/latest">最新版本</a> · <a href="#快速上手">快速上手</a> · <a href="#接入-obs">接入 OBS</a> · <a href="docs/settings.md">详细设置</a></p>

<p align="center"><img src="docs/images/preview.png" width="720" alt="4K 自动演示，J 键点亮，下方依次显示实时 KPS、峰值、平均值、累计次数和 15 秒曲线"></p>

上图使用 4K 自动演示。想要相同的效果，在「Overlay设置」的「显示内容」中打开按键框和「显示按键」，再到「KPS 统计设置」里开启曲线，将显示时长设为 15 秒。

## 快速上手

1. **下载并完整解压。** 在 [最新版本](https://github.com/Shuanjwd/KPS-Overlay/releases/latest) 的 **Assets** 中选择文件名以 `Windows-x64.zip` 结尾的附件。两项 `Source code` 供开发者使用。
2. **启动主程序。** 双击解压目录里的 `KPSOverlay.exe`。请将两个程序、配置和网页文件保留在同一个文件夹里。
3. **试按键位。** 默认使用 osu!mania 4K。按下 <kbd>D</kbd> <kbd>F</kbd> <kbd>J</kbd> <kbd>K</kbd>，观察右侧「预览」。键位不同就点「重新绑定」，依次按下常用键。
4. **选择显示位置。** 自己玩时打开右上角的「悬浮窗」，直播时按下方步骤接入 OBS。关闭设置窗口后程序仍在托盘运行。

![默认设置界面，左侧选择模板，中间修改键位，右侧预览效果](docs/images/settings.png)

| 想做什么 | 在哪里设置 |
| --- | --- |
| 切换 osu!、taiko、catch 或 mania | 在左侧选模板，到「应用模式与键位绑定」查看应用模式。5K 至 9K 共用外观，键位分别保存 |
| 改变轨迹方向、速度、颜色 | 在「Overlay设置」的「按键轨迹条设置」与「按键框设置」中调整方向、速度与配色 |
| 看练习量 | 打开「历史统计」，按周、月或自选日期查看每日按键次数 |
| 防止悬浮窗挡住鼠标 | 将悬浮窗拖到合适位置，右键锁定。要再次移动，从托盘或设置中解锁 |

## 接入 OBS

1. 保持 `KPSOverlay.exe` 运行，在「OBS 源设置」选择合并源，记下画布宽高。
2. 在 OBS 的「来源」中点 **＋ → 浏览器**，保持「本地文件」未勾选。
3. 将下方地址粘贴到 URL 栏，宽高填入第一步的数值。确认后按几次绑定键，检查画面。

```text
http://127.0.0.1:24170/?mode=auto&view=all
```

如果想在 OBS 中分别摆放两块内容，可以添加两个浏览器源，各自使用对应的尺寸。

| 内容 | 浏览器源 URL |
| --- | --- |
| 仅按键轨迹 | `http://127.0.0.1:24170/?mode=auto&view=keys` |
| 仅 KPS 统计 | `http://127.0.0.1:24170/?mode=auto&view=kps` |

## 常见问题

**一定要安装 tosu 吗？**

可以离线使用。tosu 运行时，主程序会尝试自动连接。离线时可从托盘切换模式。

**游戏没开，累计次数为什么还在增加？**

未连接 tosu 时，默认会统计绑定键。右击托盘图标，取消勾选「未连接 tosu 时也计入累计按键次数」。每日历史仍会记录绑定键的按下次数。

**OBS 里看不到轨迹怎么办？**

先确认主程序正在运行，解压目录中保留了 `index.html` 和 `view.js`。检查「输出 Overlay 源」是否勾选，使用上面的自动模式地址，刷新浏览器源后再试按。

**怎样退出或升级？**

右击托盘图标选择退出。升级前备份 `config.json`（模板和键位）、`stats.json`（统计）以及已有的 `overlay.json` 和 `appearance.json`。把新版解压到新目录，再将备份复制过去。

更多选项见[详细设置](docs/settings.md)，包括模式绑定、悬浮窗布局、计数清零和配置字段。

## 从源码构建

在 Windows x64 上准备 MinGW-w64（支持 C++17 的 g++ 和 windres，放在 PATH 或 C:\mingw64\bin）和 .NET Framework 4.x。在源码根目录打开 cmd，依次运行以下命令。

```bat
if not exist config.json copy config.default.json config.json
build.bat
build-settings.bat
start.bat
```

运行时无需 Python 或单独的浏览器。请仅在临时目录中用配置副本运行 `test_core.cpp`，测试会改写配置。

## 开源许可

本项目采用 [MIT 许可证](LICENSE)。随附的 nlohmann/json 保留[原许可声明](JSON-LICENSE.txt)。
