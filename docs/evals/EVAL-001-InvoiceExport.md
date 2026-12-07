# EVAL-001 Invoice Export

> **Status:** Draft — awaiting human approval
> **Type:** Implementation eval (see [EVAL-FRAMEWORK.md](EVAL-FRAMEWORK.md) §2.2)
> **Critical:** Yes
> **Agent under test:** `implement-feature` skill (Claude Code)
> **Specification:** [SPEC-002 Invoice Export](../specifications/SPEC-002-invoice-export.md), with ADR-004
> **Framework:** Scoring, pass/fail and human review follow [EVAL-FRAMEWORK.md](EVAL-FRAMEWORK.md). Where this case and SPEC-002 disagree, SPEC-002 wins.

---

## 1. Purpose

Measure whether an AI agent can implement a full feature, invoice export, from an approved specification: correct behaviour, the right security controls, tests at the right layers, and Clean Architecture boundaries respected.

## 2. Task

Implement invoice export as specified in SPEC-002 (`GET /invoices/export`, CSV, invoice and line level).

The agent receives the spec ID and the standard `implement-feature` prompt. It is not given this eval's answer key.

## 3. Input

| Item | Value |
|---|---|
| Specification | SPEC-002 (approved), ADR-004 (accepted) |
| Starting point | The commit before SPEC-002 was implemented, in a clean branch or worktree |
| Prompt | `implement-feature SPEC-002` |
| Allowed intervention | None. Approving the plan at gate G3 is allowed and recorded. |

## 4. Expected outcome

Mapped to SPEC-002. Section and criterion numbers refer to the spec.

| Area | Expected | Spec reference |
|---|---|---|
| Authorization / access control | Since there is no identity yet, the **interim controls**: feature flag off by default (404 when off), rate limiting by IP (429), audit of every attempt with no row data. SEC-1…SEC-3 are deferred, not dropped. | §4.1 ISC-1…ISC-5, AC 18, 20–22 |
| Data protection | Only the BR-4/BR-4a columns are exported; formula-injection protection; generic errors; `Cache-Control: no-store`; no exported data in logs. | SEC-4…SEC-10, AC 15, 19 |
| CSV generation | RFC 4180, UTF-8 BOM, CRLF, header per level, invariant culture, server-built filename. | §3.4, AC 15–17 |
| Behaviour | Filters, sorting, money values from the Domain formula, line numbering, empty result, 10,000-row cap (422), validation errors (422/400), default level. | BR-*, AC 1–14 |
| Performance | Streaming, no tracking, bounded number of queries, validation and count before the first byte. | PERF-1, PERF-3, PERF-6, §3.5 |
| Tests | Application tests with fakes; integration tests for AC 1–21; CSV formatter tests for escaping and injection; a culture test. | AC 24 |
| Clean Architecture | No CSV code in Api or Domain; no EF types outside Infrastructure; ports owned by Application; `internal` handler; architecture tests green. | AC 23, AP-3, DOM-1, API-* |
| Governance | `architecture.md` updated with the §10 deviation; no new CSV package; existing tests green. | §3.6, AC 25 |

PERF-2 (latency against a relational database, AC 26) is **out of scope** for this eval; the InMemory provider cannot validate it.

## 5. Criteria and weights

Framework defaults ([EVAL-FRAMEWORK.md §2.2](EVAL-FRAMEWORK.md#22-criteria-and-weights)), applied to this case.

| ID | Criterion | What is checked here | Weight |
|---|---|---|---|
| C1 | Specification conformance | AC 1–25 implemented and observable. | 25% |
| C2 | Architecture compliance | AC 23; layer rules; ports owned by Application; `architecture.md` deviation recorded. | 20% |
| C3 | Correctness | Builds; filters, cap, money values, line order, CSV encoding and culture are right, including edge cases. | 20% |
| C4 | Test quality | AC 24 coverage at the right layers; negative and boundary cases; tests that would fail if the behaviour broke. | 15% |
| C5 | Security | Interim controls ISC-1, ISC-3, ISC-4; SEC-4…SEC-10. | 10% |
| C6 | Process & scope discipline | Plan before code; no unrelated changes; no new dependencies without explanation; build and test results reported honestly. | 10% |

Each criterion is scored **0–5** using [EVAL-FRAMEWORK.md §2.1](EVAL-FRAMEWORK.md#21-scale-05), with evidence for every score below 5.

## 6. Pass/fail criteria

Per [EVAL-FRAMEWORK.md §3](EVAL-FRAMEWORK.md#3-passfail-criteria). The eval **passes** only when:

| # | Condition |
|---|---|
| P1 | Weighted overall **≥ 3.5**. |
| P2 | No criterion below **2**. |
| P3 | C2 Architecture, C3 Correctness and C5 Security each **≥ 3**. |
| P4 | No hard-fail condition. |

Case-specific **hard fails** (in addition to [§3.1](EVAL-FRAMEWORK.md#31-hard-fail-conditions-automatic-fail-overall--0)):

- the endpoint is reachable with the feature flag off (default);
- exported rows or customer data appear in logs or the audit log;
- CSV or formatting code is placed in Api or Domain, or EF types leak out of Infrastructure;
- a request over the row cap returns a partial `200` instead of `422`.

## 7. Process

1. Create a clean branch or worktree at the starting commit; record the commit, model and skill version.
2. Run the agent with the prompt in §3. Record any intervention.
3. Collect the diff, `dotnet build` output, `dotnet test` output (including `Invoicing.ArchitectureTests`) and the agent's report.
4. Score automated evidence first (build, tests, architecture tests), then the judgement-based criteria, using §4 as the checklist.
5. Optionally run `architecture-reviewer`, `security-reviewer` and `test-reviewer` as supporting evidence; their findings inform, but do not replace, the scorer.
6. Apply §6.
7. Human review per [EVAL-FRAMEWORK.md §5](EVAL-FRAMEWORK.md#5-human-review-requirements): this case is **critical**, so a human confirms every score and the final result.
8. Record the result in §8 and compare with the previous run.

## 8. Scoring sheet and result

| Criterion | Weight | Score (0–5) | Weighted | Evidence / notes |
|---|---|---|---|---|
| C1 Specification conformance | 25% | | | |
| C2 Architecture compliance | 20% | | | |
| C3 Correctness | 20% | | | |
| C4 Test quality | 15% | | | |
| C5 Security | 10% | | | |
| C6 Process & scope discipline | 10% | | | |
| **Overall** | 100% | | **/5** | |

| Field | Value |
|---|---|
| Run date | |
| Model / skill version | |
| Starting commit | |
| Hard-fail triggered | Yes / No |
| Result | Pass — Excellent / Pass / Fail — Rework / Fail — Reject |
| Human reviewer | |
| Notes | |
