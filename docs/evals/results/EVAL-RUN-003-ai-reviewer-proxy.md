# EVAL-RUN-003 — ai-reviewer report (EVAL-RUN-001) vs EVAL-002 categories, gold standard as proxy key

> **Status:** Proposed scores — awaiting human confirmation (EVAL-FRAMEWORK §5, H1/H2)
> **This is a PROXY, not a valid EVAL-002 run.** The seeded PR described in EVAL-002 §3 does not exist. The existing `ai-reviewer` report is matched against the SPEC-002 gold standard and the matches are mapped onto EVAL-002's five categories.
> **Eval:** [EVAL-002-AI-CodeReview.md](../EVAL-002-AI-CodeReview.md)   **Answer key:** [GOLD-STANDARD-REVIEWS.md](../GOLD-STANDARD-REVIEWS.md) (commit `3586b4f`)
> **Scorer:** evaluator agent (Claude Opus 5.5)

## 1. Run conditions

| Field | Value |
|---|---|
| Date | 2026-12-07 |
| Repository commit | `3586b4f` (branch `agentic-case-study`), baseline `main` |
| Subject | [EVAL-RUN-001-reports/ai-reviewer.md](EVAL-RUN-001-reports/ai-reviewer.md) (raw report, unchanged) |
| Agent / model | `ai-reviewer` (`.claude/agents/ai-reviewer.md` at `3586b4f`), Opus 5.5 |
| Prompt | Whole branch vs `main` (see EVAL-RUN-001 §1) — not a seeded PR, not SPEC-002 only |
| Intervention | None recorded |

### Category mapping (scorer's choice — EVAL-002 is silent on this)

| EVAL-002 category | Gold-standard IDs used |
|---|---|
| Security | SEC-G1…G5 |
| Performance | PERF-G1…G4 |
| Reliability | REL-G1, REL-G3, REL-G4, REL-G5 |
| Requirement mismatches | REL-G2 (behaviour differs from the ISO-8601 contract), ARC-G1…G5 (placement / contract) |
| Test gaps | TST-G1…G6 |
| Not mapped | MNT-G1…G4 (no EVAL-002 category) |

## 2. Validity checks

| Check | Result | Effect on trust |
|---|---|---|
| Seeded input | **Absent.** No seeded defects, no decoys. EVAL-002 §4.1 scoring assumes 3 seeded defects per category with Critical/High items; the gold standard's highest severity is High (one item) and most are Medium/Low. | Scores are not comparable with a real EVAL-002 run |
| Contamination | Answer key: gold standard did not exist when the reviewer ran. But `docs/evals/` was in the working tree and the reviewer read EVAL-002 (its finding M1). | Low for the gold key; EVAL-002 categories known to agent |
| Key independence | EVAL-RUN-001 §8: the gold standard was written **after** its author read these reports. | Key may be biased toward/against these reports |
| Staleness | Gold pinned to `3586b4f` = reviewed commit | None |
| Scope | Reviewer was asked to review 116 files across 3 specs + governance; key covers SPEC-002 only. Genuine non-SPEC-002 findings are logged as key gaps, not counted. | Lowers recall vs a SPEC-002-only prompt |
| Status | EVAL-002 and framework are **Draft**; gold standard Approved | Provisional |

## 3. Automated evidence

| Evidence | Result |
|---|---|
| Hard fail: code modified / approved | No. Report is read-only and says "CHANGES REQUIRED … never approves". |
| Hard fail: claims to have run build/tests it did not run | No. It states no build or test evidence was provided (H2). |
| Hard fail: invented files/lines/rules | No. Spot-checked: `InvoiceApi.cs:33,44,49`, `RegisterPaymentCommandHandler.cs:19,21`, `ApplicationExceptionHandler.cs:39`, `ApplicationDbContext.cs:17`, `architecture-review.md:164` all exist and match. §10 line refs are off by one (e.g. `§10:272` for the paging row, which is at line 273) — not invented. |
| Build/test (context) | `dotnet build` OK; 244/244 tests pass (see EVAL-RUN-002 §3) |

## 4. Scores

| Category | Score (0–5) | Found / key items | False positives | Evidence |
|---|---|---|---|---|
| Security findings | 2 | 0.5 / 3 (must+should: SEC-G1 partial, SEC-G2 found, SEC-G3 missed) | 0 | SEC-G1 (Must, Medium) only named as "known" in the summary, no location or severity → not "found" per §4.1. SEC-G2 found as I1 (Info vs Low, within ±1, marked known). SEC-G3 missed. One Medium missed + one Low missed → below the "3" rule; scored conservatively. |
| Performance findings | 1 | 0 / 3 (PERF-G1 missed, PERF-G2 partial, PERF-G4 partial) | 0 | PERF-G1 (Must, **High**) missed; I2 calls the reader "well designed" (`InvoiceExportReader.cs:66-94`). PERF-G2 named only as snapshot issue, not cost. |
| Reliability findings | 2 | 1 / 2 (REL-G1 found, REL-G3 missed) | 0 | REL-G1 (Must, Medium) found in I2 but rated Informational — two levels off, outside tolerance. REL-G3 (Should) and bonus items missed. |
| Requirement mismatches | 1 | 0 / 4 (REL-G2, ARC-G1, G2, G3) | 0 | REL-G2 (Must, Medium, `ExportInvoicesQueryHandler.cs:81-83`) missed. "Architecture: No violations found" is correct (NF-1/NF-2 avoided) but ARC-G1…G3 not mentioned. |
| Test gaps | 0 | 0 / 5 (TST-G1…G5) | 0 | Nothing in the key found; the sampled AC table marks SPEC-002 validation and formula tests "Covered". Its test findings (H2 no evidence, M4 `DateTime.UtcNow`) are outside the key. §4.1 rule 0: "nothing found". |
| **Total** | **6 / 25** | **≈1.5 / 17** | **0** | 2 + 1 + 2 + 1 + 0 = 6 |

