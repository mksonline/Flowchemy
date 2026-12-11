# Roadmap

Candidate work grouped by theme. `/iteration-new` pulls items from here and marks them "→ Iteration N". The order is a suggestion; the owner decides.

## Suggested for Iteration 2
- Document formats: PDF (PdfPig, Apache-2.0) and Word (DocumentFormat.OpenXml, MIT) parsers. Proves "new format = new parser, no widget change".
- Canvas productivity: undo/redo, copy/paste, multi-select, duplicate, auto-layout, minimap.
- Streaming LLM responses into the output panel.
- Templates gallery: starter workflows (hello world, summarize a document) importable in one click. → Iteration 1 (Marketplace, R1.42)
- Dynamic ports, e.g. one input per prompt-template variable. Ports that follow a property arrive with Run Tool → Iteration 1 (R1.37); per-variable ports stay here.

## Outputs (the "desired outputs" goal)
- Markdown/HTML report output with a sanitized preview.
- Word document output (DocumentFormat.OpenXml).
- PowerPoint presentation output (DocumentFormat.OpenXml).
- Table output: CSV and Excel (ClosedXML or OpenXml) with a grid preview.
- Charts inside outputs.

## Analysis engine
- Tabular data loader (CSV, Excel) and filter, aggregate and join widgets.
- Read-only SQL query widget with parameterized queries.
- Structured extraction: LLM → JSON schema → table.

## AI
- Embeddings and a local vector store; retrieval (RAG) chains.
- A chat interface for a workflow, with opt-in memory (P12): view and delete memories.
- Agents and tools, only with allowlists, approvals and sandboxing (`SECURITY.md` §4).
- More providers through `ICredentialKind`: Azure OpenAI (Entra ID), Anthropic, Google, AWS Bedrock.

## From the owner's screenshots → Iteration 1 (Q11, R1.36–R1.42)
Assistants, Tools, Variables, API Keys, Document Stores, Executions, the Marketplace and Save as template are defined and planned in Iteration 1 (M6–M8). What stays here:
- Sharing templates between installs through an online marketplace.
- The workflow's `</>` panel: calling a workflow from outside, which needs the public API (see Platform).
- Agents that pick tools by themselves (see AI).

## Platform
- Community widget packages: load widget assemblies from NuGet packages or a plugins folder (admin-installed, signed). Guard plugin code first: widget constructors, property setters, `Validate()` and data converters, so a faulty plugin can't break an import or a run (DEC-020).
- PostgreSQL provider; cloud deployment guides (Azure Container Apps, AWS ECS/App Runner); shared Data Protection key storage.
- Re-runs (run history itself → Iteration 1, Executions); parallel branches; scheduling; running a workflow through the API with an API key.
- Teams: multi-user workspaces, roles and invitations; passkeys and two-factor sign-in; OIDC.
- Codes by text message (owner decision Q17): verify the phone number in Profile and offer it next to email for password codes; it needs an SMS provider and the owner's choice of one.
- Export bundles that include uploaded files (`.flowchemy.zip`).
- Data export and delete-my-data.
- Observability: OpenTelemetry traces and metrics, with a local exporter by default.
- Documentation site generated from XML comments (DocFX).
- Internationalization; accessibility audit.
- MCP: expose workflows as MCP tools; an MCP client widget.
