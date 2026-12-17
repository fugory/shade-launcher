# Shade · Windows 应用启动器与截图标注工具

**Alt + 空格** 搜应用，按回车回到上次用的窗口。**Ctrl + Alt + 空格** 截图，标完直接粘贴。

[**下载 Windows 版 ZIP**](https://github.com/fugory/shade-launcher/releases/latest/download/Shade-Windows.zip) · [更新日志](CHANGELOG.md) · [反馈问题或建议](https://github.com/fugory/shade-launcher/issues/new/choose)

| 搜索应用与切换窗口 | 截图与悬浮标注 |
| :--- | :--- |
| <img src="docs/search.png" width="440" alt="输入 chat，显示 ChatGPT 和微信，蓝线表示已有窗口"> | <img src="docs/editor-test.png" width="340" alt="在截图上添加文字、框选、箭头和手绘标记"> |
| 输入中文、拼音首字母或英文缩写。蓝线表示已有窗口可切换。 | 单击工具标一次，双击连续标注。滚轮缩放，按住 Ctrl 可拖到聊天框。 |

Windows 10 / 11 x64 · .NET Framework 4.8 · 本地搜索，无需账号

## 第一次使用

1. 在 Windows 10 / 11 x64 上完整解压 ZIP，双击 `Shade.exe`。**启动后默认不弹窗**，在系统托盘的隐藏图标里找放大镜，依赖 .NET Framework 4.8。发行文件未签名。
2. 按 **Alt + 空格**，输入 `jsb` 打开记事本，或输入 `ps` 搜索 PowerShell。热键被占用时尝试 **Alt + Shift + 空格**，也可双击托盘放大镜。
3. 按 **Ctrl + Alt + 空格**，拖动框选截图，右键取消。松开鼠标后，图片会留在原位供标注。

默认不开启登录启动。右击托盘图标可以更改面板尺寸、添加应用、暂停热键或退出。升级前先保存悬浮图片并退出旧版，移动程序后请重新勾选登录启动。

## 搜索与排序

| 操作 | 用法 |
| --- | --- |
| 切回应用 | 面板在前台时，在任意位置滚动或用方向键选择，再按空格或 Enter 优先恢复最近使用的匹配窗口，找不到时启动应用 |
| 查看列表 | 空框中按 ↑ 或向上滚动看正在运行的应用，按 ↓ 或向下滚动看最近通过 Shade 使用的应用。反向逐项退回，到第一项后再反向一步切换列表 |
| 更多操作 | Shift + Enter 请求新开，具体行为取决于应用。Alt + Enter 定位，Ctrl + Enter 请求管理员权限 |
| 关闭 | Esc 或在空框中快速按两次退格键 |
| 添加便携软件 | 拖入可信的 EXE、LNK，或在托盘菜单添加扫描目录 |
| 自定义缩写 | 在托盘中编辑应用与缩写，每行按 Tab 分隔名称、完整路径和空格分隔的别名。保存后刷新索引 |

匹配优先级依次为完整名称或别名、前缀、包含、拼写容错、模糊。相同匹配级别按通过 Shade 启动的次数排序。计数和最近使用记录可从托盘菜单清空。搜索框每次空白打开，不会自动填入剪贴板内容。

**拼错也能搜。** 试试输入 `caht` 找 ChatGPT，或输入 `weixni` 找微信。没有直接匹配时，Shade 会尝试修正相邻字母颠倒等错误，最多显示三个纠错候选。不会改写输入或保存错拼。[容错规则与测速结果](CHANGELOG.md)

## 应用代理

右击托盘图标选择「应用代理」。默认不额外设置代理。可以按应用选择 Windows 手动代理或自定义 HTTP / HTTPS 地址，不支持 PAC、账号密码或提权启动。设置保存在本机配置目录的 `app-proxy.tsv`。只使用可信代理。

完全退出目标应用后，再通过 Shade 启动。Shade 通过 `HTTPS_PROXY` 向新进程传递设置，子进程可能继承。是否采用取决于应用，不改变 Windows 系统代理。

## 截图与图片编辑

- **连续标注**　双击工具后出现两个蓝点，右键或 Esc 退出。按住 Shift 或鼠标中键可临时移动图片。

- 直接拖动图片可移动，滚轮缩放。点击颜色圆点选择颜色和粗细。Esc 退出绘制模式。
- **文字**　选 T 后单击定位或拖出文字区域，拖动虚线框移动，拖动控制点调大小。Enter 换行，Ctrl + Enter 或点击框外确认，Esc 取消。用 T 再点文字可修改。马赛克覆盖的文字会合并到图片中。
- **复制与保存**　截图时自动复制原图，确认标注或撤销后自动更新。Ctrl + Z 撤销，Ctrl + C 手动复制，Ctrl + S 保存 PNG。**原图可能留在剪贴板历史中，发送敏感截图前请核对粘贴结果。**
- 按住 Ctrl 拖出图片，右键取消并回到原位置。目标程序报告接收成功后悬浮窗自动关闭。
- 在搜索框中按 Ctrl + V 粘贴图片。按 Ctrl + D 可让面板失焦后保持显示，方便从资源管理器拖入图片。

## 隐私和限制

Shade 在本机搜索，不包含遥测或云端 AI。配置、应用使用计数和最近使用的最多 24 个应用保存在 `%LOCALAPPDATA%\ShadeLauncher`，不记录搜索词。玻璃效果在内存中对局部屏幕画面进行模糊。拖出图片会创建临时 PNG，成功后约两分钟尝试清理，异常退出或文件占用可能导致残留。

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
