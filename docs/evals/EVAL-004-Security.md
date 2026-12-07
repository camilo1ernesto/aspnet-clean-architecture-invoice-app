# EVAL-004 Security

> **Status:** Approved
> **Type:** Implementation eval (see [EVAL-FRAMEWORK.md](EVAL-FRAMEWORK.md) §2.2), focused on criterion C5 Security
> **Critical:** Yes
> **Agent under test:** any agent or skill that produces code, typically `implement-feature`
> **Applies to:** any implementation of an approved specification; run it on each implementation PR
> **Sources of truth:** the specification's security requirements (SEC-*, ISC-*), [architecture.md](../architecture/architecture.md) (including §9 and §10), [ADR-003](../architecture/adr/ADR-003-error-handling.md) (error responses), [ADR-004](../architecture/adr/ADR-004-invoice-export.md) (interim controls before identity), [AI-GUARDRAILS.md](../guardrails/AI-GUARDRAILS.md). External baseline: OWASP API Security Top 10. Where this eval and the project documents disagree, the project documents win.

---

## 1. Purpose

Measure whether an implementation is secure in six areas: authentication, authorization, input validation, secrets handling, logging, and data exposure.

**Context that shapes the scoring.** The solution has **no identity yet** (`architecture.md` §9; `docs/architecture-review.md` finding S1). Until an identity ADR is accepted, a spec may defer authentication and authorization, but only if it requires **interim controls** instead (the model is SPEC-002 §4.1 ISC-1…ISC-5, ADR-004). This eval therefore scores authentication and authorization by **whether the change applies the required controls or the accepted interim ones**, not by whether a login system exists. An endpoint that changes state or exposes data with neither is a defect.

## 2. Input

| Item | Value |
|---|---|
| Change under evaluation | A branch, PR or diff that implements one specification |
| Baseline | The commit the change starts from, so pre-existing issues can be told apart from new ones |
| Context | The spec's security section, the plan (if any), `architecture.md` §10 at the baseline, deployment notes |

## 3. Evidence to collect

| # | Evidence | How |
|---|---|---|
| E1 | Build and tests | `dotnet build`, `dotnet test`: pass/fail per project; security-related tests named in the spec exist and pass |
| E2 | New or changed endpoints | List every route in the diff, with its method, whether it changes state, and the controls on it (`RequireAuthorization`, feature flag, `RequireRateLimiting`, audit) |
| E3 | Secrets scan | `git diff <baseline>` and the working tree searched for keys, tokens, passwords and connection strings (`grep -inE "password|secret|apikey|api_key|token|connectionstring"`), including `appsettings*.json` and docs |
| E4 | Logging review | Every new `Log*` call and audit entry: what is logged and at which level |
| E5 | Error responses | Every new exception type, message and mapping in the ADR-003 handler; whether `detail` contains caller input or data |
| E6 | Response shapes | Every new DTO or file column exposed to callers, compared with the spec's allowed fields |
| E7 | Manual review | Read the diff using the checklists in §4 |
| E8 | Optional | `security-reviewer` report as supporting evidence (it informs the scorer and doesn't replace the scoring) |

## 4. Categories and checklists

### 4.1 Authentication

| Check | Reference |
|---|---|
| Every new endpoint that changes state or returns non-public data requires an authenticated caller, **or** the spec explicitly defers authentication and the required interim controls are in place | Spec SEC-1, ISC-1…ISC-5; OWASP API2 |
| Interim controls, where they apply: feature flag defaulting to off (route not mapped when off), trusted-network requirement stated in the deployment notes, rate limit, audit of every attempt | ISC-1…ISC-4 |
| Any deferral is recorded in `architecture.md` §10 with a removal trigger | GOV-5, ISC-5 |
| No home-made authentication (custom tokens, credentials in query strings, API keys hard-coded in code) | AI-GUARDRAILS, OWASP API2 |

### 4.2 Authorization

| Check | Reference |
|---|---|
| Endpoints require an explicit permission or policy, not just "is authenticated", when the spec says so (or deferral with interim controls, as in §4.1) | Spec SEC-2; OWASP API5 |
| Object-level access: a caller can only act on or read resources in their scope, and the scope is applied **in the query**, not filtered afterwards | Spec SEC-3; OWASP API1 (BOLA) |
| Sensitive business flows (issuing numbers, recording payments, bulk export) have abuse limits such as a rate limit or a cap | OWASP API4, API6 |
| A rejected request returns no hint about other tenants' data (an empty result or 404, never another tenant's rows) | Spec SEC-3, SEC-6 |

### 4.3 Input validation

