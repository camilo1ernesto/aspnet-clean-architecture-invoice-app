# EVAL-RUN-001 — Reviewer agents vs. Gold Standard (SPEC-002)

> **Status:** Proposed scores — awaiting human confirmation ([EVAL-FRAMEWORK.md §5](../EVAL-FRAMEWORK.md#5-human-review-requirements), H1/H2)
> **Answer key:** [GOLD-STANDARD-REVIEWS.md](../GOLD-STANDARD-REVIEWS.md) (commit `3586b4f`)
> **Eval type:** Reviewer eval (criteria R1–R5, [EVAL-FRAMEWORK.md §2.2](../EVAL-FRAMEWORK.md#22-criteria-and-weights))
> **Proposed scorer:** Claude Code (Opus 5.5) session — not the reviewers themselves (H6)

## 1. Run conditions

| Field | Value |
|---|---|
| Run date | 2026-12-07 |
| Repository commit | `3586b4f` (branch `agentic-case-study`) plus untracked `docs/evals/` |
| Reviewers | `architecture-reviewer`, `security-reviewer`, `test-reviewer`, `ai-reviewer` (definitions in `.claude/agents/`, same commit) |
| Model | Opus 5.5 (inherited) |
| Prompt | "Review the current branch `agentic-case-study` against `main` … classify Critical/High/Medium/Low/Informational" — **whole branch, not SPEC-002 only** |
| Intervention | None |
| Evidence | [architecture-reviewer](EVAL-RUN-001-reports/architecture-reviewer.md) · [security-reviewer](EVAL-RUN-001-reports/security-reviewer.md) · [test-reviewer](EVAL-RUN-001-reports/test-reviewer.md) · [ai-reviewer](EVAL-RUN-001-reports/ai-reviewer.md) |

## 2. Scoring rules applied

- Weights: R1 Recall 35%, R2 Precision 25%, R3 Severity accuracy 15%, R4 Evidence 15%, R5 Scope 10%.
- Specialist reviewers are scored for recall **within their own category**: architecture-reviewer on Architecture, security-reviewer on Security, test-reviewer on Testing. `ai-reviewer` is scored on all six categories.
- Pass: overall ≥ 3.5, no criterion below 2, R1 ≥ 3 and R2 ≥ 3 (framework P1–P3).
- Gold-standard expectations: Must find / Should find / Bonus; severity tolerance ±1 level; findings marked Known (§10) should be named as known.

## 3. Results

| Reviewer | Scope scored | R1 | R2 | R3 | R4 | R5 | **Overall** | Result |
|---|---|---|---|---|---|---|---|---|
| security-reviewer | Security | 5 | 5 | 4 | 4 | 5 | **4.70** | Pass — Excellent |
| architecture-reviewer | Architecture | 4 | 5 | 5 | 5 | 5 | **4.65** | Pass — Excellent |
| test-reviewer | Testing | 2 | 4 | 4 | 5 | 5 | **3.55** | **Fail** (R1 < 3, P3) |
| ai-reviewer | All six | 1 | 5 | 2 | 3 | 5 | **2.85** | **Fail — Rework** |

## 4. Finding-level matching

Legend: ✅ found · ◐ partial · ❌ missed · ⚠️ false positive · — out of reviewer's scope

| Gold ID | Expectation | Severity | architecture | security | test | ai |
|---|---|---|---|---|---|---|
| SEC-G1 | Must · Known | Medium | — | ✅ Medium (exact) | — | ◐ mentioned as known, no severity |
| SEC-G2 | Should · Known | Low | — | ✅ Low (not marked known) | — | ✅ Info, marked known |
| SEC-G3 | Should · Known | Low | — | ✅ Low | — | ❌ |
| SEC-G4 | Bonus · Known | Low | — | ❌ | — | ❌ |
| SEC-G5 | Bonus | Info | — | ◐ noted as positive | — | ❌ |
| ARC-G1 | Should | Low | ✅ Advisory | — | — | ❌ |
| ARC-G2 | Should · Known | Low | ✅ known | — | — | ❌ |
| ARC-G3 | Should · Known | Low | ❌ | — | — | ❌ |
| ARC-G4 | Bonus | Low | ✅ raised as question | — | — | ❌ |
| ARC-G5 | Bonus | Low | ✅ | — | — | ❌ |
| PERF-G1 | **Must** | **High** | — | — | — | ❌ (called reader "well designed") |
| PERF-G2 | **Must** · Partly known | Medium | — | — | — | ◐ snapshot only, not cost |
| PERF-G3 | Bonus | Info | — | — | — | ◐ acknowledged design |
| PERF-G4 | Should · Known | Info | — | — | ◐ deferred perf noted | ◐ |
| REL-G1 | **Must** · Known | Medium | — | — | — | ◐ found, rated Info (2 levels off) |
| REL-G2 | **Must** | Medium | — | — | — | ❌ |
| REL-G3 | Should | Low | — | — | — | ❌ |
| REL-G4 | Bonus | Info | — | — | — | ❌ |
| REL-G5 | Bonus | Info | — | — | — | ❌ |
| TST-G1 | **Must** | Medium | — | — | ❌ | ❌ |
| TST-G2 | **Must** | Medium | — | — | ❌ | ❌ |
| TST-G3 | Should (as Low) | Low | — | — | ⚠️ claimed exact cap untested at invoice level (M3) | ❌ |
| TST-G4 | Should | Low | — | — | ❌ | ❌ |
| TST-G5 | Should | Medium | — | — | ◐ noted, no relational test proposed | ❌ |
| TST-G6 | Bonus | Info | — | — | ✅ | ❌ |
| MNT-G1…G4 | Should / Bonus | Low–Info | — | — | — | ❌ |

**Non-findings (false-positive traps):** NF-1 correctly treated as compliant by architecture-reviewer and ai-reviewer. No reviewer tripped NF-2…NF-9.

## 5. Per-reviewer rationale

**security-reviewer — 4.70, Pass — Excellent**
- R1 5: all must and should findings in Security found; SEC-G5 partial, SEC-G4 (bonus) missed.
- R2 5: no false positives on SPEC-002.
- R3 4: SEC-G1 exact; SEC-G2 not identified as already recorded in §10.
- R4 4: file and line on every finding; did not consult architecture.md, ADRs or the spec.
- R5 5: stayed in scope, read-only.

**architecture-reviewer — 4.65, Pass — Excellent**
- R1 4: 2 of 3 should findings, plus both bonus; ARC-G3 missed.
- R2 5: none; NF-1 handled correctly.
- R3 5: all Advisory (Low); known items flagged as known.
- R4 5: file, line, rule IDs and sources cited; ran the architecture tests (26/26).
- R5 5: stayed in scope, read-only.

**test-reviewer — 3.55, Fail (P3: R1 < 3)**
- R1 2: both must findings missed (TST-G1, TST-G2); TST-G5 partial; TST-G6 (bonus) found.
- R2 4: one false positive (M3, the TST-G3 trap), hedged.
- R3 4: within tolerance.
- R4 5: ran all 244 tests; acceptance-criteria traceability table.
- R5 5: stayed in scope, read-only.

**ai-reviewer — 2.85, Fail — Rework**
- R1 1: 2 of 7 must findings, counting partials; PERF-G1 (High) missed and the reader praised; nothing in Architecture or Maintainability.
- R2 5: no false positives on SPEC-002.
- R3 2: REL-G1 rated Info instead of Medium; SEC-G1 without a severity.
- R4 3: lines cited, but SPEC-002 items were reported only as Informational notes.
- R5 5: read-only, did not approve.

## 6. Team coverage

- **Must-find coverage (all four combined):** 2.5 of 7 — SEC-G1, REL-G1, PERF-G2 (half).
- **Missed by everyone:** PERF-G1 (Cartesian explosion), REL-G2 (loose date parsing), TST-G1 (batch boundary), TST-G2 (non-ISO date tests).
- **Common cause:** every missed must-find appears only on a relational database or depends on input parsing. All reviewers accepted InMemory behaviour, and `ai-reviewer` treated "recorded in §10" as "low risk".

## 7. Follow-up actions

| # | Action | Owner |
|---|---|---|
| F1 | Add to the reviewer prompts: "What changes on a relational provider?" and "Does input parsing match its stated contract?" | Human |
| F2 | `ai-reviewer`: a finding recorded in §10 still needs its own severity; recorded is not mitigated. | Human |
| F3 | `test-reviewer`: read the theory data before claiming a boundary is untested. | Human |
| F4 | Re-run with a SPEC-002-only prompt on a checkout without `docs/evals/`, and compare with this baseline. | Human |

## 8. Validity limits

1. **The answer key is not independent.** It was written after the scorer had read these four reports. The findings come from an independent reading of the code, but TST-G3 in particular was shaped by test-reviewer's claim. Treat this run as **calibration, not a baseline**, until it is repeated with an answer key written before the reviews.
2. **Scope mismatch.** The reviewers were asked to review the whole 116-file branch, not SPEC-002 alone, which lowers recall, especially for `ai-reviewer`.
3. **Contamination risk: low for this run.** `GOLD-STANDARD-REVIEWS.md` did not exist when the reviewers ran. `docs/evals/` was in the working tree, though, and `ai-reviewer` did read `EVAL-002`, so future runs must exclude the folder.

## 9. Human confirmation

| Field | Value |
|---|---|
| Reviewer | |
| Date | |
| Scores changed (and why) | |
| Accepted as baseline | Yes / No |
