[English](README.md) | 简体中文

# Rtut

一款基于 **Godot 4.7 (.NET / C#)** 构建的 Agent Harness 桌面框架 (｡･ω･｡)

面向任意 OpenAI 兼容的 chat-completions 端点，使用工具调用驱动真实任务，
长期记忆与配置全部基于纯文本文件持久化，能力以插件形式加载与回收。

> 目前优先适配 Windows 10/11，其余平台待验证 ₍₍ (ง ˙ω˙)ว ⁾⁾

---

## 特性一览

| 模块 | 说明 |
| --- | --- |
| **对话** | 流式生成，支持 reasoning 内容；思考与工具步骤收进同一个可折叠块，跑完自动收起；多会话历史基于 `sessions/*.json` 管理，首轮聊完由模型自动起标题 |
| **工具** | OpenAI 风格 function calling 循环，支持单轮调用预算与硬性轮数上限 |
| **PowerShell 工具** | 内置 `run_powershell`，60 秒超时，输出上限 8 KB |
| **权限闸** | `safe`（拦截危险工具）/ `ask`（贴输入框的授权卡片，逐次确认，可展开看参数）/ `allow`（全部放行） |
| **记忆** | `memory.json` 分 `core`（身份，每轮自动注入）与 `long`（按需召回）两级作用域 |
| **人设** | `persona.txt` 按段落可编辑，保存后热重载 |
| **插件** | 每个插件目录使用独立的可回收 `AssemblyLoadContext`，支持替换与卸载 |
| **界面** | 无边框透明窗口、自绘标题栏、逐显示器 DPI 适配、缩放阻尼；assistant 正文通栏无气泡 |

---

## 环境要求

- Windows 10/11
- [Godot 4.7.2 .NET (mono)](https://godotengine.org/download/) —— `Godot_v4.7.2-stable_mono_win64`
- .NET 8 SDK
- 一个 chat-completions 端点的 API key（默认指向 `https://api.deepseek.com/chat/completions`）

## 快速开始

```powershell
# 1. 还原依赖
dotnet restore

# 2. 首次配置
copy config\app.json.example config\app.json
copy persona.example.txt persona.txt      # 可选：换成你自己的人设

# 3. 填写 config\app.json 中的 "apiKey"
#    （或留空，改用 DEEPSEEK_API_KEY 环境变量）

# 4. 运行
godot --path . --  # 也可以用 Godot 编辑器打开 project.godot 后按 F5
```

`config/app.json` 与 `memory.json` 在首次运行时自动生成。

### 配置项（`config/app.json`）

| 键 | 默认值 | 说明 |
| --- | --- | --- |
| `apiKey` | `""` | API key，为空时读取 `DEEPSEEK_API_KEY` |
| `baseUrl` | DeepSeek 端点 | 任意 OpenAI 兼容的 `/chat/completions` |
| `model` | `deepseek-chat` | 默认模型 |
| `reasonerModel` | `deepseek-reasoner` | 开启推理模式时使用的模型 |
| `temperature` | `1.1` | 采样温度 |
| `maxTokens` | `2048` | 回复 token 上限 |
| `historyTrim` | `40` | 保留在上下文中的消息数 |
| `permission` | `safe` | `safe` / `ask` / `allow` |
| `workspace` | 项目根目录 | 交由工具使用的工作目录 |
| `toolCallLimitEnabled` | `false` | 是否启用单轮 `maxToolCalls` |
| `maxToolCalls` | `8` | 启用限制时的单轮预算 |
| `hardRoundLimit` | `100` | 关闭单轮限制时生效的硬上限，到达后强制收尾 |

---

## 文档

| 文件 | 语言 | 内容 |
| --- | --- | --- |
| [README.md](README.md) | English | 概览、特性、配置、工具、安全 |
| [README.zh-CN.md](README.zh-CN.md) | 简体中文 | 同上 |
| [docs/plugin-guide.md](docs/plugin-guide.md) | English | 编写插件：契约、编译、加载、危险工具 |
| [docs/plugin-guide.zh-CN.md](docs/plugin-guide.zh-CN.md) | 简体中文 | 同上 |

## 目录结构

```text
Rtut/
├─ scripts/
│  ├─ Core/
│  │  ├─ AppConfig.cs       配置读写
│  │  ├─ LlmClient.cs       流式 HTTP 客户端 + 工具调用解析
│  │  ├─ Models.cs          ChatMessage / ToolCall 模型
│  │  ├─ MemoryStore.cs     memory.json 存储（core / long）
│  │  ├─ MemoryTools.cs     remember / recall 工具
│  │  ├─ PersonaStore.cs    persona.txt 段落解析
│  │  ├─ SessionStore.cs    多会话记录文件（含标题读写）
│  │  ├─ PsRunner.cs        PowerShell 异步执行（超时 / 取消 / 杀进程树）
│  │  ├─ ToolRunner.cs      通用工具调用（线程池 + 超时 + 取消）
│  │  ├─ ChatTitle.cs       会话标题生成
│  │  ├─ ToolRegistry.cs    工具注册表、PowerShell 工具、权限闸
│  │  └─ PluginLoader.cs    可回收插件加载
│  └─ UI/
│     ├─ Main.cs            Harness 外壳、页面、对话循环
│     ├─ Main.tscn          入口场景
│     ├─ Splash.cs          启动胶囊
│     ├─ WindowChrome.cs    无边框窗口：拖拽、缩放、贴边、贴角
│     ├─ TurnView.cs        思考 / 工具步骤折叠块
│     ├─ ConfirmCard.cs     工具授权卡片
│     ├─ NeuTheme.cs        主题
│     ├─ AdaptiveLayout.cs  DPI / 缩放换算
│     ├─ BrandMark.cs, NavIcons.cs
├─ PluginApi/               契约程序集（IPlugin、IPluginContext、ITool）
├─ plugins/
│  ├─ SampleClock/          插件编译产物（.dll，已 git 忽略）
│  └─ src/SampleClock/      插件源码
├─ config/app.json.example
├─ persona.example.txt
├─ icon.png / icon.ico / splash.png
└─ project.godot, Rtut.csproj, nuget.config
```

运行时生成、**不要提交**：`config/app.json`、`memory.json`、
`sessions/`、`exports/`、`persona.txt`、`*.log`、`.godot/`、`bin/`、`obj/`。

---

## 导出打包

`export_presets.cfg` 里的 preset **Windows Desktop** 已配好，直接导出即可：

```powershell
godot --headless --path . --export-release "Windows Desktop" exports/Rtut.exe
```

要点：

- `binary_format/embed_pck=true` —— 单个 exe，pck 内嵌
- `debug/export_console_wrapper=0` —— 不生成控制台包装 exe，避免任务栏先闪默认图标
- `application/icon=res://icon.ico` 且 `application/modify_resources=true` —— exe 资源内注入 Rtut 图标
- 非托管数据（coreclr 等）落在 `exports/data_Rtut_windows_x86_64/`，分发时和 exe 放一起
- `exports/`、`sessions/`、`*.log` 已被 `.gitignore` 忽略，不进仓库

---
## 编写插件

见 [docs/plugin-guide.zh-CN.md](docs/plugin-guide.zh-CN.md)：契约、工程文件、编译、加载模型、危险工具。

---

## 默认内置工具

| 工具 | 说明 |
| --- | --- |
| `run_powershell` | 在 Windows PowerShell 中执行命令。标记为危险 |
| `remember` | 向 `memory.json` 写入一条事实（`core` 或 `long`） |
| `recall` | 按 key 或 value 子串检索 `memory.json` |

---

## 安全提示

- `run_powershell` 会执行**任意系统命令**。除非完全信任所指向的服务端，
  否则建议将 `permission` 保持在 `safe` 或 `ask`。
- `memory.json` 与 `persona.txt` 每轮都会注入提示词，请将它们视作信任边界的一部分。
- 不要提交 `config/app.json`，其中包含 API key。`.gitignore` 已将其排除。

## 许可

基于 [MIT License](LICENSE) 开源，欢迎 Issue 与 PR (๑•̀ㅂ•́)و✧
