# Flowchemy

Visual AI workflows on a pure .NET stack: drag widgets onto a canvas, link them, run them, and get documents, decks and data.

Flowchemy is an open-source (Apache-2.0), Flowise-style workflow builder built with .NET 10 and Blazor. Drop **widgets** (document loaders, prompt templates, LLMs, outputs…) onto a canvas, connect them, set their properties and run the chain. It is designed to run on Windows, macOS, Linux or Docker, on your own machine or (in a later iteration) in the cloud, and to work with local models (Ollama) as well as hosted ones.

**Status:** pre-alpha. Current iteration: Iteration 1 (foundation and "Hello World"); see [docs/iteration](docs/iteration/README.md) for its status.

## Principles
Extensible by design (new widgets without touching the core) · secure by default · sovereign AI (local LLMs, no telemetry) · human-readable import/export · cross-platform · small, well-tested code. Full list: [docs/PRINCIPLES.md](docs/PRINCIPLES.md).

## Quick start
Run it locally with the [.NET 10 SDK](https://dotnet.microsoft.com/download):
```bash
dotnet run --project src/Flowchemy.Web     # then open http://localhost:5080
```
The first visit asks you to create the administrator account. Then you can create projects, upload `.md` and `.txt` files, and add credentials (Echo works offline; [Ollama](https://ollama.com) for local models; any OpenAI-compatible server). Data is kept in `src/Flowchemy.Web/App_Data`; delete that folder to start over.

The workflow editor arrives later in Iteration 1, and so does Docker (`docker compose up --build`, then http://localhost:8080).

## Documentation
| Doc | What's in it |
|---|---|
| [Architecture](docs/ARCHITECTURE.md) | layers, contracts, extension points |
| [Widget guide](docs/WIDGET_GUIDE.md) | how to build your own widget |
| [Workflow file format](docs/WORKFLOW_FORMAT.md) | import/export JSON and issue codes |
| [Security](docs/SECURITY.md) | security baseline, reporting vulnerabilities, licence policy |
| [Conventions](docs/CONVENTIONS.md) | code, tests, coverage, git |
| [Decisions](docs/DECISIONS.md) · [Roadmap](docs/ROADMAP.md) | why things are as they are, and what's next |
| [Playbook](docs/PLAYBOOK.md) | how this repo is developed with Claude Code |

## Contributing
Widgets are the easiest way in: see the [widget guide](docs/WIDGET_GUIDE.md). A full contributing guide arrives with Iteration 1.

## Licence
[Apache-2.0](LICENSE) (DEC-012). Third-party notices: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Flowchemy's user experience is inspired by [Flowise](https://github.com/FlowiseAI/Flowise) (Apache-2.0). No Flowise code or assets are used.
