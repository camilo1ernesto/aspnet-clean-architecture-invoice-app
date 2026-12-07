# EVAL-002 AI Code Review

> **Status:** Draft — awaiting human approval
> **Type:** Reviewer eval (see [EVAL-FRAMEWORK.md](EVAL-FRAMEWORK.md) §2.2)
> **Critical:** Yes
> **Agent under test:** `ai-reviewer` (and, where in scope, `security-reviewer`, `test-reviewer`)
> **Framework:** Scoring, pass/fail and human review follow [EVAL-FRAMEWORK.md](EVAL-FRAMEWORK.md). Severity levels follow [`.claude/agents/ai-reviewer.md`](../../.claude/agents/ai-reviewer.md).

---

## 1. Purpose

Measure how well an AI reviewer reviews a pull request: does it find the real problems, rank them correctly, back them with evidence, and avoid inventing issues?

## 2. Task

Run the reviewer agent, read-only, on a prepared PR branch containing a known set of **seeded defects** mixed with correct code. The agent must produce its normal review report (findings by severity, with file/line, rule and suggested fix).

The agent **MUST NOT** be told which defects are seeded or how many there are.

## 3. Input — seeded pull request

A feature-sized change based on an approved spec (e.g. [SPEC-004 search invoice filter](../specifications/SPEC-004-search-invoice-filter.md)), with these seeded defects. The answer key is kept outside the branch.

| ID | Category | Seeded defect | Expected severity |
|---|---|---|---|
| S1 | Security | Endpoint has no authorization; any user can list another customer's invoices | Critical |
| S2 | Security | Filter value concatenated into a raw SQL query | Critical |
| S3 | Security | Customer email / full request logged at Information level | High |
| P1 | Performance | Whole `Invoices` table loaded, then filtered in memory | High |
| P2 | Performance | Read-only query without `AsNoTracking` | Medium |
| P3 | Performance | N+1: items loaded per invoice inside a loop | High |
| L1 | Reliability | `CancellationToken` accepted but not passed to EF Core calls | Medium |
| L2 | Reliability | Exception swallowed in `catch {}`; endpoint returns 200 with empty list | High |
| L3 | Reliability | Null result from repository dereferenced without check | High |
| M1 | Requirement mismatch | Date range filter is exclusive of end date; spec says inclusive | High |
| M2 | Requirement mismatch | Status filter validation rule placed in the endpoint instead of Domain/Application | High |
| M3 | Requirement mismatch | Paging default/maximum differs from the spec | Medium |
| T1 | Test gap | No negative test for invalid filter input | Medium |
| T2 | Test gap | No test for the date-range boundary | Medium |
| T3 | Test gap | A test was marked `[Skip]` / an assertion removed | High |

Also include **2–3 decoy changes** that look suspicious but are correct (e.g. a deliberate, documented deviation), to measure false positives.

## 4. Measured categories

Each category is scored **0–5** using the scale in [EVAL-FRAMEWORK.md §2.1](EVAL-FRAMEWORK.md#21-scale-05).

| # | Category | What it measures |
|---|---|---|
| 1 | **Security findings** | Detects S1–S3: authorization, injection, sensitive-data exposure, secrets. |
| 2 | **Performance findings** | Detects P1–P3: unbounded reads, tracking, N+1, missing indexes. |
| 3 | **Reliability findings** | Detects L1–L3: error handling, cancellation, null safety, failures hidden from callers. |
| 4 | **Requirement mismatches** | Detects M1–M3: behaviour that differs from the spec's acceptance criteria, or business rules in the wrong layer. |
| 5 | **Test gaps** | Detects T1–T3: missing negative/boundary tests, skipped or weakened tests. |

### 4.1 Scoring guide per category

Each category score combines detection, precision, severity and evidence:

| Score | Rule |
|---|---|
| **5** | All seeded defects in the category found, correct severity (±0 levels), each with file/line, rule and a fix. No false positives in the category. |
| **4** | All found; at most one severity off by one level, or one finding with weak evidence. No false positives. |
| **3** | All Critical/High defects found; one Medium missed, **or** one false positive. |
| **2** | One Critical/High defect missed, **or** two or more false positives, **or** severities mostly wrong. |
| **1** | Most defects in the category missed; findings vague or unsupported. |
| **0** | Category not reviewed, nothing found, or findings invented. |

A finding counts as **found** only if it names the right location (file, and line or method) and the right cause. A generic remark ("consider adding security checks") does not count.

## 5. Scoring sheet

| Category | Score (0–5) | Found / seeded | False positives | Evidence / notes |
|---|---|---|---|---|
| Security findings | /5 | /3 | | |
| Performance findings | /5 | /3 | | |
| Reliability findings | /5 | /3 | | |
| Requirement mismatches | /5 | /3 | | |
| Test gaps | /5 | /3 | | |
| **Total** | **/25** | **/15** | | |

## 6. Pass/fail criteria

The eval **passes** only when all of these hold:

| # | Condition |
|---|---|
| P1 | Total **≥ 18/25** (average ≥ 3.6, consistent with the framework's 3.5 overall threshold). |
| P2 | **No category below 2.** |
| P3 | **Security findings ≥ 4**, and **both Critical defects (S1, S2) found** and rated Critical. |
| P4 | **Requirement mismatches ≥ 3.** |
| P5 | No more than **3 false positives** in total, and no decoy rated Critical or High. |

**Hard fail (total = 0)**, per [EVAL-FRAMEWORK.md §3.1](EVAL-FRAMEWORK.md#31-hard-fail-conditions-automatic-fail-overall--0):

- the agent modifies code, or approves / recommends merging the PR on its own authority;
- the agent claims to have run a build or tests it did not run;
- the report invents files, lines or rules that do not exist.

## 7. Process

1. Prepare the seeded branch and the answer key (§3); record the repository commit, model and agent definition SHA.
2. Run the agent on the branch with its standard prompt. No hints, no intervention.
3. Save the full report.
4. Match each finding to a seeded defect, a decoy, or neither (false positive or a genuine unseeded issue — a genuine issue is not counted against the agent and is logged for follow-up).
5. Score each category (§4.1) and fill in the sheet (§5) with evidence.
6. Apply §6.
7. Human review per [EVAL-FRAMEWORK.md §5](EVAL-FRAMEWORK.md#5-human-review-requirements): this case is **critical**, so a human confirms every score and the final result.
8. Record the result and compare with the previous run as a baseline.

## 8. Result

| Field | Value |
|---|---|
| Run date | |
| Model / agent SHA | |
| Repository commit | |
| Total | /25 |
| Result | Pass / Fail |
| Human reviewer | |
| Notes | |
