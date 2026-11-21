# Architecture

> Living document describing the current design. Items marked *(proposed)* are confirmed or revised in Iteration 1; after that, every iteration keeps this file current. Rationale lives in `docs/DECISIONS.md`.

## 1. Big picture
```mermaid
flowchart LR
  subgraph Browser["Browser · Blazor WebAssembly"]
    UI["Flowchemy.Web.Client<br/>shell · canvas · widget panel · editors"]
  end
  subgraph Host["Server · ASP.NET Core"]
    WEB["Flowchemy.Web<br/>API · Identity · composition root"]
    ENG["Flowchemy.Engine<br/>runs workflows"]
    WID["Flowchemy.Widgets<br/>built-in widgets"]
    INF["Flowchemy.Infrastructure<br/>EF Core · vault · files · LLM providers"]
  end
  CORE["Flowchemy.Core<br/>SDK: model · contracts · serialization · validation"]
  UI -->|"HTTPS JSON · SSE run events"| WEB
  UI --> CORE
  WEB --> ENG & WID & INF
  ENG & WID & INF --> CORE
  INF -->|"Ollama · OpenAI-compatible"| LLM[("LLM")]
  INF --> DATA[("SQLite · data directory")]
```
- The **browser** runs the editor. Canvas, widget panel and property editing happen locally, so dragging and linking never wait on the network.
- The **server** owns everything that needs trust: identity, storage, credentials and **execution**. LLM calls need secrets, so workflows never run in the browser.
- **Flowchemy.Core** is shared: the same model, descriptors, serializer and validation run in the browser and on the server.