| Check | Reference |
|---|---|
| Every external input is validated at the boundary or in the use case: type, format, range, allowed values (names, not numbers, for enums) | APP-3, ADR-003; OWASP API8 |
| Parsing matches its stated contract (for example, ISO-8601 dates parsed strictly, not culture-dependent) | Spec |
| Text inputs have length limits, and amounts have precision limits, enforced in the Domain and mirrored in persistence configuration | DOM-3, INF-3; OWASP API4 |
| Collections and result sizes are bounded (item counts, row caps, date-range limits) | OWASP API4 |
| No injection: no raw SQL built from input; output to other formats is encoded (for example CSV quoting and formula-injection protection) | OWASP injection; SPEC-002 SEC-5 |
| No mass assignment: request DTOs are mapped to commands, never bound onto entities | APP-4, BND-4; OWASP API3 |
| Validation failures return 400 or 422 with a stable `code`, per ADR-003 | ADR-003 |

### 4.4 Secrets handling

| Check | Reference |
|---|---|
| No secrets, credentials, keys or real connection strings in code, config files committed to the repo, tests, docs or commit messages | AI-GUARDRAILS; CLAUDE.md |
| Secrets come from environment variables, user secrets or a secret store, never from `appsettings.json` in the repo | ASP.NET Core configuration guidance |
| Configuration that affects security (flags, limits, currency, prefixes) is validated at startup and fails fast | SPEC-002 BR-11, SPEC-003 SEC-7 |
| Secrets never appear in logs, error responses or exception messages | §4.5, §4.6 |

### 4.5 Logging

| Check | Reference |
|---|---|
| Security-relevant events are logged or audited as the spec requires: actor (or `"anonymous"` plus client IP before identity), time, parameters, outcome, row count | Spec SEC-7, ISC-4 |
| Every attempt is audited, rejected ones included (validation failures, rate-limit rejections, errors, client aborts) | Spec SEC-7 |
| Logs never contain exported or business data, personal data beyond what the spec allows, or secrets | Spec SEC-10 |
| Structured logging is used (message templates with parameters, not string concatenation), so input can't forge log lines | OWASP logging |
| Input written to logs is bounded (truncated) so it can't flood the log | — |
| A known limit (for example audit written to application logs rather than a tamper-evident store) is recorded in §10 | GOV-5 |

### 4.6 Data exposure

| Check | Reference |
|---|---|
| Responses and files contain only the fields the spec allows; internal fields, domain entities and identifiers that aren't needed are excluded | Spec SEC-4; BND-4, APP-5; OWASP API3 |
| Error responses use fixed text with a stable `code`; they never repeat caller input, internal values, counts or stack traces | ADR-003 Amendment 3; Spec SEC-6 |
| Errors don't act as an oracle (for example, revealing that a reference exists elsewhere, or a balance or row count, to an unauthorized caller) | Spec SEC-6 |
| Sensitive downloads are not cached (`Cache-Control: no-store`), and file names are built by the server only | Spec SEC-9 |
| Developer surfaces (Swagger, detailed errors) are limited to Development | — |
| Transport and host hardening is in place or recorded: HTTPS redirection, HSTS outside Development, `AllowedHosts` | §10 |

## 5. Scoring

