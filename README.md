# SAS Code Hub

一个本地优先、面向统计编程场景的 SAS 代码与输出图表仓库。以类似博客的方式管理 SAS 程序：上传代码与结果图，按关键词搜索，查看带语法高亮的代码，并放大预览统计图表。

所有数据只保存在本机 SQLite 文件中，不依赖网络服务。

## 功能特性

- **代码仓库**：卡片网格展示 SAS 代码，支持标题、标签、作者、摘要和完整代码全文检索，按分类筛选，按最近更新、最新发布、浏览最多、标题排序。
- **我的收藏**：独立收藏视图；卡片右上角五角星可直接点击切换收藏状态（实心 / 空心）。
- **代码详情**：
  - 基于自定义 `SasCodeEditor` 的 SAS 语法高亮、行号、选择、撤销/重做与剪贴板。
  - 支持浅色 / 深色两套编辑器配色。
  - 查看分析说明、输出图片、代码信息与相关代码。
  - 支持编辑、复制代码、导出 `.sas` 文件、收藏与删除。
  - 点击输出图片可全屏放大预览。
- **上传 / 编辑代码**：填写标题、作者、分类、标签、摘要等元数据，导入 `.sas` 文件或直接编辑代码，上传最多 8 张输出图片（单张最大 8 MB，代码最大 300,000 字符）。
- **示例数据**：首次启动自动写入 6 篇示例 SAS 代码与 11 张示例输出图表；可在设置页恢复示例数据或清空全部数据。
- **外观设置**：浅色 / 深色 / 跟随系统，多套强调色，保存侧边栏折叠状态和窗口位置尺寸。
- **自动更新（Gitee Release）**：基于 Gitee Releases API v5（`zhi_xu/SasCodeHub`）支持启动静默检测与设置页手动检查更新，查看更新说明、实时下载进度、跳过版本，并自动解压替换程序文件（支持 `.zip`、`.7z`、独立 `.exe` 与安装包）后重启，本地数据库与设置完整保留。
- **界面字体**：英文与数字使用内置 Geist / Inter；中文回退到系统微软雅黑；代码编辑器内置 Cascadia Mono，跨电脑保持一致显示效果。

## 技术栈

| 组件 | 版本 / 说明 |
| --- | --- |
| 运行时 | .NET 11，支持 Native AOT 发布（win-x64） |
| UI 框架 | Avalonia 12.2.1，编译绑定（Compiled Bindings） |
| 组件库 | TKCode.Arc 1.3.5-preview.2，TKCode.Arc.Blocks.App / Fonts / Icons.Lucide 1.3.4 |
| 代码编辑器 | AvaloniaEdit 12.0.0，封装为 AOT 安全的 `SasCodeEditor` |
| MVVM | CommunityToolkit.Mvvm 8.4.2，使用源生成器，无运行时反射 |
| 数据库 | Microsoft.Data.Sqlite 10.0.14 |
| 图像处理 | SkiaSharp 3.119.4（示例图表生成与显示） |

## 运行与构建

### 环境要求

- Windows 10 / 11 x64
- .NET 11 SDK
- 若需 Native AOT 发布，需要安装 Visual Studio C++ 生成工具（MSVC 链接器）。

### 本地运行

```bash
dotnet run
```

### 常规构建

```bash
dotnet build -c Release
```

### Native AOT 发布

先确保 MSVC 的 `cl` / `link` 工具链在环境变量 `PATH`、`LIB`、`INCLUDE` 中，然后执行：

```bash
dotnet publish SasCodeHub.csproj -c Release -r win-x64 -p:PublishAot=true -p:SelfContained=true -p:StripSymbols=true
```

发布产物位于：

```text
bin\Release\net11.0\win-x64\publish\SasCodeHub.exe
```

### 发布新版本到 Gitee Release

1. 修改 `SasCodeHub.csproj` 中的 `<Version>`（例如 `0.0.3`）。
2. 执行上述 Native AOT 发布命令，并将 `publish` 目录打包为 `.zip`（推荐，兼容 Windows 10/11 内置解压）或 `.7z` 附件。
3. 在 Gitee 仓库 `zhi_xu/SasCodeHub` 创建对应标签（如 `0.0.3` 或 `v0.0.3`）的 Release 并上传附件；已安装旧版本即可自动检测并升级。
4. 可通过环境变量 `SASCODEHUB_GITEE_REPO=owner/repo` 覆盖默认检查的 Gitee 仓库（用于测试或自定义 Fork）。

