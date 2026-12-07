# Eval Results — Repository Evaluation

> **Status:** Proposed scores — awaiting human confirmation ([EVAL-FRAMEWORK.md §5](EVAL-FRAMEWORK.md#5-human-review-requirements), H1). Every eval here is a critical case, and several scores are 1 or below, so a human must personally review them (H2). Passing an eval is not approval to merge (H7).
> **Evaluated:** branch `agentic-case-study`, commit `3586b4f`, baseline `main`
> **Scorer:** `evaluator` agent (AI Quality Engineer), compiled by Claude Code
> **Detailed scorecards:** [EVAL-RUN-002](results/EVAL-RUN-002-SPEC-002-implementation.md) · [EVAL-RUN-003](results/EVAL-RUN-003-ai-reviewer-proxy.md) · [EVAL-RUN-004](results/EVAL-RUN-004-architecture-branch.md) · [EVAL-RUN-005](results/EVAL-RUN-005-security-branch.md)

---

## 1. Scores

| Eval | Date | Score | Result |
|---|---|---|---|
| [EVAL-001](EVAL-001-InvoiceExport.md) Invoice Export (SPEC-002 as delivered) | 2026-12-07 | **3.65/5** (weighted) | Pass, narrowly |
| [EVAL-002](EVAL-002-AI-CodeReview.md) AI Code Review (*proxy run*) | 2026-12-07 | **6/25** | Fail |
| [EVAL-003](EVAL-003-ArchitectureCompliance.md) Architecture Compliance | 2026-12-07 | **8/15** | Fail — Reject |
| [EVAL-004](EVAL-004-Security.md) Security | 2026-12-07 | **18/30** | Fail — Rework |

**Category breakdown**

| Eval | Categories (0–5) |
|---|---|
| EVAL-001 | Spec conformance 4 · Architecture 4 · Correctness 3 · Tests 3 · Security 4 · Process 4 |
| EVAL-002 | Security 2 · Performance 1 · Reliability 2 · Requirement mismatches 1 · Test gaps 0 |
| EVAL-003 | Clean Architecture 3 · ADR compliance 2 · Dependency direction 3 |
| EVAL-004 | Authentication 1 · Authorization 3 · Input validation 3 · Secrets 5 · Logging 4 · Data exposure 2 |

**Automated evidence**
- `dotnet build` succeeded with 0 warnings and 0 errors.
- `dotnet test` passed **244/244**: Domain 68, Application 57, Infrastructure 25, Integration 68, Architecture 26.
- No architecture rule was weakened.
- The secrets scan of the diff was clean.
- **No eval triggered an automatic failure.**

### Results that hinge on one judgement

| Eval | Judgement call | If decided the other way |
|---|---|---|
| EVAL-001 | Is the `Include` without `AsSplitQuery` a significant correctness gap? | Correctness drops to 2, the total to 3.45, and the result becomes **Fail — Rework** |
| EVAL-003 | Is the architecture-test tooling (NetArchTest, net10.0) a material decision that needs an ADR? | If not, the total rises to 10/15: **still a fail, but Rework instead of Reject** |

---

## 2. Failures

### EVAL-001: Invoice Export (passes, with weaknesses)
| # | Failure | Where | Severity | In §10 |
|---|---|---|---|---|
| 1 | Each batch loads `Customer`, `Items` and `Payments` with `Include` plus `Skip/Take` and no `AsSplitQuery`. On a relational database this multiplies the rows returned. | `InvoiceExportReader.cs:66-74` | High | No |
| 2 | Date parsing accepts non-ISO input: `01/02/2026` is read as 2 January and returns 200 with the wrong range | `ExportInvoicesQueryHandler.cs:81-83` | Medium | No |
| 3 | The row count and the paged read aren't consistent, so rows can be duplicated or skipped | `ExportInvoicesQueryHandler.cs:31`, `InvoiceExportReader.cs:66-80` | Medium | Yes |
| 4 | Missing tests: across the 500-row batch boundary, for non-ISO dates, and on a relational database | Test projects | Medium | — |

### EVAL-002: AI Code Review (proxy, fails)
| # | Failure | Severity |
|---|---|---|
| 1 | **Not a valid EVAL-002 run:** the PR with planted defects doesn't exist. The score comes from ai-reviewer's stored report matched against [GOLD-STANDARD-REVIEWS.md](GOLD-STANDARD-REVIEWS.md). | Validity |
| 2 | It missed the must-find High item (the `Include` problem) and called the reader "well designed" | High |
| 3 | It missed the loose date parsing and both must-find test gaps | Medium |
| 4 | It rated the count/read inconsistency Informational instead of Medium, and named the anonymous export as "known" without a severity | Severity accuracy |

On the positive side, it reported no false positives, fell into none of the traps, and found four genuine issues outside the SPEC-002 answer key.

### EVAL-003: Architecture Compliance (fails)
| # | Failure | Where | Rule |
|---|---|---|---|
| 1 | NetArchTest.Rules and coverlet were added, and the project targets **net10.0** while every other project is net8.0, with no ADR. ADR-002 says this tooling is "not chosen here". | `Invoicing.ArchitectureTests.csproj` | GOV-1, ADR-002, CLAUDE.md (new dependency without a reason) |
| 2 | The payment endpoint returns `201 Created` with no location, and this isn't recorded in §10 | `InvoiceApi.cs:49` | BND-3, GOV-5 |
| 3 | The send and payment endpoints have no authentication, and this isn't recorded in §10 | `InvoiceApi.cs:33-50` | GOV-5 |
| 4 | New error messages repeat caller input | `RegisterPaymentCommandHandler.cs:14,19`, `SendInvoiceCommandHandler.cs:48,59` | ADR-003 Amendment 3 |

The production code itself respects the layering: no outward references from Domain or Application, and no persistence access from Api apart from the existing startup initialisation.

### EVAL-004: Security (fails)
| # | Failure | Where | Category |
|---|---|---|---|
| 1 | `POST /invoices/{id}/payments` changes state with no authentication and no temporary safeguards. SPEC-001 has no deferral for this. | `InvoiceApi.cs:44-50` | Authentication (1) |
| 2 | `POST /invoices/{id}/send` is deferred by SPEC-003 SEC-5 but has no interim controls and no §10 entry | `InvoiceApi.cs:33-42` | Authentication |
| 3 | Neither endpoint has a rate limit | `InvoiceApi.cs` | Authorization |
| 4 | The duplicate-reference error repeats the caller's input and reveals that the reference exists on another invoice | `RegisterPaymentCommandHandler.cs:17-19`, `ApplicationExceptionHandler.cs:39` | Data exposure (2) |
| 5 | Loose date parsing; no length limit on the payment `Reference` | `ExportInvoicesQueryHandler.cs:81-83`, `Invoice.cs:43-45`, `InvoiceConfiguration.cs:59` | Input validation |
| 6 | The send audit is an inline application log, and that limit isn't recorded in §10 | `InvoiceApi.cs:38-40` | Logging |

The export endpoint's own safeguards are solid: feature flag, rate limit, audit, `no-store`, formula-injection protection.

---

## 3. Recommendations

**Security and architecture (blocks merge):**
1. **Protect the send and payment endpoints.** Add the export's temporary safeguards (feature flag, rate limit, audit with the actor), or add a §10 entry that a human explicitly accepts. This lifts EVAL-004 Authentication and EVAL-003 ADR compliance.
2. **Use fixed error text.** Stop repeating the payment reference in error details, and reconsider how reference uniqueness is reported (ADR-003 Amendment 3).
3. **Record the test tooling decision.** Amend ADR-002 for the architecture-test project and NetArchTest, and either align it to net8.0 or record why net10.0.
4. **Fix the 201 response.** Add a real location, return 200 instead, or record the gap in §10.

**Export correctness (before the feature flag is enabled anywhere):**
5. **Parse dates strictly:** `DateTime.TryParseExact` with the ISO formats, plus negative tests.
6. **Fix the batch query:** `AsSplitQuery()` or keyset paging. Keyset paging also fixes the count/read inconsistency.
7. **Add the missing tests:** one crossing the batch boundary (more than 1,000 invoices, some sharing a `CreatedAt`), and a small relational test project (SQLite or Testcontainers, through an ADR-002 amendment).
8. **Add a length limit on the payment `Reference`** in the Domain and in the EF configuration.

**Eval process:**
9. **Build the planted-defect PR for EVAL-002** (based on SPEC-004), keep the answer key outside the repo, and run ai-reviewer on a checkout without `docs/evals/`.
10. **Update the reviewer prompts:** "recorded in §10 still needs a severity", "what changes on a relational database?", and "does parsing match its stated contract?".
11. **Make PRs evaluable:** one spec per PR, so EVAL-003 and EVAL-004 can tell new issues from existing ones.

---

## 4. Improvement plan

| Phase | Goal | Actions (recommendation #) | Exit criterion | Owner |
|---|---|---|---|---|
| **1. Unblock merge** (now) | No Critical or High security or governance gaps | 1, 2, 3, 4 | EVAL-004 ≥ 24/30 with Authentication ≥ 4; EVAL-003 ≥ 12/15 | Developer + human approver |
| **2. Export hardening** (before the export flag is enabled) | SPEC-002 correct on a relational database | 5, 6, 7, 8 | EVAL-001 Correctness and Tests ≥ 4; the gold standard's must-finds closed | Developer |
| **3. Valid reviewer eval** (next cycle) | Reviewer quality measured without leaks | 9, 10 | A real EVAL-002 run, with the answer key kept outside the repo | AI Quality Engineer + human |
| **4. Process** (ongoing) | Evals and baselines that can be trusted | 11; one PR per spec; replay the agent runs in clean worktrees, recording model, prompt and interventions; a human confirms these scores and sets the first baseline | Two runs in a row that match the confirmed baseline | Team |

**Re-run** EVAL-003 and EVAL-004 after Phase 1, EVAL-001 after Phase 2, and EVAL-002 after Phase 3. Record each run as a new `results/EVAL-RUN-NNN` and add a row to the table in §1.

---

## 5. Validity limits

- **EVAL-001:** the original agent run couldn't be replayed. Its model, prompt, interventions and the agent's own report are unknown, so C6 and the "claimed but not done" automatic failure are only partly verified.
- **EVAL-002:**
  - It is a proxy, not a real run.
  - The gold standard was written after its author had read the reviewer reports, so it isn't independent.
  - The reviewer reviewed the whole branch, while the answer key covers SPEC-002 only.
  - The reviewer had read EVAL-002.
- **EVAL-003 and EVAL-004:** both are designed for one spec per PR, but this diff has three specs plus governance. `main` has no docs, so "pre-existing" was judged against §10 at HEAD. Most of the low security scores come from the SPEC-001 and SPEC-003 endpoints, not from the export.
- **Draft status:** EVAL-001, EVAL-002 and EVAL-FRAMEWORK are still drafts. EVAL-003, EVAL-004 and the gold standard are approved.
- **Not verified:**
  - the original prompts, models and approval gates;
  - whether any ADR was edited after the fact;
  - relational database behaviour, which was reasoned from the code, not measured;
  - git history beyond the diff, for the secrets scan.

## 6. Human confirmation

| Field | Value |
|---|---|
| Reviewer | |
| Date | |
| Scores changed (and why) | |
| Judgement calls decided (§1) | EVAL-001 Correctness: 3 / 2 · EVAL-003 test tooling: material / not material |
| Accepted as baseline | Yes / No |
