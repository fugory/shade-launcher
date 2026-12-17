# Shade

Windows 本地应用启动器和截图标注工具。支持中文、拼音、英文缩写和使用频率排序。搜索框每次空白打开，只有主动粘贴时才检查剪贴板。

**[下载 Windows 体验包](https://github.com/fugory/shade-launcher/releases/latest/download/Shade-Windows.zip)** · [版本记录](https://github.com/fugory/shade-launcher/releases) · [报告问题或提出建议](https://github.com/fugory/shade-launcher/issues/new/choose)

![Shade 搜索框](docs/idle.png)

## 第一次使用

1. 在 Windows 10 / 11 x64 上完整解压 ZIP，双击 `Shade.exe`。程序在系统托盘常驻，依赖 .NET Framework 4.8。发行文件未签名。
2. 按 **Alt + 空格**，输入 `jsb` 打开记事本，或输入 `ps` 搜索 PowerShell。热键被占用时尝试 **Alt + Shift + 空格**，也可双击托盘放大镜。
3. 按 **Ctrl + Alt + 空格**，拖动框选截图，右键取消。松开鼠标后，图片会留在原位供标注。

默认不开启登录启动。右击托盘图标可以更改面板尺寸、添加应用、暂停热键或退出。升级前先保存悬浮图片并退出旧版，移动程序后请重新勾选登录启动。

## 搜索与排序

| 操作 | 用法 |
| --- | --- |
| 打开 | 方向键选择，Enter 打开，Alt + Enter 定位，Ctrl + Enter 请求管理员权限 |
| 关闭 | Esc 或在空框中快速按两次退格键 |
| 添加便携软件 | 拖入可信的 EXE、LNK，或在托盘菜单添加扫描目录 |
| 自定义缩写 | 在托盘中编辑应用与缩写，每行按 Tab 分隔名称、完整路径和空格分隔的别名。保存后刷新索引 |

匹配优先级依次为完整名称或别名、前缀、包含、模糊。相同匹配级别按通过 Shade 启动的次数排序。计数可从托盘菜单清空。

## 截图与图片编辑

![用测试图演示标注和调色板](docs/editor-test.png)

- 直接拖动图片可移动，滚轮缩放。点击颜色圆点选择颜色和粗细。Esc 退出绘制模式。
- Ctrl + Z 撤销，Ctrl + C 复制编辑结果，Ctrl + S 保存 PNG。**截图时剪贴板里是原图，打码后请重新复制。**
- 按住 Ctrl 拖出图片，右键取消并回到原位置。目标程序报告接收成功后悬浮窗自动关闭。
- 在搜索框中按 Ctrl + V 粘贴图片。按 Ctrl + D 可让面板失焦后保持显示，方便从资源管理器拖入图片。

## 隐私和限制

Shade 在本机搜索，不包含遥测或云端 AI。配置和应用启动计数保存在 `%LOCALAPPDATA%\ShadeLauncher`，不记录搜索词。玻璃效果在内存中对局部屏幕画面进行模糊。拖出图片会创建临时 PNG，成功后约两分钟尝试清理，异常退出或文件占用可能导致残留。

游戏保护依据全屏状态、进程名和安装路径判断，可能漏判或误判。默认只阻止弹窗，选择暂停快捷键可释放按键。部分商店应用、混合 DPI 多屏和跨应用拖放仍需更多设备验证。卸载时取消登录启动，退出后删除解压目录。按需保留或删除本地配置。

## 构建与检查

在 Windows 上使用 PowerShell 7 和 .NET Framework 自带的 C# 编译器。运行以下命令后，在配置目录检查 test.txt、layout.txt 和 focus-test.txt。测试包含本机应用匹配结果和预览图，请勿直接上传配置目录。

```powershell
./build.ps1
Start-Process .\Shade.exe --test -Wait
Start-Process .\Shade.exe --preview -Wait
Start-Process .\Shade.exe --focus-test -Wait
```

拼音表来自 [pypinyin 0.55.0](https://github.com/mozillazg/python-pinyin)，使用 U+4E00 到 U+9FFF 的单字默认读音，见[第三方许可](pypinyin-license.txt)。多音字可以通过别名纠正。
