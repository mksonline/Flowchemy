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
- ASP.NET Core Identity (DEC-013). Passwords at least 12 characters (length over composition rules); lockout after 5 failures for 15 minutes.
- First-run setup (`/setup`) creates the admin account, its workspace and an Echo credential, and exists only while there are no accounts: every page redirects there until then, and it answers 404 afterwards (DEC-025). Self-registration doesn't exist.
- Sign-in shows one message for an unknown email and a wrong password. The return address must be a local path without control characters (`LocalUrl`), so the page can't redirect elsewhere. Emails and passwords are limited to 256 characters.
- Cookie `Flowchemy.Auth`: HttpOnly, Secure in every environment (Flowchemy serves only HTTPS, DEC-027), SameSite=Strict, sliding expiry of 8 hours. The antiforgery cookie is Secure too.
- Antiforgery on every state-changing request: forms carry Blazor's form token; the WebAssembly client sends the page's token in the `X-XSRF-TOKEN` header, which an endpoint filter checks on every request except GET and HEAD under `/api/v1` and on sign-out (DEC-024).
- Fallback authorization policy = authenticated user. Anonymous on purpose: `/healthz`, the account pages (setup, sign-in, lockout, access denied) and static assets (the WebAssembly app holds no secrets). API requests without a session get 401, not a redirect.
- Workspace isolation through EF Core global query filters on the workspace claim; another workspace's id returns 404; integration tests per endpoint.
- Passkeys and two-factor sign-in: roadmap.

### Input and output
- Size limits (`Flowchemy:Limits`): import 5 MB, upload 20 MB, other JSON bodies 1 MB; JSON max depth 64; strongly typed binding only, with no polymorphic deserialization unless the types are allowlisted. The browser reads the upload rules from `GET /api/v1/limits`, so the server's configuration is the only place they're set.
- Uploads: per-parser extension allowlist (`.md`, `.txt`); not empty; the file name is cut to its last segment, whichever separator the browser used, and names with control characters are refused; stored under random names in `<data>/files/<workspaceId>/`, outside the web root. They aren't served back yet; a download endpoint will serve them as attachments.
- Output: Razor encoding everywhere; never `MarkupString` for user, document or LLM content; Markdown rendering (when added) goes through an HTML sanitizer.
- Errors: ProblemDetails with a correlation id; no stack traces or internal messages outside Development.

### Browser hardening
- HTTPS in every environment (owner decision Q9, DEC-027): plain HTTP only redirects to HTTPS. Locally the .NET development certificate serves https://localhost:7080 (`dotnet dev-certs https --trust` once per machine); Docker (M6) creates a self-signed certificate in `/data` unless one is supplied; shared installs use a trusted certificate or a TLS proxy. HSTS outside Development only: on `localhost` the browser would apply it to every local app. Behind a TLS-terminating proxy, forwarded headers must come from known proxies only; that configuration arrives with Docker in M6, and until then the rate limiter sees the proxy's address.
- Every response, including errors and static files, carries (`SecurityHeadersMiddleware`): `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=()` and the CSP below.
- CSP (final, spike S2): `default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; font-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`. WebAssembly needs `'wasm-unsafe-eval'`; MudBlazor needs inline styles. Scripts need no hash or nonce: Blazor's inline `<ImportMap />` is left out, and the UI uses the system font stack instead of web fonts (DEC-026). Every script comes from the app itself: Blazor, MudBlazor and Flowchemy's keyboard module `js/shortcuts.js` (DEC-035). A test checks the policy.
- Secret fields in forms say `autocomplete="new-password"`, so the browser never fills the Flowchemy password into, say, an API key field.

### Secrets
- Credential secrets are encrypted with Data Protection (purpose `Flowchemy.Credentials.v1`); the key ring lives in `<data>/keys`. The API returns `hasSecret`, never a value; a secret left empty in an edit keeps its saved value, and the browser never receives one.
- The key ring isn't encrypted at rest (Flowchemy uses no OS-specific key protection): protect the data folder or volume. Shared or cloud deployments protect the keys with a certificate or Key Vault/KMS.
- No secrets in committed configuration: use environment variables, or user-secrets in development.
- Logging uses message templates and ids. Never log credential values, cookies, tokens, prompts or document contents; log sizes and ids instead.

### Outbound requests (SSRF)
One `HttpClient` pipeline for user-supplied URLs:
- http and https only; no redirects to blocked targets; timeouts.
- The IP is checked when the connection is made (`SocketsHttpHandler.ConnectCallback`), which defeats DNS rebinding.
- Always blocked: link-local and cloud metadata addresses (169.254.0.0/16, fd00:ec2::254, metadata host names).
- Private and loopback ranges are blocked unless `Flowchemy:Network:AllowPrivateNetworks` is true (the local default, so Ollama works).

### Rate limiting and audit
- ASP.NET Core rate limiter, a fixed window per client address: `Flowchemy:Limits:SensitiveRequestsPerMinute` (20) per policy for sign-in, setup and credential tests; the import and runs policies are registered for M5. Rejections get 429.
- `AuditEvents`: setup, sign-in success and failure, lockout, credential create/update/delete and project deletion; imports join in M5. No secrets; subjects (such as a sign-in email) are cut to 256 characters.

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
- Where they live: `tests/Flowchemy.Web.Tests` runs the real server in memory (`WebApplicationFactory`, Production environment over HTTPS, a temporary data folder, no private networks) for the endpoint, account, header, HTTPS (also in Development), antiforgery, rate-limit, upload and secret tests; `tests/Flowchemy.Infrastructure.Tests` covers the SSRF guard, the vault and workspace isolation in the database.
- `/audit` (security reviewer) before closing every iteration.
