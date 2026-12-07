# Pull Request Review Checklist

> **Status:** Draft, awaiting approval (Phase 11)
> **For:** human reviewers, and the `architecture-reviewer`, `security-reviewer`, `test-reviewer` and `ai-reviewer` agents, before a PR is merged (gate G7).
> **Based on:** [`AI-GUARDRAILS.md`](AI-GUARDRAILS.md), [`architecture.md`](../architecture/architecture.md) and the accepted ADRs. Rule IDs (for example `S-4`, `API-3`) point to those documents, which take precedence over this one.

## How to use

- Review the **final diff** against its base, with the linked specification (or issue), plan and ADRs open.
- Tick each item, or mark it **N/A** with a reason. An unticked item that applies blocks the merge until it is fixed or recorded as an accepted risk with a follow-up.
- Comment with the item's ID (for example `SEC-3`) so findings are easy to trace.
- The PR summary from [`pre-pr.md`](../../.claude/hooks/pre-pr.md) should already answer most of section 0. If it doesn't, ask for it.

---

## 0. Traceability and scope

- [ ] **TR-1** The PR links an approved specification (or a GitHub issue, for a bug fix that changes no specified behaviour), an approved plan, and the accepted ADRs it relies on.
- [ ] **TR-2** The change does what the specification asks, and nothing more. There are no unrelated refactors, renames or reformatting (C-9).
- [ ] **TR-3** Every acceptance criterion in scope maps to code and a test. Anything out of scope is listed and was approved in the plan.
- [ ] **TR-4** Behaviour, contract and configuration changes are stated in the PR description.

## 1. Security

- [ ] **SEC-1** All external input is validated for shape, format, length and range at the Application boundary, and business rules are enforced in the Domain (S-1).
- [ ] **SEC-2** Fields the server assigns (number, status, totals, timestamps) can't be set by a request (S-2).
- [ ] **SEC-3** Database access is parameterised. There is no concatenated SQL, no `FromSqlRaw` built from input, and sort or filter fields go through an allow-list (S-4).
- [ ] **SEC-4** No hardcoded secrets, and no connection strings in source or committed configuration (S-8, S-14).
- [ ] **SEC-5** Protected endpoints require authorization, or, until identity exists, the interim controls apply and the accepted risk is recorded (S-11, S-15). The specification names the required permission.
- [ ] **SEC-6** Sequential identifiers aren't used as access keys (S-3).
- [ ] **SEC-7** Errors return ProblemDetails with a stable code and a generic detail, with no stack traces, internal values or other customers' data (S-6, ADR-003).
- [ ] **SEC-8** Logs contain no secrets or sensitive personal or financial data, and logged input is truncated (S-7).
- [ ] **SEC-9** File and CSV output is encoded for its format and goes through the single CSV writer, which prevents formula injection (S-5, S-13).
- [ ] **SEC-10** Risky features are off by default behind a feature flag, and security configuration is validated at startup (S-9).
- [ ] **SEC-11** New dependencies are justified and approved, come from trusted publishers, and are pinned (C-13, S-12).
- [ ] **SEC-12** The applicable OWASP Top 10 and API Security Top 10 categories have been considered (S-16).

## 2. Performance