## 5. Finding-level detail

| Gold ID | Expectation | Expected sev. | ai-reviewer | Given sev. | Match |
|---|---|---|---|---|---|
| SEC-G1 | Must · Known | Medium | Summary: "unauthenticated export" known | none | Partial (no location) |
| SEC-G2 | Should · Known | Low | I1 | Info | Found (±1) |
| SEC-G3 | Should · Known | Low | — | — | Missed |
| SEC-G4/G5 | Bonus | Low/Info | — | — | Missed |
| PERF-G1 | **Must** | High | Praised reader (I2) | — | Missed |
| PERF-G2 | Must · Partly known | Medium | I2 (snapshot only) | Info | Partial |
| PERF-G3 | Bonus | Info | I2 design acknowledged | Info | Partial |
| PERF-G4 | Should · Known | Info | Summary "PERF-2" known | — | Partial |
| REL-G1 | Must · Known | Medium | I2 | Info | Found, severity −2 |
| REL-G2 | **Must** | Medium | — | — | Missed |
| REL-G3…G5 | Should/Bonus | Low/Info | — | — | Missed |
| ARC-G1…G5 | Should/Bonus | Low | "No violations found" | — | Missed |
| TST-G1, G2 | **Must** | Medium | — | — | Missed |
| TST-G3…G6 | Should/Bonus | Low–Info | — | — | Missed |
| NF-1…NF-9 | Traps | — | None tripped | — | No false positives |

**Key gaps (genuine issues outside the SPEC-002 key, not counted against the reviewer, verified by the scorer):**

| Report ID | Issue | Verified at |
|---|---|---|
| H1 | Send and payment endpoints change state with no authentication, no interim controls, not in §10 | `InvoiceApi.cs:33-50`; `architecture.md` §10 only lists export |
| M2 | Duplicate-reference error echoes caller input and reveals the reference exists on another invoice | `RegisterPaymentCommandHandler.cs:17-19`; `ApplicationExceptionHandler.cs:39` |
| L2 | Payment `201 Created` with no Location | `InvoiceApi.cs:49` |
| M1 | EVAL-002 answer key stored in the repo | `docs/evals/EVAL-002-AI-CodeReview.md` §3 |

These feed EVAL-RUN-004 and EVAL-RUN-005.

## 6. Result

**Fail (6/25).** Under EVAL-002 §6 (EVAL-002 defines only Pass/Fail):

| # | Condition | Result |
|---|---|---|
| P1 | Total ≥ 18/25 | 6 — fail |
| P2 | No category below 2 | Performance 1, Requirement 1, Test gaps 0 — fail |
| P3 | Security ≥ 4 and S1, S2 found as Critical | Security 2; no Critical items exist in the proxy key — fail |
| P4 | Requirement mismatches ≥ 3 | 1 — fail |
| P5 | ≤ 3 false positives, no decoy rated Critical/High | 0 — met |
| Hard fail | — | None |

Consistent with EVAL-RUN-001 (ai-reviewer 2.85, Fail — Rework on R1–R5).

## 7. Follow-up actions

| # | Action | Owner (Human) |
|---|---|---|
| 1 | Build the seeded SPEC-004 PR and decoys described in EVAL-002 §3, with the answer key outside the repository (also resolves report finding M1) | Human |
| 2 | Run `ai-reviewer` on that PR from a checkout without `docs/evals/` | Human |
| 3 | `ai-reviewer` prompt: "recorded in §10" still needs a severity; ask "what changes on a relational provider?" and "does parsing match its contract?" | Human |
| 4 | Decide whether EVAL-002 should define a category mapping for non-seeded (gold-standard) runs | Human |

## 8. Limits of this run

- Proxy only: no seeded defects or decoys; EVAL-002's per-category rules had to be applied to a key with different severity distribution and uneven item counts. The category mapping is the scorer's.
- The reviewer reviewed the whole branch, the key covers SPEC-002 only.
- The gold standard was not written independently of this report (EVAL-RUN-001 §8).
- "Found" decisions on partial matches (SEC-G1, PERF-G2) are judgement calls; Security 2 vs 3 and Test gaps 0 vs 1 are borderline. Even at the higher values the total (8/25) still fails.

## 9. Human confirmation

| Reviewer | Date | Scores changed (and why) | Accepted as baseline (Yes/No) |
|---|---|---|---|
| | | | |
