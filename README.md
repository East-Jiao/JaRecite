# 日语练习簿（JaRecite）

一个 Windows 桌面日语学习应用：导入《新标日》风格的结构化笔记，自动提取课时、单词与语法点，
提供单词抽背、语法刷题、离线初始题库与可续跑的 TJU-LLM 后台补生成。

技术栈：WinUI 3（C# / XAML）+ Windows App SDK + .NET 10 + CommunityToolkit.Mvvm。

## 目录结构

```
JaRecite.slnx            解决方案（VS 2022/2026 可直接打开）
src/JaRecite.Core        可独立测试的核心逻辑：导入 / 课时识别 / 去重 / 抽样 / 判分 / 题库 / 校验 / API 客户端
src/JaRecite.App         WinUI 3 桌面应用
src/JaRecite.Cli         命令行工具：seed（离线生成初始题库）/ generate-api（补生成）/ stats
tests/JaRecite.Tests     xUnit 自动化测试（无需密钥、无需联网）
tools/icons              原创图标可编辑源稿（SVG）与导出脚本
data/seed                随包种子数据：从真实笔记提取的课时 / 单词 / 语法 / 初始题库
notes                    学习笔记（Markdown / 纯文本）
```

## 用 Visual Studio 启动

1. 双击 `JaRecite.slnx`（或 VS 中「打开项目或解决方案」）。
2. 解决方案资源管理器中右键 `JaRecite.App` →「设为启动项目」。
3. 选择 `x64` 平台与 `Debug`，按 F5 运行。

> **打包运行需要开发者模式**：WinUI 3 打包部署依赖 Windows 开发者模式。
> 若未开启：设置 → 系统 → For developers → 打开。未开启时 VS 部署会报
> `0x80073CF6` / Developer Mode 相关错误。
>
> 不想开开发者模式时，可用非打包方式运行（仅调试用）：
> `winapp run .\src\JaRecite.App -p:WindowsPackageType=None --detach`
> 或在 VS 中把 `JaRecite.App.csproj` 的 `<WindowsPackageType>` 设为 `None`。

命令行构建与运行：

```powershell
dotnet build JaRecite.slnx -c Debug
dotnet test  tests/JaRecite.Tests -c Debug      # 自动化测试
```

## 笔记目录与支持格式

- 默认读取你在「导入与题库」或「设置」中选择的目录（本仓库自带 `notes/`）。
- 支持 **Markdown（.md / .markdown）** 与 **纯文本（.txt）**；自动识别 UTF-8 / GB18030 编码。
- 识别规则：YAML frontmatter 的 `lesson` / `textbook`，或文件名 / 标题中的「第N课」「中级上/下」；
  单词表格（`| 单词 | 假名 | 声调 | 词性·释义 |`）；语法小节（`### N. 形式 —— 简述` 及 结构/意义/例句/注意）。
- 无法解析或无课时/单词/语法内容的文件会在导入结果中列出文件名与原因（如目录索引类文件）。
- 同一单词可归属多课；全局单词表去重。**重复导入不会产生重复词条或题目。**

## TJU-LLM 配置（系统设置）

打开应用左侧「设置」：

- **API Key**：仅保存在本机 `%LOCALAPPDATA%\JaRecite\settings.json`，不写入源码、文档或日志；界面只显示掩码。
- **Base URL**：默认 `https://ai.tju.edu.cn/api/v3/`，可覆盖。
- **模型**：默认 `tju-llm`。
- 也可用环境变量回退：`TJU_LLM_API_KEY`、`TJU_LLM_BASE_URL`。
- 「测试连接」按钮会用当前配置发一个极小请求验证连通性。

## 题库与补生成

- 应用首启动时若本地无数据，会用随包种子 `data/seed`（真实笔记提取结果）初始化。
- 「导入与题库」页提供：
  - **本地生成（离线）**：直接从笔记语法点出题（形式→意义、意义→形式、例句→形式、助词填空），不联网。
  - **API 生成（TJU-LLM）**：后台分批生成，显示进度 / 有效题数 / 失败状态；支持**取消**、**重试 / 续跑**
    （中断后从断点继续，已完成批次不重复请求）。每批经字段校验、选项校验、来源关联、去重与多解排查后才入库。
- 命令行补生成：

```powershell
# 离线初始题库
dotnet run --project src/JaRecite.Cli -- seed --notes notes --out data/seed
# API 补生成（读取设置或环境变量中的 Key；可 Ctrl+C 取消，重跑续跑）
dotnet run --project src/JaRecite.Cli -- generate-api --data <数据目录>
dotnet run --project src/JaRecite.Cli -- stats --data <数据目录>
```

## 测试

```powershell
dotnet test tests/JaRecite.Tests -c Debug
```

覆盖：课时识别、日语 Unicode 解析、多课词条去重、重复导入幂等、全局 / 课时抽样、不足 10 个词、
题目判分、无效题与重复题拒收、多解排查、生成中断后续跑、API 假响应（重试 / 取消 / 解析）。
常规测试不需要密钥或联网。

## 原创图标

- 可编辑源稿：`tools/icons/source/jarecite-icon.svg`（开合的练习簿 + 假名「ア」）。
- 导出：`powershell -NoProfile -File tools/icons/render.ps1`
  （headless Edge 渲染主图 → System.Drawing 高质量缩放 → 组装多尺寸 `AppIcon.ico` 与全部资产）。
- 导出结果写入 `src/JaRecite.App/Assets/`，已接入窗口标题栏、任务栏与打包资产。

## 数据目录

`%LOCALAPPDATA%\JaRecite\`：`study-data.json`（课时/单词/语法）、`question-bank.json`（题库）、
`settings.json`（设置，含密钥）、`generation-state.json`（生成续跑状态）、`import-report.json`。
打包与非打包模式使用同一路径规则。

## 已知限制

- 打包部署需开发者模式（见上）；非打包模式仅用于调试。
- 未配置 TJU-LLM Key 时，API 生成不可用，但离线本地生成与全部学习功能正常。
- 扫描件 / 二进制文件无法解析，会在导入结果中列出原因。