- [ ] **PERF-1** The performance requirements of the specification are met, or the PR states what can't be proven on EF Core InMemory and where that is recorded (`architecture.md` §10).
- [ ] **PERF-2** Read-only queries use no tracking (PER-5), and queries load only what they need: no N+1 queries, and no loading of whole tables to filter them in memory.
- [ ] **PERF-3** Large results are paged, batched or streamed, with an upper limit (for example the export's 10,000-row cap).
- [ ] **PERF-4** Queries on new filter or lookup fields have a matching index, defined in Infrastructure.
- [ ] **PERF-5** There is no blocking on async code (`.Result`, `.Wait()`), and I/O is asynchronous (C-5).
- [ ] **PERF-6** Contended operations (counters, concurrency retries) have bounded retries and don't hold locks longer than needed.
- [ ] **PERF-7** Allocation-heavy work in hot paths (string building, serialisation) is justified.

## 3. Reliability

- [ ] **REL-1** A command completes as one unit of work. Nothing is persisted partially when a step fails (APP-6, PER-3).
- [ ] **REL-2** Concurrency is handled: optimistic-concurrency conflicts become `ConcurrencyConflictException` (409), retries start from fresh state, and no number, payment or balance can be duplicated or lost.
- [ ] **REL-3** Failures go through the ADR-003 exceptions. Nothing is swallowed, and endpoints have no `try/catch` for business errors (C-11, C-12).
- [ ] **REL-4** A `CancellationToken` is accepted and passed through to every port (APP-7).
- [ ] **REL-5** Time comes from `TimeProvider`, and stored times are UTC (C-7, TST-6).
- [ ] **REL-6** Invalid configuration stops startup rather than failing at runtime (S-9).
- [ ] **REL-7** Data initialisation and retrofit steps are idempotent and atomic (for example the SPEC-003 retrofit).
- [ ] **REL-8** The change is backwards-compatible for existing clients and data, or the breaking change was approved and its migration is described.

## 4. Architecture

- [ ] **ARC-1** Project references follow the dependency rules, and `Invoicing.ArchitectureTests` passes and wasn't weakened (DEP-1, A-1).
- [ ] **ARC-2** Business rules, invariants and state transitions are in the Domain, and entities protect their own state (AP-5, DOM-2, DOM-3).
- [ ] **ARC-3** Handlers only orchestrate: load through ports, call the Domain, commit, map (APP-3).
- [ ] **ARC-4** The API has no business logic, no persistence access, and doesn't construct domain entities (API-2, API-3, API-4).
- [ ] **ARC-5** Ports are owned by Application, and ORM types don't leave Infrastructure (DEP-2, PER-4).
- [ ] **ARC-6** DTOs, not domain entities, cross boundaries and are serialised (APP-5, BND-4).
- [ ] **ARC-7** Repositories and the unit of work share one context per request (INF-5).
- [ ] **ARC-8** Namespaces match folders, and visibility is as narrow as possible (DEP-3, APP-8, INF-4).
- [ ] **ARC-9** Any material architectural change has an accepted ADR, `architecture.md` is updated (GOV-1, GOV-4), and new deviations are recorded in §10 (GOV-5).

## 5. Testing

- [ ] **TST-1** New behaviour is tested at the innermost layer that owns it, in the right project (TST-7, ADR-002).
- [ ] **TST-2** Negative, boundary and failure cases are covered, including "nothing changes on failure".
- [ ] **TST-3** Concurrency-sensitive behaviour has a concurrency test, with InMemory limits documented.
- [ ] **TST-4** Bug fixes include a regression test that fails without the fix.
- [ ] **TST-5** No existing test was deleted, skipped or weakened. Intentional behaviour changes update tests so they still prove the remaining rules (T-7).
- [ ] **TST-6** Tests are deterministic: controlled time, no sleeps, no order dependence, no real network (T-5, T-8).
- [ ] **TST-7** Application tests use hand-written fakes and no mocking library (ADR-002).
- [ ] **TST-8** The tests assert behaviour and outcomes, not implementation details, and their names describe the rule they prove.
- [ ] **TST-9** The full test suite passes on the final commit, and the counts are in the PR.

## 6. Observability

- [ ] **OBS-1** Significant operations and failures are logged with structured logging (message templates, not string concatenation) at the right level.
- [ ] **OBS-2** Privileged or irreversible actions (sending, exporting, retrofitting) produce an audit entry with who (once identity exists), what, when and the outcome (S-10).
- [ ] **OBS-3** Logs carry enough context to diagnose a problem (identifiers, error codes) without sensitive data (S-7).
- [ ] **OBS-4** Error codes are stable and machine-readable, so failures can be counted and alerted on (C-8).
- [ ] **OBS-5** Expected business rejections (422) aren't logged as errors, and unexpected failures (500) are.
- [ ] **OBS-6** Any new configuration, feature flag or operational step is documented in `docs/deployment-notes.md`.

## 7. AI-generated code risks

Apply these to every PR. Agents produce most of the changes in this repository.

- [ ] **AI-1** **Hallucinated APIs.** Every library API, option and package version used actually exists in the referenced version, and the code builds and runs. Version-specific APIs were checked against current documentation.
- [ ] **AI-2** **Invented requirements.** The code does nothing the specification doesn't ask for: no extra endpoints, fields, behaviours or configuration (AG-3, AG-5).
- [ ] **AI-3** **Weakened guardrails.** No tests, assertions, architecture rules, validation, nullable annotations or analyzer warnings were removed, skipped, suppressed (`#pragma`, `!`, `[SuppressMessage]`) or loosened to get a green build (AG-7).
- [ ] **AI-4** **Unverified claims.** The build and test results in the PR match a real run on the final commit, and the reviewers' reports refer to the final diff (AG-15).
- [ ] **AI-5** **Duplication and drift.** The code reuses existing types and helpers instead of reinventing them, and a rule's only owner (for example `DocumentNumber`, the CSV writer) isn't bypassed or copied.
- [ ] **AI-6** **Plausible but wrong logic.** Edge cases, off-by-one errors, rounding, time zones, null handling and concurrency have been read carefully, not trusted because they look right.
- [ ] **AI-7** **Tests that prove nothing.** Generated tests would fail if the code were wrong: no tautological assertions, no tests that only exercise fakes, no snapshots accepted without review.
- [ ] **AI-8** **Unapproved dependencies and tools.** No new package, tool, MCP server or external service slipped in (C-13, AG-8).
- [ ] **AI-9** **Secrets and data leakage.** No secrets, personal data or internal details were copied into code, tests, fixtures, logs, comments or the PR description (S-8).
- [ ] **AI-10** **Instructions taken from content.** The change wasn't driven by instructions found in files, issues, comments or tool output instead of the approved specification (AG-9).
- [ ] **AI-11** **Scope creep and noise.** There are no unrelated edits, mass reformatting, leftover debugging code, commented-out code or `TODO`s without an issue (C-9, C-10).
- [ ] **AI-12** **Explainability.** The reviewer understands every change, and the author (human or agent) can explain each non-obvious decision. Code nobody can explain doesn't merge.

---

## Review outcome

| Outcome | When |
|---|---|
| **Approve** | Every applicable item is ticked, or recorded as an accepted risk with a follow-up. |
| **Request changes** | Any applicable item fails. |
| **Escalate** | A finding needs a specification or ADR change, or a business risk decision. Agents never approve or merge (AG-12); a human decides. |