## 2. Projects and dependency rules
| Project | Contains | May reference | Must not reference |
|---|---|---|---|
| `Flowchemy.Core` | workflow model, widget SDK (base class, attributes, ports, descriptors), data types, serializer, validation, service contracts, the built-in `EchoChatClient` (DEC-005) | BCL, `Microsoft.Extensions.*.Abstractions`, `Microsoft.Extensions.AI.Abstractions` | ASP.NET Core, EF Core, UI libraries, provider SDKs |
| `Flowchemy.Engine` | graph validation, ordering, execution, run events | Core | ASP.NET Core, EF Core, UI |
| `Flowchemy.Widgets` | built-in widgets, one folder per category | Core | Engine, Infrastructure, ASP.NET Core, EF Core |
| `Flowchemy.Infrastructure` | DbContext and migrations, credential vault, file store, document parsers, credential kinds, outbound guard | Core, EF Core, provider SDKs | Web, UI |
| `Flowchemy.Web` | host, endpoints, Identity, security middleware, DI composition | all of the above | n/a |
| `Flowchemy.Web.Client` | Blazor WebAssembly UI | Core, MudBlazor, canvas library | Engine, Widgets, Infrastructure |
| `tests/Flowchemy.TestKit` | widget test harness, fakes (an Echo chat client provider using Core's `EchoChatClient`, an in-memory file store), fixtures | Core, Engine | n/a |

Each project is created in the milestone that first gives it code; Iteration 1 · M1 created Core, TestKit and Core.Tests. Architecture tests in `tests/Flowchemy.Core.Tests` (`DependencyRulesTests`, DEC-018) fail when these rules are broken; each new project adds its rule there.

## 3. Concepts
| Concept | Meaning |
|---|---|
| Workspace | Owns projects, credentials and files. One per user in Iteration 1; teams later. |
| Project | Named container of workflows and files; the unit of import and export. |
| Workflow | Directed acyclic graph of widget instances and links. |
| Widget | A .NET class: ports + properties + behaviour. |
| Widget descriptor | JSON metadata generated from a widget class; the UI renders from it. |
| Port | Typed input or output (`text`, `documents`…). Links go from an output to a compatible input. |
| Data type, converter | Named payload type; a converter makes two types linkable (documents → text). |
| Property | User-configurable value with an editor hint; stored in the workflow JSON. |
| Credential | Named connection settings plus an encrypted secret; widgets reference it by name. |
| Run | One execution of a workflow; streams run events to the browser. |

## 4. Widget SDK
Built in Iteration 1 · M1; names recorded in DEC-007. Namespaces under `Flowchemy.Core`: `Widgets` (base class, attributes, ports, context, `CredentialRef`, `FileRef`, `Editors`, `WidgetPropertyBinder`, `WidgetValidator`), `Descriptors`, `Catalog`, `Data`, `Services`, `Model`, `Serialization` and `Validation`.
```csharp
public abstract class WidgetBase
{
    // Template method: required-input and property checks, logging scope, timing,
    // cancellation and error wrapping happen here once, for every widget.
    public Task ExecuteAsync(IWidgetContext context, CancellationToken cancellationToken);
    protected abstract Task ExecuteCoreAsync(IWidgetContext context, CancellationToken cancellationToken);
    public virtual IEnumerable<ValidationIssue> Validate();   // checks beyond what attributes express
}

public interface IWidgetContext
{
    T? Get<T>(Input<T> port);                          // first linked value, or default
    IReadOnlyList<T> GetAll<T>(Input<T> port);         // every linked value (Multiple = true)
    void Set<T>(Output<T> port, T value);
    void Publish<T>(T value, string? title = null);    // a result shown in the run's output panel
    IServiceProvider Services { get; }                 // IChatClientProvider, IFileStore, document parsers…
    ILogger Logger { get; }
    RunInfo Run { get; }                               // run id, workspace id, widget id
}
```
- **Declared with attributes:** `[Widget]` on the class (type id, name, category, icon, description, version); `[Input]` and `[Output]` on `Input<T>` and `Output<T>` properties; `[Property]` on settable properties. The editor is inferred from the property type (string → text, number → number, bool → toggle, enum → select, `CredentialRef` → credential picker, `FileRef` → file picker, `Dictionary<string, string>` → key/value table); `Editor =` only overrides it.
- **Descriptors:** built once per widget type by reflection and cached: ports, properties, defaults, groups. The browser receives descriptors as JSON and never loads widget assemblies, so a back-end-only widget shows up in the UI with no front-end code (P3, P4).
- **Plain objects:** widgets have parameterless constructors and get services from the context, so the serializer can create and populate them and tests can simply `new` them (DEC-007).
- **Catalog:** `services.AddFlowchemyWidgets(assembly)` scans an assembly; duplicate type ids fail at startup. Plugin folders and packages come later (ROADMAP).
- **Data types:** a port's CLR type maps to a data type id (`string` → `text`, `IReadOnlyList<Document>` → `documents`). An `IDataConverter` makes two types linkable. The compatibility table goes to the browser with the descriptors, so the canvas refuses bad links instantly.
- **Errors:** `WidgetException(message, recommendation)` for expected failures. `WidgetBase` wraps anything else in a generic error for the user; the details go to the server log only.
- **Widget classes are checked once** (attribute, type id, ports, property types, unique ids, a public parameterless constructor) and the result is cached; a broken widget fails at startup with a message naming the class and the rule.
- **Property values** move between node JSON and widgets through `WidgetPropertyBinder` (FCH3002, FCH3003); `WidgetValidator` checks required values and ranges (FCH3004, FCH3003) plus each widget's `Validate()`.
- **Service contracts used by widgets** (in Core): `IChatClientProvider` (credential → `IChatClient`), `IFileStore`, and `IDocumentParser` (Iteration 1 · M2).

## 5. Workflow model and storage
- `ProjectDocument` → `WorkflowDocument[]` → `WidgetNode[]` + `Link[]` + viewport. Property values stay as JSON in the model, so the browser can edit any widget generically.
- `ProjectSerializer.Write` produces the canonical file (2-space indent, LF, fields in format order, relaxed escaping per DEC-019); `ProjectSerializer.Read` never throws for bad input: it checks syntax, size and depth, then structure, and returns the issues (FCH1xxx, FCH2xxx) with the project when there are no errors. A source-generated JSON context keeps it trim-safe for the WebAssembly client.
- **The stored workflow is the export format.** One serializer handles database storage, export and import, so they can't drift apart. Format: `docs/WORKFLOW_FORMAT.md`.
- Saving sends the whole workflow document with its version; the server validates it and rejects stale versions (optimistic concurrency).

## 6. Execution (Flowchemy.Engine)
1. Validate the workflow: structure, types, required inputs and references, using the same validator as import.
2. Order widgets topologically; reject cycles.
3. For each widget: create it from the catalog, bind its properties, collect inputs from upstream outputs (applying converters), call `ExecuteAsync` with a per-widget timeout, keep its outputs.
4. Stream run events: `RunStarted`, `WidgetStarted`, `WidgetSucceeded` (output preview), `WidgetFailed` (message, recommendation), `ResultPublished`, `RunCompleted`.
5. Limits come from options: max widgets per run, per-widget timeout, max preview size. Iteration 1 runs one widget at a time and stops at the first failure; parallel branches come later.

## 7. Server
**API** under `/api/v1`, JSON, authenticated except `/healthz`, sign-in and first-run setup *(proposed)*:
| Area | Endpoints |
|---|---|
| Widgets | `GET /widgets` (descriptors, data types, conversions) |
| Projects | `GET/POST /projects`, `GET/PUT/DELETE /projects/{id}` |
| Workflows | `GET/PUT /projects/{id}/workflows/{workflowId}` (with version), `POST …/validate`, `POST …/runs` (SSE stream of run events) |
| Import/export | `GET /projects/{id}/export`, `POST /projects/import` (issue report, plus the new project id on success) |
| Credentials | `GET/POST /credentials`, `PUT/DELETE /credentials/{id}`, `POST /credentials/{id}/test` |
| Files | `GET/POST /projects/{id}/files`, `DELETE /projects/{id}/files/{fileId}` |
| User | `GET/PUT /me/settings` |

**Identity:** ASP.NET Core Identity with local accounts and cookie authentication. The first run asks for the admin account; self-registration is closed afterwards. The fallback authorization policy requires an authenticated user.

**Persistence:** EF Core with SQLite by default. Tables: Identity, `Workspaces`, `Projects`, `Workflows` (document JSON + version), `Credentials` (settings JSON + protected secret), `StoredFiles`, `AuditEvents`. A global query filter scopes every workspace-owned table to the current user's workspace.

**Data directory** (`Flowchemy:DataDirectory`; default `App_Data` under the content root, `/data` in Docker):
```
<data>/flowchemy.db                    SQLite database
<data>/keys/                           Data Protection key ring (protects credentials and cookies)
<data>/files/<workspaceId>/<fileId>    uploaded files under random names
```

**Credentials:** a credential kind (`ICredentialKind`) declares its fields: non-secret (base URL) and secret (API key). Chat-capable kinds also build an `IChatClient`: Echo (offline), Ollama (OllamaSharp), OpenAI-compatible (`Microsoft.Extensions.AI.OpenAI`). Secrets are encrypted with Data Protection, never returned to the browser (`hasSecret: true` only) and never exported.

**Outbound request guard:** every server-side call to a user-supplied URL is checked. Only http and https; cloud metadata addresses are always blocked; private and loopback addresses are allowed only when `Flowchemy:Network:AllowPrivateNetworks` is true (default for local installs, so Ollama works; set false for shared cloud deployments). Details in `docs/SECURITY.md`.

**Configuration** (appsettings or environment variables, e.g. `Flowchemy__DataDirectory=/data`):
| Key | Default | Purpose |
|---|---|---|
| `Flowchemy:DataDirectory` | `App_Data` | database, keys, files |
| `Flowchemy:Network:AllowPrivateNetworks` | `true` | SSRF guard for user-supplied URLs |
| `Flowchemy:Limits:ImportBytes` | 5 MB | max import size |
| `Flowchemy:Limits:UploadBytes` | 20 MB | max upload size |
| `Flowchemy:Limits:WidgetTimeoutSeconds` | 120 | per-widget timeout |
| `Flowchemy:Limits:MaxWidgetsPerRun` | 200 | run size limit |

## 8. Client (Flowchemy.Web.Client)
- **Shell (Flowise-like, own visual identity):** left navigation (Projects, Credentials, Settings), top bar, light and dark themes. Account pages are static server-rendered pages styled to match.
- **Editor:** holds the `WorkflowDocument` in memory, tracks unsaved changes, saves with the version, validates as you edit using the descriptors.
- **Canvas adapter:** the diagram library sits behind Flowchemy's own canvas component, so it can be replaced without touching the rest of the UI (library choice: DEC-004).
- **Widget panel:** opens from "+" as a floating panel or docks on the left; search; collapsible categories from the descriptors' `Category`; drag onto the canvas or click to add.
- **Node card:** header (icon, label, category colour, status badge); input ports on the left and output ports on the right, coloured by data type; basic properties inline; advanced ones under "Additional parameters".
- **UI registries** (front-end extension points): property editors by editor key, node renderers by widget type, output renderers by data type.

## 9. Extension points
| To add… | Implement and register | Core change? |
|---|---|---|
| A widget | `WidgetBase` subclass with `[Widget]`; `AddFlowchemyWidgets(assembly)` | No |
| A data type or conversion | data type + `IDataConverter` | No |
| An LLM or other provider | `ICredentialKind` (+ chat client factory) | No |
| A document format | `IDocumentParser` | No |
| A property editor (UI) | Blazor component registered under an editor key | No |
| A custom node look (UI) | node renderer for a widget type | No |
| An output viewer (UI) | output renderer for a data type | No |
| A database provider | EF Core provider + migrations project, chosen by configuration | No |
| A file-format upgrade | `IFormatMigration` or `IWidgetMigration` | No |

## 10. Hosting
- **Local:** `dotnet run --project src/Flowchemy.Web`; zero configuration; data in `App_Data`.
- **Docker:** one non-root image based on the ASP.NET Core runtime; `docker compose up`; volume at `/data`; HTTP on 8080 (TLS terminated by a reverse proxy in shared deployments). Ollama on the host is reachable at `http://host.docker.internal:11434`; the compose file maps `host-gateway` so this also works on Linux.
- **Cloud (later iterations):** the same image on Azure Container Apps or AWS ECS/App Runner; PostgreSQL; Data Protection keys in shared storage protected by Key Vault or KMS; forwarded headers; `AllowPrivateNetworks=false`.
- **Cross-platform:** paths via `Path.Join`; case-sensitive file names; LF line endings; no Windows-only APIs (analyzer CA1416 stays on).

## 11. Quality
- One test project per source project; `Flowchemy.TestKit` for shared fakes, fixtures and the widget harness.
- Architecture tests for the dependency rules; security tests for every endpoint (401 when unauthenticated, 404 across workspaces).
- `scripts/check.cs` runs build, tests and coverage gates locally. CI (GitHub Actions) builds and tests on Ubuntu, Windows and macOS, and enforces the coverage gates on Ubuntu.
