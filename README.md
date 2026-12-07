# 字选 FontDesk

Windows 桌面字体切换器，当前版本为 1.6.0。

## 使用

打开 dist/FontDesk.exe。选择本机字体后点击「应用到系统」，首次切换会保存原始字体，可通过「恢复原字体」恢复。

字体设置作用于当前账户的桌面图标、传统菜单和对话框。应用可以使用自己的字体，部分已打开的窗口需要重新打开后刷新显示。

## 功能

- 搜索本机字体并编辑预览文字。
- 导入 TTF、OTF 和 TTC 字体文件，支持拖放和重复导入。
- 从 Google Fonts 内置字体库或 HTTPS 文件直链下载字体。
- 使用自定义字体清单，添加多个源并保存选择。
- 自绘下拉菜单、弹窗和页面过渡。
- 无系统标题栏的窗口，支持拖动、缩放、最大化、还原和最小化。
- 100% 不透明的窗口背景和浅蓝色操作控件。

导入的字体保存在当前用户的 %LOCALAPPDATA%\Microsoft\Windows\Fonts，字体源和原字体备份保存在 %LOCALAPPDATA%\FontDesk。

## 构建

在 Windows 上安装 .NET Framework 4.x，使用 PowerShell 执行以下命令。构建脚本使用系统自带的 C# 编译器。

~~~powershell
.\build.ps1
~~~

也可以指定输出位置。

~~~powershell
.\build.ps1 -Destination C:\path\FontDesk.exe
~~~

源码位于 src/，构建资源位于 assets/。运行时无需联网加载界面资源。

## 自定义字体源

在「在线字体」点击「＋」，填写名称和 HTTPS 地址。目录地址会解析为该目录下的 fonts.json，也可以填写 JSON 清单的完整链接。

清单示例如下。url 支持相对清单地址解析，family 用于匹配本机已安装字体。sha256 字段可选，提供时须为字体文件的 64 位十六进制 SHA-256。

~~~json
{
  "fonts": [
    {
      "name": "示例字体",
      "family": "Example Font",
      "description": "示例字体说明",
      "url": "Example-Regular.ttf"
    }
  ]
}
~~~

默认配置的地址需要自行填写。当前仓库尚未配置 VPS 服务。

## 验证

1.6.0 在本机验证了字体源下拉、双向页面过渡、链接弹窗、拖动和缩放、最大化与还原、最小化与任务栏恢复、动画关闭。窗口还原后的位置和尺寸经过检查。

导入与字体设置逻辑在前期版本验证过。本次仓库整理重新编译了全部源码。

## 第三方字体

内置在线目录引用 Google Fonts 仓库中的 ZCOOL XiaoWei、Ma Shan Zheng 和 Noto Sans SC，下载地址固定到提交 4662aa00aa3cbe69de11428b65ead922c2ab9683，下载后检查 SHA-256。

对应 SIL Open Font License 原文位于 assets/licenses/。字体在用户下载时获取。