说明：

- 项目关闭了 `UseOptimizedPublish`：.NET 11 SDK 的优化发布模式会丢失 Avalonia 编译后的 XAML，导致启动报 `No precompiled XAML found`。
- `Avalonia.AvaloniaEdit` 基于特定版本编译，因此所有 Avalonia 相关包保持 12.2.1。
- 项目不使用反射式编辑器注册与 LiteDB，均为兼容 Native AOT 做了替换。

## 数据存储

默认位置：

| 内容 | 路径 |
| --- | --- |
| 数据目录 | `%LOCALAPPDATA%\SasCodeHub\data\` |
| 目录库 / 搜索索引 | `%LOCALAPPDATA%\SasCodeHub\data\sas_code_hub.db` |
| 文档库（代码文档与图片） | `%LOCALAPPDATA%\SasCodeHub\data\sas_documents.db` |
| 用户设置 | `%APPDATA%\SasCodeHub\settings.json` |

两个 SQLite 数据库通过同一条代码记录的 `Id` 关联：

- **目录库**：保存标题、作者、分类、标签、摘要、浏览量、收藏状态、行数、图片数量以及搜索文本。
- **文档库**：保存完整 SAS 代码、分析说明、SAS 版本、修订号和输出图片二进制数据。

可通过环境变量覆盖数据目录（用于测试或便携运行）：

```bash
set SASCODEHUB_DATA_DIR=D:\my-sascodehub-data
```

## 项目结构

```text
SasCodeHub/
├─ App.axaml / App.cs         应用入口、主题与依赖注入
├─ AppSetup.cs                字体、Arc 组件与首帧主题配置
├─ AppFonts.cs                界面与编辑器字体栈
├─ Program.cs                 Avalonia 启动
├─ Assets/
│  ├─ sas-keywords.json       SAS 关键字数据（嵌入资源）
│  ├─ app.ico / app.png       应用图标
│  └─ Fonts/CascadiaMono.ttf  编辑器内置字体
├─ Controls/
│  ├─ SasCodeEditor.cs        自定义 AOT 安全 SAS 代码编辑器
│  ├─ SasLexer / SasColorizer / SasHighlighter / SasEditorTheme
│  ├─ Card.cs / Themes/       Arc Card 本地修复版（圆角边框）
│  └─ CardGridPanel.cs        响应式卡片网格面板
├─ Data/
│  ├─ AppPaths.cs             数据与设置路径解析
│  ├─ SqliteCatalog.cs        目录库、搜索与统计
│  └─ SqliteDocumentStore.cs  代码文档与图片存储
├─ Models/                    CodePost / CodeDocument / OutputImage / PostDraft
├─ Services/
│  ├─ PostService.cs          两库协调、校验、CRUD 与示例数据修复
│  ├─ SampleData.cs           6 篇示例 SAS 代码
│  └─ SampleImageFactory.cs   示例输出图表生成
├─ Syntax/                    SAS 词法分析器与 Token 定义
├─ ViewModels/                各页面 ViewModel（源生成命令与属性）
├─ Views/                     主窗口、代码仓库、详情、上传、设置、图片预览
├─ Settings/                  外观、强调色、窗口位置持久化
└─ promo/                     产品宣传片与介绍文案素材
```

## 自定义实现说明

- **SAS 语法高亮**：`Syntax/SasLexer.cs` 在后台线程完成词法分析，`SasHighlighter` 将结果转换为 AvaloniaEdit 着色，关键字表来自 `Assets/sas-keywords.json`。
- **AOT 兼容**：视图模型属性与命令由 MVVM Toolkit 源生成；JSON 设置使用源生成序列化上下文；编辑器和卡片控件均不依赖运行时反射或 `Reflection.Emit`。
- **卡片布局**：`CardGridPanel` 按可用宽度自适应列数并铺满内容区；卡片按顺序排列，不足一行的最后一行自动居中。
- **圆角修复**：本地 `CardTheme.axaml` 将边框绘制在裁剪层之外，避免高 DPI 下圆角描边被裁剪截断。
