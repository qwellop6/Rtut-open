[English](README.md) | 简体中文

# Rtut

一个本地优先的 AI 助手桌面外壳，用 **Godot 4.7 (.NET / C#)** 写的。
它对接任意 OpenAI 兼容的 chat-completions 接口，靠工具调用干实事，
长期记忆落在磁盘上，能力以插件形式热插拔。

> 优先支持 Windows。助手知道和记住的一切都是项目旁边的纯文本文件。

---

## 功能

| 模块 | 做什么 |
| --- | --- |
| **对话** | 流式生成，支持 reasoning 内容，多会话历史（`sessions/*.json`） |
| **工具** | OpenAI 风格 function calling 循环，单轮工具调用预算，硬性轮数上限 |
| **PowerShell 工具** | 内置 `run_powershell`，本地执行命令，60 秒超时，输出上限 8 KB |
| **权限闸** | `safe`（拦危险工具）/ `ask`（逐次确认）/ `allow`（全放行） |
| **记忆** | `memory.json` 分 `core`（身份，每轮自动注入）和 `long`（按需召回） |
| **人设** | `persona.txt` 按段落可编辑，保存后热重载 |
| **插件** | 每个插件目录一个可回收 `AssemblyLoadContext`，能换掉也能真卸载 |
| **界面** | 无边框透明窗口、自绘标题栏、逐显示器 DPI 适配、缩放阻尼 |

---

## 环境要求

- Windows 10/11
- [Godot 4.7.2 .NET (mono)](https://godotengine.org/download/) —— `Godot_v4.7.2-stable_mono_win64`
- .NET 8 SDK
- 一个 chat-completions 接口的 API key（默认指向 `https://api.deepseek.com/chat/completions`）

## 快速开始

```powershell
# 1. 还原依赖
dotnet restore

# 2. 首次配置
copy config\app.json.example config\app.json
copy persona.example.txt persona.txt      # 可选：换成你自己的人设

# 3. 填 config\app.json 里的 "apiKey"
#    （或者留空，改用 DEEPSEEK_API_KEY 环境变量）

# 4. 运行
godot --path . --  # 也可以用 Godot 编辑器打开 project.godot 按 F5
```

`config/app.json` 和 `memory.json` 首次运行时会自动生成。

### 配置项（`config/app.json`）

| 键 | 默认值 | 说明 |
| --- | --- | --- |
| `apiKey` | `""` | API key，为空时读 `DEEPSEEK_API_KEY` |
| `baseUrl` | DeepSeek 端点 | 任意 OpenAI 兼容的 `/chat/completions` |
| `model` | `deepseek-chat` | 默认模型 |
| `reasonerModel` | `deepseek-reasoner` | 开启推理模式时用的模型 |
| `temperature` | `1.1` | 采样温度 |
| `maxTokens` | `2048` | 回复 token 上限 |
| `historyTrim` | `40` | 保留在上下文里的消息数 |
| `permission` | `safe` | `safe` / `ask` / `allow` |
| `workspace` | 项目根目录 | 交给工具使用的工作目录 |
| `toolCallLimitEnabled` | `true` | 是否启用单轮 `maxToolCalls` |
| `maxToolCalls` | `8` | 启用限制时的单轮预算 |
| `hardRoundLimit` | `40` | 绝对上限，到达后强制收尾 |

---

## 文档

| 文件 | 语言 | 内容 |
| --- | --- | --- |
| [README.md](README.md) | English | 概览、功能、配置、工具、安全 |
| [README.zh-CN.md](README.zh-CN.md) | 简体中文 | 同上 |
| [docs/plugin-guide.md](docs/plugin-guide.md) | English | 写插件：契约、编译、加载、危险工具 |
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
│  │  ├─ SessionStore.cs    多会话聊天文件
│  │  ├─ ToolRegistry.cs    工具注册表、PowerShell 工具、权限闸
│  │  └─ PluginLoader.cs    可回收插件加载
│  └─ UI/
│     ├─ Main.cs            程序外壳、页面、对话循环
│     ├─ Main.tscn          入口场景
│     ├─ Splash.cs          启动胶囊
│     ├─ WindowChrome.cs    无边框窗口：拖拽、缩放、贴边、贴角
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

## 写一个插件

见 [docs/plugin-guide.md](docs/plugin-guide.md)：契约、工程文件、编译、加载模型、危险工具。

---

## 默认自带的工具

| 工具 | 说明 |
| --- | --- |
| `run_powershell` | 在本地 Windows PowerShell 里执行命令。危险 |
| `remember` | 往 `memory.json` 写一条事实（`core` 或 `long`） |
| `recall` | 按 key 或 value 子串搜索 `memory.json` |

---

## 安全提示

- `run_powershell` 会执行**任意本地命令**。除非你完全信任所指向的服务端，
  否则把 `permission` 保持在 `safe` 或 `ask`。
- `memory.json` 和 `persona.txt` 每轮都会注入提示词，请把它们当作信任边界的一部分。
- 千万别提交 `config/app.json`，里面有你的 API key。`.gitignore` 已经排除了。

## 许可

发布前自己放一个 `LICENSE`（MIT 是个不错的默认选择）。
