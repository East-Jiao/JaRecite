# 日语练习簿（JaRecite）

Windows 桌面日语学习应用：导入《新标日》风格的结构化笔记，自动提取课时、单词与语法点；
以**对话窗口**带你背单词、出语法题、扩充题库，也能自由问答。离线可用（内置本地 Tutor），
配置 TJU-LLM API 后由 AI 主持与讲解。

技术栈：WinUI 3（C# / XAML）+ Windows App SDK + .NET 10 + CommunityToolkit.Mvvm。

## 目录结构

```
JaRecite.slnx            解决方案（VS 2022/2026 可直接打开）
src/JaRecite.Core        可独立测试的核心逻辑：导入 / 课时识别 / 去重 / 抽样 / 判分 / 题库 / 校验 / API 客户端
src/JaRecite.App         WinUI 3 桌面应用（对话窗口 + 设置）
src/JaRecite.Cli         命令行工具：seed / generate-api / stats
tests/JaRecite.Tests     xUnit 自动化测试（无需密钥、无需联网）
tools/icons              原创图标可编辑源稿（SVG）与导出脚本
tools/Installer          自研单文件安装器（内嵌 应用+notes 的 payload.zip）
tools/make-installer.ps1 一键生成安装包
notes                    学习笔记（Markdown / 纯文本）
```

## 用 Visual Studio 启动

1. 双击 `JaRecite.slnx`；右键 `JaRecite.App` →「设为启动项目」。
2. 选 `x64` + `Debug`，F5 运行。

> **打包运行需要开发者模式**（设置 → 系统 → For developers → 打开），否则部署报
> `0x80073CF6`。不想开开发者模式时用非打包方式（仅调试）：
> `winapp run .\src\JaRecite.App -p:WindowsPackageType=None --detach`

```powershell
dotnet build JaRecite.slnx -c Debug
dotnet test  tests/JaRecite.Tests -c Debug      # 自动化测试
```

## 导航结构

左侧导航三项：**对话**、**单词**、**设置**。

- **对话**：聊天式学习窗口（见下）。
- **单词**：结构化抽背——全部单词表（日文/读音/释义/课时）、**按课时抽背**、**全局随机抽背**；
  翻面 / 记得 / 没记住、轮末汇总、重练没记住的词；面包屑如「单词 › 第 3 课 › 抽背」可点击返回。
- **设置**：API / 主题 / 笔记目录。

## 对话窗口

对话窗口像聊天 Agent 一样工作：

- 内置**系统提示词**告知 AI：这是「日语练习簿」、当前有哪些课时/单词/语法点/题目、以及它的职责
  （背单词、出语法题、生成题库、答疑并给出处）。
- **离线本地 Tutor**：不配置 API 也能说「开始背单词」「语法练习」「生成题库」「重练」，
  由本地逻辑主持轮次、判分、给解析与出处。
- **配置 API 后**：自由问答与讲解由 TJU-LLM 完成（携带最近对话上下文）。
- 对话页**左下角齿轮**快速配置 API（Key 仅存本机、掩码显示）。
- 快捷指令按钮：开始背单词 / 语法练习 / 生成题库 / 导入笔记。

## 设置

- **API Key / Base URL / 模型**：默认 Base URL `https://ai.tju.edu.cn/api/v3/`、模型 `tju-llm`，可覆盖；
  也可用环境变量 `TJU_LLM_API_KEY` / `TJU_LLM_BASE_URL` 回退。密钥只存
  `%LOCALAPPDATA%\JaRecite\settings.json`，不写入源码、文档或日志。
- **主题**：跟随系统 / 浅色 / 深色，保存后立即生效。
- **笔记目录**：选择笔记文件夹。

## 笔记导入与支持格式

- 支持 **Markdown（.md/.markdown）** 与 **纯文本（.txt）**；自动识别 UTF-8 / GB18030。
- 识别 frontmatter `lesson`/`textbook`，或文件名/标题中的「第N课」「中级上/下」；
  单词表格与语法小节（结构/意义/例句/注意）。
- 同一单词可归属多课；全局单词表去重；**重复导入不产生重复词条或题目**。
- 无法解析的文件在对话/导入结果中列出文件名与原因。

## 题库与补生成

- 离线：对话中说「生成题库」或 `dotnet run --project src/JaRecite.Cli -- seed --notes notes --out data/seed`，
  从笔记语法点生成（形式→意义、意义→形式、例句→形式、助词填空）。
- API 补生成：对话中说明或 `dotnet run --project src/JaRecite.Cli -- generate-api`；
  后台分批、只发送所需笔记片段、逐题校验入库、支持取消与**中断续跑**。
- 每批经字段/选项/答案/来源/去重/多解校验后才入库。

## 安装包与发布

```powershell
# 生成安装包（应用+notes 内嵌，自包含单文件）到根目录 JaRecite-Setup.exe
powershell -NoProfile -File tools/make-installer.ps1
```

- 双击 `JaRecite-Setup.exe` 即安装到 `%LOCALAPPDATA%\JaRecite`（应用 + notes），
  并创建桌面 / 开始菜单快捷方式；已有设置文件会被保留（保护你的 API Key）。
- 根目录 `日语练习簿-Release.lnk` 为自用快捷方式（指向自包含 Release 发布）。
- 发布产物：`dotnet build -c Release`、`dotnet publish -c Release -r win-x64 --self-contained`。
- 应用通过 `WindowsAppSDKSelfContained=true` **自带 Windows App SDK 运行时**：
  非打包双击启动无需开发者模式、也无需系统预装运行时
  （否则 AutoInitialize 会报 `REGDB_E_CLASSNOTREG` 而无法启动）。

## 测试

```powershell
dotnet test tests/JaRecite.Tests -c Debug
```

覆盖课时识别、日语 Unicode、多课去重、重复导入幂等、全局/课时抽样、不足 10 词、判分、
无效/重复题拒收、多解排查、中断续跑、API 假响应（重试/取消/解析）。常规测试不需要密钥或联网。

## 原创图标

- 源稿 `tools/icons/source/jarecite-icon.svg`（开合练习簿 + 假名「ア」）。
- 导出 `powershell -NoProfile -File tools/icons/render.ps1` → 写入 `src/JaRecite.App/Assets/`。

## Git 约定

仅**代码、文档、notes** 入库；`publish/`、安装包、快捷方式、`data/`（生成数据）、
`.tools/`、密钥与日志文件均在 `.gitignore` 中，避免泄露 API Key。

## 已知限制

- 打包部署需开发者模式；非打包仅调试。
- 未配置 API Key 时由本地 Tutor 主持（离线可用），自由问答需 API。
- 扫描件 / 二进制文件无法解析，会列出原因。