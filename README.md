# 字选 FontDesk 3.3 预览 3

在 Windows 中浏览、试排、下载和切换字体。可以先用自己的文字对比字形，再选择桌面、全局映射、应用或网页。

[下载便携压缩包](dist/FontDesk-3.3.0-preview.3.zip) · [下载单文件程序](dist/FontDesk.exe) · [查看 SHA-256](dist/SHA256SUMS.txt) · [功能范围与验证指南](docs/FontDesk-3.3-preview-3.md)

需要 Windows 10 或 11 及 .NET Framework 4.8。退出已打开的字选，解压后运行 FontDesk.exe。新旧版本共享字体源和备份，不能同时运行。程序未进行代码签名。

本预览版使用 Windows 标准管理员授权处理全局映射。未包含 NSudo 运行库、外部 NSudo 启动入口或目标进程注入功能。原有主分支保持独立。

## 试排与收藏

- 在「本机字体」中按 Ctrl + F 搜索中文名或英文名，按 Esc 清空搜索。列表里的 Aa 展示本机字形。
- 点击预览文字直接编辑，拖动滑块调整字号。预览字号不会改变系统字号。「重置」只恢复示例文字和预览字号。
- 「界面对比」并排显示当前桌面图标字体和所选字体。点击星标收藏，可在搜索框下方开启「只看收藏」。
- 窗口使用浅蓝配色与自绘标题栏。最大化、最小化和还原交给 Windows，切换页面和打开字体源菜单遵循系统动画设置。

## 批量应用

在「本机字体」选好字体，点击「批量应用…」。可以逐项勾选，也可以点「全选」。默认选择当前账户和已找到的受支持应用。全局映射、网页样式和「同时覆盖独立配置」默认关闭。「全选」只选择目标，独立配置需要另外开启。

