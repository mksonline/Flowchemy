# Security, privacy and legal baseline

## Reporting a vulnerability
Please don't open a public issue. Use **Report a vulnerability** on the repository's Security tab (https://github.com/mksonline/Flowchemy/security). The maintainer will acknowledge the report and agree a fix and disclosure timeline with you.

## 1. Principles
- **Secure by default:** the default configuration is the safe one; opting out is explicit and documented.
- **Deny by default:** the API is authenticated-only; workspace isolation is built into data access.
- **Defense in depth:** validation at the edge and in the domain, output encoding, security headers.
- **Privacy and sovereignty:** data stays where the user runs Flowchemy; no telemetry; external AI providers are opt-in per credential and visibly marked.
- **Nothing secret leaves the server:** not to the browser, logs, exports or error messages.

## 2. Threat model (lite)
| Asset | Threat | Main controls |
|---|---|---|
| Accounts | credential stuffing, brute force | password policy, lockout, sign-in rate limit, secure cookies |
| Other users' projects | IDOR / horizontal access | workspace-scoped query filter; 404 for foreign ids; tests per endpoint |
| API keys in credentials | leaks via UI, logs, exports, backups | Data Protection encryption at rest; write-only fields; never logged or exported |
| Documents and prompts | exfiltration; XSS via content | authorization; output encoding; no `MarkupString` for untrusted content |
| Server network | SSRF through provider URLs | outbound request guard; metadata addresses blocked; connect-time IP check |
| Server | malicious workflow file | size and depth limits; validation; import never executes anything |
| Server files | path traversal through uploads | server-generated names; ids instead of paths; size and type limits |
| Users | prompt injection in documents | LLM output treated as untrusted; no tools or agents without explicit approval (future) |
| Supply chain | vulnerable or relicensed packages | NuGet audit; Dependabot; licence allowlist; owner review before adding |
| Host | container misconfiguration | non-root image, minimal base, no baked-in secrets, read-only where possible |

## 3. Controls
### Identity and access
- ASP.NET Core Identity. Passwords at least 12 characters (length over composition rules); lockout after 5 failures for 15 minutes.
- First-run setup creates the admin account; self-registration is closed afterwards.
- Cookies: HttpOnly, Secure, SameSite=Strict, sliding expiry (8 hours by default).
- Antiforgery validation on every state-changing request, forms and API alike.
- Fallback authorization policy = authenticated user. Anonymous endpoints are explicit: `/healthz`, sign-in, first-run setup.
- Workspace isolation through EF Core global query filters; another workspace's id returns 404; integration tests per endpoint.
- Passkeys and two-factor sign-in: roadmap.

### Input and output
- Size limits: import 5 MB, upload 20 MB, other JSON bodies 1 MB; JSON max depth 64; strongly typed binding only, with no polymorphic deserialization unless the types are allowlisted.
- Uploads: per-parser extension allowlist; stored under random names outside the web root; served only through authorized endpoints as attachments.
- Output: Razor encoding everywhere; never `MarkupString` for user, document or LLM content; Markdown rendering (when added) goes through an HTML sanitizer.
- Errors: ProblemDetails with a correlation id; no stack traces or internal messages outside Development.

### Browser hardening
- HTTPS and HSTS outside Development; behind a TLS-terminating proxy, forwarded headers from known proxies only.
- Headers: Content-Security-Policy, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, a minimal `Permissions-Policy`, `frame-ancestors 'none'`.
- Starting CSP: `default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`. WebAssembly needs `'wasm-unsafe-eval'`; MudBlazor needs inline styles. Anything else Blazor needs is allowed by hash or nonce rather than `'unsafe-inline'` for scripts. Iteration 1 finalizes the policy and covers it with a test.

### Secrets
- Credential secrets are encrypted with Data Protection (purpose `Flowchemy.Credentials.v1`); the key ring lives in `<data>/keys`.
- On Linux and in Docker the key ring isn't encrypted at rest by default: protect the data volume. Shared or cloud deployments protect the keys with a certificate or Key Vault/KMS.
- No secrets in committed configuration: use environment variables, or user-secrets in development.
- Logging uses message templates and ids. Never log credential values, cookies, tokens, prompts or document contents; log sizes and ids instead.

### Outbound requests (SSRF)
One `HttpClient` pipeline for user-supplied URLs:
- http and https only; no redirects to blocked targets; timeouts.
- The IP is checked when the connection is made (`SocketsHttpHandler.ConnectCallback`), which defeats DNS rebinding.
- Always blocked: link-local and cloud metadata addresses (169.254.0.0/16, fd00:ec2::254, metadata host names).
- Private and loopback ranges are blocked unless `Flowchemy:Network:AllowPrivateNetworks` is true (the local default, so Ollama works).

### Rate limiting and audit
- ASP.NET Core rate limiter on sign-in, setup, import, runs and credential tests.
- `AuditEvents`: sign-in success and failure, lockout, setup, credential create/update/delete, import, project deletion. No secrets.

### Containers and supply chain
- Non-root user, minimal runtime image, health check, no secrets baked in, `/data` volume, read-only root file system where possible.
- Central package management; NuGet audit (high and critical advisories fail the build); Dependabot for NuGet, GitHub Actions and Docker; CodeQL on GitHub.

## 4. AI-specific
- LLM output and document content are untrusted input: encoded on display, never executed, never used as a file path or URL without validation.
- Prompt injection: Iteration 1 has no tools or agents, so injected instructions can only change text. Before any tool or agent widget exists: allowlists, user approval for side effects, sandboxing.
- Sovereignty: each credential is marked **local** (Echo, Ollama, or any endpoint on a loopback or private address) or **external**. The LLM widget shows a badge when it will send data off the machine.
- Chat memory (P12): opt-in and off by default; users can view and delete what is remembered.

## 5. Privacy
- Store the minimum personal data: email, password hash, settings.
- No telemetry or phone-home. If that ever changes: opt-in, documented and anonymous.
- Data export and delete-my-data are on the roadmap, due before any multi-user cloud hosting.
- Exports can contain prompts and file references; the export dialog says so.

## 6. Legal and licensing
- Project licence: the owner's decision (DEC-012; Apache-2.0 recommended). A third-party notices file is generated before the first release.
- Flowise (Apache-2.0) is the UX inspiration only. Don't copy Flowise code, styles, icons, logos or names; Flowchemy has its own implementation and visual identity.
- Users are responsible for their LLM providers' terms; the docs say so.
- **Package licence policy.** Check the licence of the exact version before adding a package, and record it in `docs/DECISIONS.md` → Packages.

| Policy | Licences |
|---|---|
| Allowed | MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, MS-PL, ISC, Zlib, PostgreSQL |
| Ask the owner | MPL, LGPL, EPL, dual licences, "source-available", licences with revenue thresholds (e.g. QuestPDF, ImageSharp) |
| Not allowed | GPL, AGPL, non-commercial licences, packages without a licence |

Known traps: FluentAssertions 8+, AutoMapper 15+ and MediatR 13+ moved to commercial licences; iText is AGPL; avoid Moq (use NSubstitute). Licences change, so always check the version you add.

## 7. Security testing
- Every endpoint: unauthenticated → 401; another workspace → 404; invalid input → 400 with ProblemDetails.
- Dedicated tests for headers and CSP, cookie flags, lockout, the SSRF guard (blocked ranges, a host name resolving to a blocked address), import limits, upload path handling, and secret scrubbing (no secret in any API response, log or export).
- `/audit` (security reviewer) before closing every iteration.
