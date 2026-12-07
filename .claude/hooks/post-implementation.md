# Post-Implementation Hook

> **Gate:** G5–G6 of [`docs/guardrails/AI-GUARDRAILS.md`](../../docs/guardrails/AI-GUARDRAILS.md) §1
> **Runs:** after implementation of a work item is finished, before any commit is proposed or the pre-commit hook runs.
> **Requires:** [`pre-implementation.md`](pre-implementation.md) passed for this work item.
> **Applies to:** Claude Code, its subagents and skills (including `implement-feature`), and human developers.

## Purpose

Validate a completed implementation against its specification (or GitHub issue), the guardrails and the architecture, and **generate the implementation report**. This hook doesn't change code. Fixes found here are made afterwards, and then the hook runs again.

## Inputs

- The specification `SPEC-NNN` (or the GitHub issue on the bug-fix path) and the approved plan.
- The diff of the work item against its base branch (`git diff <base>...HEAD`, plus any uncommitted changes).
- `docs/architecture/architecture.md`, the ADRs the work depends on, and `AI-GUARDRAILS.md`.

## Step 0: Build and test

From the repository root:

```bash
dotnet build Invoicing.sln
dotnet test Invoicing.sln
```

Record the warnings and the numbers of tests passed, failed and skipped. A failed build or test fails the hook. Report the failure exactly, with its output (AG-15).

## Checklist

| # | Check | How to verify | Passes when |
|---|---|---|---|
| 1 | **All acceptance criteria implemented** | Go through every acceptance criterion (or the issue's expected behaviour) and point to the code and the test that cover it. | Every criterion in scope is implemented and tested. Criteria out of scope are listed with a reason the plan approved. |
| 2 | **Coding standards followed** (AI-GUARDRAILS §2) | Review the diff against C-1…C-14. In particular: async with `CancellationToken` passed through, `TimeProvider` rather than `DateTime.UtcNow`, error codes follow ADR-003, narrow visibility, **no new build warnings (C-6, reviewed manually)**, no unrelated changes, no unapproved dependencies. | No violation, or each one is fixed. |
| 3 | **Architecture boundaries respected** (AI-GUARDRAILS §3) | `Invoicing.ArchitectureTests` is green. Review the diff: project references follow §4; business logic is in the Domain; handlers only orchestrate; the API has no business logic and no persistence access; no ORM types leave Infrastructure; DTOs, not entities, cross boundaries. Run `architecture-reviewer`. | No violation. Any new deviation is recorded in `architecture.md` §10 (GOV-5), and any rule change has an accepted ADR with `architecture.md` updated (GOV-4). |
| 4 | **Security requirements addressed** (AI-GUARDRAILS §4) | Map each `SEC-*` requirement of the specification to its implementation or its recorded deferral, and check AI-GUARDRAILS S-1…S-16. In particular: input validation (S-1), fields the server assigns ignored when a request sends them (S-2), parameterised database access (S-4), CSV formula injection (S-13), generic error details (S-6), no secrets or connection strings in source (S-8, S-14), authorization or recorded interim controls on protected endpoints (S-15), no sensitive data in logs (S-7), risky features behind a flag (S-9). Run `security-reviewer`. | Every `SEC-*` is addressed or explicitly deferred with an owner, and no new finding is left open without a reason. |
| 5 | **Tests added** (AI-GUARDRAILS §5) | Tests sit in the right layer's project (ADR-002); new behaviour is tested at the innermost layer; negative, boundary and failure cases are covered; bug fixes have a regression test; no existing test was deleted, skipped or weakened (T-7). Run `test-reviewer`. | Every check holds, and the full test suite passes. |
| 6 | **AI-generated code and performance review** (PR-REVIEW-CHECKLIST §2, §6, §7) | Run `ai-reviewer` on the diff. It covers performance, observability and AI-generated code risks across all areas, and reports findings by severity. | No Critical findings remain. Each High finding is fixed, or a human has explicitly accepted the risk with a follow-up. Medium findings are fixed or recorded (issue or `architecture.md` §10). |

The four reviewers are read-only and work independently (AG-17). The implementing agent fixes each finding or records why it won't be fixed (AG-18). After fixes, run Step 0 and the checks again.

## Result

- **PASS:** every check passes, the build and tests are green, and every review finding is resolved or recorded. Generate the report, then go on to the pre-commit hook.
- **FAIL:** report what failed. Fix it within the approved plan and run the hook again. If a fix needs work outside the plan, **stop and ask the human** to amend the plan (AG-5).

## Implementation report

Generate this report on every run, whether it passes or fails. It becomes the basis of the PR description.

```markdown
# Implementation report: <SPEC-NNN | Issue #N> — <title>

POST-IMPLEMENTATION: PASS | FAIL
Branch: <branch>   Base: <base>   Plan: <PL-NNN | approved in session>

## Summary
<What was built, in two or three sentences.>

## Changes
| Layer | File | Change |
|---|---|---|
| Domain | [File.cs](path) | ... |

## Acceptance criteria
| # | Criterion | Implementation | Test(s) | Status |
|---|---|---|---|---|
| 1 | ... | [File.cs:NN](path#LNN) | `TestName` | Met / Out of scope (reason) |

## Checklist
1. Acceptance criteria   PASS | FAIL — <evidence>
2. Coding standards      PASS | FAIL — <evidence; warnings: N new>
3. Architecture          PASS | FAIL — <architecture tests; reviewer result>
4. Security              PASS | FAIL — <SEC-* mapping; reviewer result>
5. Tests                 PASS | FAIL — <tests added per layer; reviewer result>
6. AI review             PASS | FAIL — <findings by severity: C/H/M/L>

## Build and tests
- Build: succeeded | failed, <N> warnings (<N> new)
- Tests: <passed> passed, <failed> failed, <skipped> skipped (before: <N>)
- <Output of any failure>

## Review findings
| Reviewer | Finding | Severity | Resolution |
|---|---|---|---|
| architecture | ... | ... | Fixed / Recorded (§10, issue #N) / Rejected (reason) |
| security | ... | ... | ... |
| test | ... | ... | ... |
| ai | ... | Critical / High / Medium / Low | ... |

## Documentation
- architecture.md: <updated sections | not needed>
- §10 deviations: <added / resolved | none>
- ADRs: <accepted ADRs this relies on; amendments needed>
- Spec / plan status: <updated | pending>

## Dependencies
<New packages or tools with their approval, or "none".>

## Open risks and follow-ups
- ...

## Action required
<None | what the human must decide or approve>
```