- 开启「同时覆盖独立配置」可一并替换 Windows Terminal 中各配置显式指定的 `font.face`，以及 VS Code 用户设置里单个或组合语言项中的 `editor.fontFamily`。字选会分别保存原值。项目工作区、其他用户配置和旧版终端字段不在范围内。
- 勾选「所有账户的字体映射」会请求 Windows 管理员授权并发送刷新通知。批量应用使用普通映射，如果此前替换过字体登记，此次会还原这些登记。需要保留高级选项时，请单独使用「全局应用…」。
- 每项分别报告结果。取消授权或某项写入失败时，其他已选项目仍会继续。已保存设置的应用可能需要重新打开。点击「切换到恢复」可按各自备份还原。
- 字选暂不直接修改微信聊天文字或 OpenFrp 界面。使用[自带字体](https://learn.microsoft.com/windows/win32/directwrite/custom-font-sets-win10)的程序可能不会跟随 Windows 映射。

## Chrome 和 Edge 网页正文

在「批量应用…」中勾选「Chrome 和 Edge 网页正文」并应用。也可在「选择目标程序…」中点选已打开的浏览器，再点「网页样式…」。

1. 复制结果页显示的目录，默认是 `%LOCALAPPDATA%\FontDesk\WebFont`。其中只有扩展清单和 CSS 样式表。
2. 在 [Chrome](https://developer.chrome.com/docs/extensions/get-started/tutorial/hello-world) 的 `chrome://extensions` 或 [Edge](https://learn.microsoft.com/microsoft-edge/extensions-chromium/getting-started/extension-sideloading) 的 `edge://extensions` 打开开发者模式，选择加载已解压的扩展并指定该目录。两个浏览器需要分别加载。
3. 刷新网页。更换字体后，在浏览器中重新加载扩展再刷新网页。停用或移除「字选 · 网页字体」即可恢复。

扩展会对浏览器允许访问的普通 HTTP 和 HTTPS 网页应用样式，尽量保留代码、图标和输入控件。浏览器菜单、标签栏、内部页面和部分自绘内容不在范围内。字选不会自动安装扩展或改动浏览器配置。

## 选择目标程序

在「本机字体」选中字体，点击右上角「选择目标程序…」。输入应用名筛选，或点「刷新」重新读取列表。刷新会保留原来选择的程序，列表不会自动选中第一项。

| 标记 | 操作 |
| --- | --- |
| 可应用 | 在已识别的应用配置中保存字体。再次选择同一应用可点「恢复原字体」 |
| 网页样式 | 在 Chrome 或 Edge 中使用生成的网页样式扩展 |
| 手动设置 | 复制所选字体名称，在支持自定义字体的程序内自行选择。字选不会改写这类应用的配置 |

直接设置支持已有默认 `settings.json` 的 [Windows Terminal](https://learn.microsoft.com/windows/terminal/customize-settings/profile-appearance) 和 [Visual Studio Code](https://code.visualstudio.com/docs/configure/settings)。前者调整 `profiles.defaults.font.face`，后者调整 `editor.fontFamily`。可选「同时覆盖独立配置」以处理上文列出的独立字体值。调整作用于共用该配置的窗口，不涉及进程注入，不会更改系统字体或要求管理员授权。

程序列表会合并相同名称的窗口，也会列出有可识别设置文件的应用。字选在 `%LOCALAPPDATA%\FontDesk\Applications` 单独保存字体值和恢复所需的记录。其他设置和注释会保留。如果字体已由其他程序改动，字选会停止写入并提示冲突。

## 导入与下载

可以拖入 TTF、OTF、TTC 文件或点击「导入字体」。在「在线字体」中可使用 HTTPS 文件直链、内置 Google Fonts 目录或自定义字体源。请使用可信来源并核对字体授权。

首次打开「默认配置」没有预置服务器地址。点击「浏览内置字体库」即可使用内置目录。点击「＋」添加新源，填写 HTTPS 字体清单地址或包含 fonts.json 的目录地址。下拉菜单可以切换已保存的源。

清单中的 url 支持相对路径。family 用来匹配已安装的字族。可选字段 sha256 应填写字体文件的 64 位十六进制 SHA-256。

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

## 应用与恢复

| 范围 | 效果 | 恢复 |
| --- | --- | --- |
| 当前账户 | 更改桌面图标、传统菜单和对话框等界面字体 | 「恢复原字体」读取首次切换前的备份 |
| 所有账户 | 经 Windows 管理员授权后更改常用字体的系统映射。仅安装在当前账户的字体可能需要安装到所有账户 | 「恢复映射」还原字选管理的全局映射与登记，保留已安装的字体文件 |

两个范围相互独立。全局设置中的「同时替换原字体登记」默认关闭，开启时会将部分原字族登记暂时置空，可能影响其他账户的显示。关闭该选项再应用会还原此前替换的登记。可单独选择是否发送刷新通知。部分应用需要重新启动或注销后才会生效，使用自带字体的应用可能不受影响。

收藏、字体源和账户字体备份位于 `%LOCALAPPDATA%\FontDesk`，导入的字体位于 `%LOCALAPPDATA%\Microsoft\Windows\Fonts`。全局映射备份位于 `HKLM\SOFTWARE\FontDesk\EnhancedFonts`。如检测到其他程序修改了受管理的映射，字选会报告冲突。

## 许可与署名

左下角「关于与许可」可离线阅读下列文档。便携压缩包也附有独立的 licenses 目录。

- [字体许可](assets/licenses/)涵盖内置目录中的站酷小薇体、马善政楷书与 Noto Sans SC。字体文件按需下载，内置目录固定到 Google Fonts 提交 `4662aa00aa3cbe69de11428b65ead922c2ab9683` 并校验 SHA-256。
- [NSudo 9.0 Preview 1 版权资料](assets/licenses/NSudo-9.0-Preview1/)与 [8.2 版权资料](assets/licenses/NSudo-8.2/)按版本保留了上游许可原文、贡献者名单和第三方声明。它们是历史与参考资料，安装包不含这两个运行库。第三方许可仅适用于相应作品。

## 构建与验证

使用 Windows PowerShell 和 .NET Framework 自带的 C# 编译器。运行以下命令可生成单文件程序、压缩包和校验清单。

~~~powershell
.\package.ps1
~~~

以下验证使用独立后台桌面和隔离的测试数据。测试覆盖批量应用与部分失败、独立配置恢复、网页样式导出、预览、收藏、字体源、许可页面、紧凑布局及原生窗口操作。不会写入实际全局字体设置。

~~~powershell
$test = Join-Path $env:TEMP 'FontDesk-verify.exe'
.\build.ps1 -Verify -Destination $test
.\tests\Run-BackgroundVerification.ps1 -Executable $test -Destination "$env:TEMP\FontDesk-ui" -Mode ui
.\tests\Run-BackgroundVerification.ps1 -Executable $test -Destination "$env:TEMP\FontDesk-native" -Mode native-window
~~~
