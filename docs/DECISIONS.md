# Decision log

Short ADR-style log. Status: **Accepted** · **Proposed** (confirm in the named iteration and milestone) · **Open** (owner decides) · **Superseded by DEC-x**. New entries take the next number. Entries are superseded, never deleted.

| ID | Date | Status | Decision | Why / notes |
|---|---|---|---|---|
| DEC-001 | 2026-11-15 | Accepted | Target **.NET 10 (LTS)** and C# 14; `global.json` pins SDK 10.0.1xx or a later feature band. | .NET 9 left support on 2026-11-10. .NET 11 (STS, released 2026-11-10) has the same end of support (November 2028), but the UI and canvas libraries target .NET 10 today. Revisit with .NET 12 (LTS). |
| DEC-002 | 2026-11-15 | Proposed (It 1 · M3) | **Blazor Web App** with **global WebAssembly interactivity**; account pages stay static SSR. | The canvas must be lag-free, so pointer events must not cross the network (rules out Server and Auto modes for the editor). The server keeps secrets and runs workflows. |
| DEC-003 | 2026-11-15 | Proposed (It 1 · M3) | **MudBlazor 9.x** (MIT) as the UI library. | Material Design is close to Flowise's look; full .NET 10 support; rich components. Needs an interactive render mode. |
| DEC-004 | 2026-11-15 | Proposed (It 1 · M4, spike S1) | Canvas: **Z.Blazor.Diagrams** (MIT) behind Flowchemy's own canvas adapter; fallback: custom SVG canvas. | Mature, free Blazor diagram library with custom nodes, ports and links. The spike must confirm .NET 10 static assets, WebAssembly performance (100 nodes) and MudBlazor inputs inside nodes. A .NET 10-compatible fork exists if needed. |
| DEC-005 | 2026-11-15 | Accepted | LLM access through **Microsoft.Extensions.AI** `IChatClient`: Ollama via **OllamaSharp**, OpenAI-compatible endpoints via **Microsoft.Extensions.AI.OpenAI**, plus a built-in **Echo** client for offline demos and tests. | One abstraction for local and hosted models (P11). `Microsoft.Extensions.AI.Ollama` is deprecated in favour of OllamaSharp. |
| DEC-006 | 2026-11-15 | Proposed (It 1 · M3) | **EF Core + SQLite** by default; each workflow is stored as its canonical JSON document. | Zero-configuration local install (P7); one serializer for storage, export and import (P8). PostgreSQL for the cloud in a later iteration. |
| DEC-007 | 2026-11-15 | Proposed (It 1 · M1) | Widgets declared with **attributes**; descriptors drive the UI; widgets are plain objects with parameterless constructors that get services from the run context. | Least code per widget (W5); back-end-only widgets need no front-end code (P3, P4); simple serialization and testing. |
| DEC-008 | 2026-11-15 | Accepted | Project file format: JSON `*.flowchemy.json` with readable ids and `widgetId.portId` links; comments and trailing commas accepted on import. | Notepad++-friendly (P8). |
| DEC-009 | 2026-11-15 | Proposed (It 1 · M5) | Run events streamed with **Server-Sent Events** (`TypedResults.ServerSentEvents`). | A one-way stream is enough, and simpler than SignalR. |
| DEC-010 | 2026-11-15 | Accepted | Tests: **xUnit v3**, **bUnit**, **NSubstitute**, **coverlet**; no FluentAssertions 8+, no Moq. | Licence policy; mainstream tools. The test runner mode (VSTest or Microsoft.Testing.Platform) is chosen in It 1 · M1. |
| DEC-011 | 2026-11-15 | Proposed (It 1 · M1) | Repo tooling as **.NET file-based apps** (`dotnet run scripts/<name>.cs`). | Pure .NET and cross-platform, with no bash/PowerShell split. |
| DEC-012 | 2026-11-15 | Accepted (owner, 2026-11-20) | Project licence: **Apache-2.0** (`LICENSE`). | Permissive with a patent grant; the same licence as Flowise; friendly to community and commercial use. Alternative: MIT. |
| DEC-013 | 2026-11-15 | Proposed (It 1 · M3) | **ASP.NET Core Identity** with local accounts, first-run admin setup and registration closed afterwards. | Secure by default even on a laptop (P2); no external identity provider needed (P7). OIDC and passkeys later. |
| DEC-014 | 2026-11-15 | Accepted | Credential secrets encrypted with **ASP.NET Core Data Protection**; never sent to the browser or exported. | Standard and cross-platform; key ring in the data directory. |
| DEC-015 | 2026-11-15 | Accepted | Iteration memory = **the index (condensed from each iteration's Outcome) + the previous iteration's Outcome**; full re-reads only on demand (`Revisit mode`). | Meets DV6 at a fraction of the tokens (P13); the owner can switch to `full`. |
| DEC-016 | 2026-11-15 | Accepted | Central package management, warnings as errors, analyzers and code style in the build, NuGet audit. | Guardrails in tooling rather than prose (P2, P13). |

## Packages
Every package added to `Directory.Packages.props` gets a row: licence of the exact version and why it's needed.

| Package | Version | Licence | Added in | Why |
|---|---|---|---|---|