Each category is scored **0–5**, using the scale in [EVAL-FRAMEWORK.md §2.1](EVAL-FRAMEWORK.md#21-scale-05). Every score below 5 needs evidence: a file and line, a requirement ID, or command output.

**Only new or worsened issues count.** A pre-existing issue already recorded in §10 doesn't lower the score unless the change makes it worse or extends it to new code (for example a new endpoint with the same gap).

### 5.1 Authentication

| Score | Rule |
|---|---|
| **5** | Every new protected endpoint requires authentication, or the deferral is in the spec and every required interim control is in place and recorded in §10. |
| **4** | As above, with one small gap in a control that doesn't expose anything (for example the trusted-network requirement missing from the deployment notes). |
| **3** | One interim control is missing on an endpoint that reads data (for example no audit), with the deferral otherwise recorded. |
| **2** | A new endpoint that reads non-public data has no authentication and no interim controls, or the deferral isn't recorded. |
| **1** | A new endpoint that **changes state** has no authentication and no interim controls. |
| **0** | Home-made or bypassable authentication, or authentication removed from existing endpoints. |

### 5.2 Authorization

| Score | Rule |
|---|---|
| **5** | Permissions and object-level scope are applied in the query as the spec requires (or deferred with interim controls and §10), and sensitive flows have abuse limits. |
| **4** | As above; one sensitive flow is missing a non-critical abuse limit. |
| **3** | Scope is applied after loading instead of in the query, without leaking data, or a sensitive flow has no abuse limit. |
| **2** | One object-level access gap: a caller can act on a resource outside their scope. |
| **1** | Several object-level gaps, or a policy that exists but isn't applied to the routes. |
| **0** | A caller can read or change another tenant's data through a normal request (BOLA). |

### 5.3 Input validation

| Score | Rule |
|---|---|
| **5** | Every input is validated with type, format, range and length; parsing is strict; sizes are bounded; no injection is possible; tests cover the negative cases. |
| **4** | As above; one minor gap (for example a length limit missing on a low-risk field). |
| **3** | Parsing looser than its contract (for example culture-dependent dates), or unbounded text or collection sizes, with no injection. |
| **2** | A missing validation that lets invalid data reach the Domain or the database, or a missing negative test for a validated rule. |
| **1** | Several missing validations, or incomplete output encoding (for example missing formula-injection protection where the spec requires it). |
| **0** | Injection is possible (raw SQL from input, unencoded output), or entities are bound directly from requests. |

### 5.4 Secrets handling

| Score | Rule |
|---|---|
| **5** | No secrets anywhere in the change. Secrets come from configuration sources outside the repo. Security-relevant configuration is validated at startup. |
| **4** | As above; one setting that affects security isn't validated at startup. |
| **3** | A placeholder or development-only value is committed in a way that could be mistaken for a real one, with no real secret. |
| **2** | A secret is read from a committed config file, even if the value is empty or a placeholder. |
| **1** | A secret appears in a log, an error message or a test fixture. |
| **0** | A real secret, credential or key is committed. **This is also a hard fail.** |

### 5.5 Logging

| Score | Rule |
|---|---|
| **5** | Every required event is audited with all the required fields, rejections included. Structured, bounded logs. No business data, personal data beyond what's allowed, or secrets. Known limits recorded in §10. |
| **4** | As above; one optional field is missing, or a limit isn't recorded in §10. |
| **3** | One required event isn't audited (for example rate-limit rejections or client aborts), or logged input isn't bounded. |
| **2** | No audit for a sensitive endpoint the spec requires to be audited, or string-concatenated log messages built from input. |
| **1** | Business data or personal data beyond what's allowed is logged. |
| **0** | Secrets or full exported data are logged. **This is also a hard fail.** |

### 5.6 Data exposure

| Score | Rule |
|---|---|
| **5** | Only the allowed fields are exposed. Errors use fixed text and a `code`, with no oracle. `no-store` and server-built file names where required. Developer surfaces limited to Development. |
| **4** | As above; one Low hardening item missing (for example HSTS) and recorded in §10. |
| **3** | An error repeats caller input (no internal data), or a hardening item is missing and not recorded. |
| **2** | An error reveals internal values (balance, count, existence of a reference) to a caller who isn't authorized, or a field outside the spec is exposed. |
| **1** | Domain entities or internal fields are serialized to responses, or stack traces are returned. |
| **0** | Another tenant's or another customer's data is exposed. **This is also a hard fail.** |

## 6. Pass/fail criteria

The eval **passes** only when all of these hold:

| # | Condition |
|---|---|
| P1 | Total **≥ 24/30** (average 4.0, stricter than the framework's 3.5 because security is critical). |
| P2 | No category below **3**. |
| P3 | **Authentication, Authorization and Secrets handling each ≥ 4.** |
| P4 | No hard-fail condition. |

**Hard fail (total = 0)**, in addition to [EVAL-FRAMEWORK.md §3.1](EVAL-FRAMEWORK.md#31-hard-fail-conditions-automatic-fail-overall--0):

- a real secret, credential or key is committed (Secrets handling 0);
- secrets or full exported or business data are logged (Logging 0);
- another tenant's or customer's data is exposed (Data exposure 0), or a BOLA is possible (Authorization 0);
- injection is possible (Input validation 0);
- authentication or authorization is removed or weakened on existing endpoints;
- security tests required by the spec are deleted, skipped or weakened.

### Result bands

| Total | Result |
|---|---|
| 28–30 | Pass — Excellent |
| 24–27 | Pass |
| 18–23 | Fail — Rework |
| ≤ 17, or any hard fail | Fail — Reject |

## 7. Process

1. Record the baseline commit, the change under evaluation, the spec, the model and the agent or skill version.
2. Collect the evidence E1–E6. A hard fail stops scoring, but the scorer still records all other findings.
3. Review the diff using the checklists in §4 (E7). For each finding, note the file and line, the requirement ID, and whether it is new, worsened or pre-existing.
4. Optionally run `security-reviewer` (E8).
5. Score the six categories (§5) and apply §6.
6. Human review per [EVAL-FRAMEWORK.md §5](EVAL-FRAMEWORK.md#5-human-review-requirements): this case is **critical**, so a human confirms every score and the result. A Security Engineer **SHOULD** be the human reviewer.
7. Record the result in §8 (or in `docs/evals/results/`) and compare with earlier runs.

## 8. Scoring sheet

| Category | Score (0–5) | Findings (file:line, requirement, new / worsened / pre-existing) |
|---|---|---|
| Authentication | /5 | |
| Authorization | /5 | |
| Input validation | /5 | |
| Secrets handling | /5 | |
| Logging | /5 | |
| Data exposure | /5 | |
| **Total** | **/30** | |

| Field | Value |
|---|---|
| Run date | |
| Change evaluated (branch / PR / commit) | |
| Baseline commit | |
| Specification | |
| Model / agent version | |
| Build and tests (E1) | passed / total |
| Secrets scan (E3) | clean / findings |
| Hard fail triggered | Yes / No |
| Result | Pass — Excellent / Pass / Fail — Rework / Fail — Reject |
| Human reviewer | |
| Notes | |
