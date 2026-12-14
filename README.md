English | [简体中文](README.zh-CN.md)

# Rtut

A local-first AI assistant desktop shell built with **Godot 4.7 (.NET / C#)**.
It talks to any OpenAI-compatible chat-completions endpoint, drives real work through
tool calls, keeps long-term memory on disk, and loads its capabilities as drop-in plugins.

> Windows-first. Everything the assistant knows or remembers stays in plain files next to the project.

---

## Features

| Area | What it does |
| --- | --- |
| **Chat** | Streaming completion with reasoning content support, multi-session history (`sessions/*.json`) |
| **Tools** | OpenAI-style function calling loop, per-turn tool-call budget, hard round cap |
| **PowerShell tool** | Built-in `run_powershell` — executes commands locally, 60 s timeout, 8 KB output cap |
| **Permission gate** | `safe` (block dangerous tools) / `ask` (confirm) / `allow` (always) |
| **Memory** | `memory.json` with `core` (identity, auto-injected every turn) and `long` (recalled on demand) scopes |
| **Persona** | `persona.txt` split into editable sections, hot-reloaded after save |
| **Plugins** | One collectible `AssemblyLoadContext` per plugin folder — a plugin can be swapped and actually unloaded |
| **UI** | Frameless transparent window, custom title bar, per-monitor DPI adaptation, damped resize scaling |

---

## Requirements

- Windows 10/11
- [Godot 4.7.2 .NET (mono)](https://godotengine.org/download/) — `Godot_v4.7.2-stable_mono_win64`
- .NET 8 SDK
- An API key for a chat-completions endpoint (defaults to `https://api.deepseek.com/chat/completions`)

## Getting started

```powershell
# 1. restore packages
dotnet restore

# 2. first-time config
copy config\app.json.example config\app.json
copy persona.example.txt persona.txt      # optional: your own persona

# 3. fill in config\app.json  ->  "apiKey"
#    (or leave it empty and set the DEEPSEEK_API_KEY environment variable)

# 4. run
godot --path . --  # or open project.godot in the Godot editor and press F5
```

`config/app.json` and `memory.json` are created on first run if missing.

### Configuration (`config/app.json`)

| Key | Default | Description |
| --- | --- | --- |
| `apiKey` | `""` | API key. Falls back to `DEEPSEEK_API_KEY` when empty |
| `baseUrl` | DeepSeek endpoint | Any OpenAI-compatible `/chat/completions` |
| `model` | `deepseek-chat` | Default model |
| `reasonerModel` | `deepseek-reasoner` | Model used when reasoning mode is on |
| `temperature` | `1.1` | Sampling temperature |
| `maxTokens` | `2048` | Response token limit |
| `historyTrim` | `40` | Messages kept in context |
| `permission` | `safe` | `safe` / `ask` / `allow` |
| `workspace` | project root | Working directory handed to tools |
| `toolCallLimitEnabled` | `true` | Enforce `maxToolCalls` per turn |
| `maxToolCalls` | `8` | Budget when the limit is enabled |
| `hardRoundLimit` | `40` | Absolute ceiling, forces a final answer |

---

## Docs

| File | Language | Contents |
| --- | --- | --- |
| [README.md](README.md) | English | Overview, features, configuration, tools, security |
| [README.zh-CN.md](README.zh-CN.md) | 简体中文 | 同上 |
| [docs/plugin-guide.md](docs/plugin-guide.md) | English | Writing a plugin: contract, build, loading, dangerous tools |
| [docs/plugin-guide.zh-CN.md](docs/plugin-guide.zh-CN.md) | 简体中文 | 同上 |

## Project layout

```text
Rtut/
├─ scripts/
│  ├─ Core/
│  │  ├─ AppConfig.cs       config load/save
│  │  ├─ LlmClient.cs       streaming HTTP client + tool-call parsing
│  │  ├─ Models.cs          ChatMessage / ToolCall models
│  │  ├─ MemoryStore.cs     memory.json store (core / long)
│  │  ├─ MemoryTools.cs     remember / recall tools
│  │  ├─ PersonaStore.cs    persona.txt section parser
│  │  ├─ SessionStore.cs    multi-session chat files
│  │  ├─ ToolRegistry.cs    tool registry, PowerShell tool, permission gate
│  │  └─ PluginLoader.cs    collectible plugin loading
│  └─ UI/
│     ├─ Main.cs            app shell, pages, chat loop
│     ├─ Main.tscn          entry scene
│     ├─ Splash.cs          boot pill
│     ├─ WindowChrome.cs    frameless window: drag, resize, snap, snap-corner
│     ├─ NeuTheme.cs        theme
│     ├─ AdaptiveLayout.cs  DPI / resize math
│     ├─ BrandMark.cs, NavIcons.cs
├─ PluginApi/               contract assembly (IPlugin, IPluginContext, ITool)
├─ plugins/
│  ├─ SampleClock/          built plugin output (.dll, git-ignored)
│  └─ src/SampleClock/      plugin source
├─ config/app.json.example
├─ persona.example.txt
├─ icon.png / icon.ico / splash.png
└─ project.godot, Rtut.csproj, nuget.config
```

Generated at runtime and **never committed**: `config/app.json`, `memory.json`,
`sessions/`, `exports/`, `persona.txt`, `*.log`, `.godot/`, `bin/`, `obj/`.

---

## Writing a plugin

See [docs/plugin-guide.md](docs/plugin-guide.md) — contract, project file, build step, loading model, dangerous tools.

---

## Tools shipped by default

| Tool | Description |
| --- | --- |
| `run_powershell` | Runs a command in local Windows PowerShell. Dangerous |
| `remember` | Writes a fact to `memory.json` (`core` or `long`) |
| `recall` | Searches `memory.json` by substring on key or value |

---

## Security notes

- The `run_powershell` tool executes **arbitrary local commands**. Keep `permission` at
  `safe` or `ask` unless you fully trust the endpoint you point at.
- `memory.json` and `persona.txt` are injected into the prompt every turn; treat them as
  part of your trust boundary.
- Never commit `config/app.json` — it holds your API key. `.gitignore` already excludes it.

## License

Add a `LICENSE` file of your choice (MIT is a good default) before publishing.
