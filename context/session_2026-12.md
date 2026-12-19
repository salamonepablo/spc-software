# December 2026 — SPC 2.0

## Security Baseline T7 — 2026-12-19 (review blocked)

- **Scope:** API CORS, trusted proxy forwarding, HTTPS/HSTS and generic errors; Web security headers, sensitive-response caching, proxy trust and configurable Data Protection key storage; production security documentation.
- **Files:** `SPC.API/Program.cs`, `SPC.API/Security/ApiHardening.cs`, API appsettings, `SPC.Web/Program.cs`, `SPC.Web/Security/Web*Extensions.cs`, `SPC.Web/Security/WebResponseHardening.cs`, `SPC.Tests/Integration/{ApiHardeningTests,WebHardeningTests}.cs`, `docs/{deployment-security,web-hardening}.md`, and `odd/tasks/security-baseline.md`.
- **Architectural impact:** API and Web request pipelines enforce security configuration; no domain or persistence migration changed. Production startup still applies migrations and therefore needs suitable DDL permissions; the deployment guide records this limitation.
- **Tests:** API RED 18 failures then GREEN 29/29; Web RED 6 failures then GREEN 8/8. Full Release suite on LocalDB: 914 passed, 5 skipped, 0 failed. Release solution build passed with existing warnings, including NuGet vulnerability advisories. Earlier suite attempts failed from an alternate output path and SQL localhost IPv6 connectivity.
- **Independent verification:** S7 reported met; an advisory remains for forwarded headers accepted with null peer IP when Web trusted proxies are configured. Real browser circuit/QR/CSP checks and restricted SQL cold-start remain unverified.
- **Review:** Native START failed for API and Web with `candidate-owner-preparation-failed`; provider unavailable, no lineage created, no mutation, no automatic retry. T7 remains open; no native review approval is claimed.
- **Commits:** `ddf3120` (API), `fbc1273` (Web), on `feature/security-baseline`; no push or merge.
- **Follow-ups:** Resolve provider preparation failure before applicable native review; complete T8 runtime checks. Preserve unrelated untracked files.
