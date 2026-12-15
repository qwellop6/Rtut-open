English | [简体中文](README.zh-CN.md)

# Rtut

An agent harness desktop framework built on **Godot 4.7 (.NET / C#)** (｡･ω･｡)

It talks to any OpenAI-compatible chat-completions endpoint, drives real tasks through
tool calls, persists long-term memory and configuration as plain text files, and loads
its capabilities as swappable plugins.

> Windows 10/11 first; other platforms are still untested ₍₍ (ง ˙ω˙)ว ⁾⁾

---

## Features

| Area | What it does |
| --- | --- |
| **Chat** | Streaming completion with reasoning content support; reasoning and tool steps fold into one collapsible block that closes itself when the turn ends; multi-session history backed by `sessions/*.json`, auto-titled by the model after the first turn |
| **Tools** | OpenAI-style function calling loop, per-turn tool-call budget, hard round cap |
| **PowerShell tool** | Built-in `run_powershell` — 60 s timeout, 8 KB output cap |
| **Permission gate** | `safe` (block dangerous tools) / `ask` (an inline card above the composer, per call, expandable args) / `allow` (always) |
| **Memory** | `memory.json` with two scopes: `core` (identity, injected every turn) and `long` (recalled on demand) |
| **Persona** | `persona.txt` split into editable sections, hot-reloaded after save |
| **Plugins** | One collectible `AssemblyLoadContext` per plugin folder — plugins can be swapped and actually unloaded |
| **UI** | Frameless transparent window, custom title bar, per-monitor DPI adaptation, damped resize scaling; assistant text runs full width without a bubble |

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

# 3. fill in "apiKey" in config\app.json
#    (or leave it empty and use the DEEPSEEK_API_KEY environment variable)

# 4. run
godot --path . --  # or open project.godot in the Godot editor and press F5
```

`config/app.json` and `memory.json` are generated automatically on first run.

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
| `toolCallLimitEnabled` | `false` | Enforce `maxToolCalls` per turn |
| `maxToolCalls` | `8` | Budget when the limit is enabled |
| `hardRoundLimit` | `100` | Ceiling used when `toolCallLimitEnabled` is off, forces a final answer |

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
│  │  ├─ SessionStore.cs    multi-session chat files (with title read/write)
│  │  ├─ PsRunner.cs        async PowerShell runner (timeout / cancel / kill tree)
│  │  ├─ ToolRunner.cs      generic tool runner (thread pool + timeout + cancel)
│  │  ├─ ChatTitle.cs       session title generation
│  │  ├─ ToolRegistry.cs    tool registry, PowerShell tool, permission gate
│  │  └─ PluginLoader.cs    collectible plugin loading
│  └─ UI/
│     ├─ Main.cs            harness shell, pages, chat loop
│     ├─ Main.tscn          entry scene
│     ├─ Splash.cs          boot pill
│     ├─ WindowChrome.cs    frameless window: drag, resize, snap, snap-corner
│     ├─ TurnView.cs        collapsible reasoning / tool-step block
│     ├─ ConfirmCard.cs     inline tool-approval card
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

## Exporting

The **Windows Desktop** preset in `export_presets.cfg` is ready to use:

```powershell
godot --headless --path . --export-release "Windows Desktop" exports/Rtut.exe
```

Notes:

- `binary_format/embed_pck=true` — single exe with the pck embedded
- `debug/export_console_wrapper=0` — no console wrapper exe, so the taskbar never flashes a default icon
- `application/icon=res://icon.ico` with `application/modify_resources=true` — Rtut icon injected into the exe resources
- unmanaged runtime files live in `exports/data_Rtut_windows_x86_64/`; ship them next to the exe
- `exports/`, `sessions/` and `*.log` are git-ignored

---
## Writing a plugin

See [docs/plugin-guide.md](docs/plugin-guide.md) — contract, project file, build step, loading model, dangerous tools.

---

## Tools shipped by default

| Tool | Description |
| --- | --- |
| `run_powershell` | Runs a command in Windows PowerShell. Marked as dangerous |
| `remember` | Writes a fact to `memory.json` (`core` or `long`) |
| `recall` | Searches `memory.json` by substring on key or value |

---

## Security notes

- The `run_powershell` tool executes **arbitrary system commands**. Keep `permission` at
  `safe` or `ask` unless you fully trust the endpoint you point at.
- `memory.json` and `persona.txt` are injected into the prompt every turn; treat them as
  part of your trust boundary.
- Never commit `config/app.json` — it holds your API key. `.gitignore` already excludes it.

## License

Released under the [MIT License](LICENSE). Issues and PRs are welcome (๑•̀ㅂ•́)و✧

