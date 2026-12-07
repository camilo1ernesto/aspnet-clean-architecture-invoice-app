# Deployment notes

## Invoice export (SPEC-002, ADR-004)

The export ships **before authentication**. Anyone who can reach an environment where it is enabled can download all invoices.

- **Feature flag.** `Features:InvoiceExport` defaults to `false`. When it is off, `GET /invoices/export` is not mapped and returns `404`.
- **Trusted networks only (ISC-2).** Set the flag to `true` only where the API is reachable from a trusted network: an internal network, a VPN, or behind an authenticating gateway. No automated test can check this; it depends on how the environment is deployed.
- **Currency.** `Export:Currency` must be a 3-letter ISO 4217 code, for example `EUR`. If it is missing or invalid, the app does not start.
- **Rate limit.** `Export:RateLimitPerMinute` (default `5`) limits export requests per client IP. **Forwarded headers are not supported yet**: behind a reverse proxy, all clients share the proxy's limit and the audit records the proxy's IP. Don't enable the flag behind a proxy until trusted-proxy support is added (ADR-004 Amendment 1). Don't work around it by trusting `X-Forwarded-For` from any source, which lets clients spoof their IP.
- **Audit.** Each export attempt is logged under the category `Invoicing.Audit.InvoiceExport`, with the actor, client IP, parameters (truncated to 512 characters), the number of rows actually written, and the outcome (`success`, an `export.*` code, `rate_limited`, `error` or `aborted`). A successful export is logged after the file has been sent. Keep these logs as the audit trail until a durable audit store exists.
