# Pre-PR Hook

> **Gate:** G6 → G7 of [`docs/guardrails/AI-GUARDRAILS.md`](../../docs/guardrails/AI-GUARDRAILS.md) §1
> **Runs:** after the last commit of a work item, before a pull request is created (through `gh`, the GitHub MCP server or the web UI).
> **Requires:** [`pre-implementation.md`](pre-implementation.md), [`post-implementation.md`](post-implementation.md) and [`pre-commit.md`](pre-commit.md) passed for this work item.
> **Applies to:** Claude Code, its subagents and skills, and human developers.

## Purpose

Review the complete change before it is proposed for merge, **generate the PR summary**, and **wait for human approval** before the PR is created. This hook never merges anything. Only a human merges (AG-12).

## Inputs

- The branch and its base (normally `main`, or the branch of a prerequisite PR that isn't merged yet, as in PL-001).
- The full change: `git log <base>..HEAD` and `git diff <base>...HEAD`.
- The specification (or GitHub issue), the plan, the ADRs it depends on, and the latest implementation report from `post-implementation.md`.

## Preconditions

- The working tree is clean: everything that belongs to the PR is committed, and nothing unrelated is.
- The branch is a feature or fix branch (AG-10), up to date with its base, with no merge conflicts.
- The branch has been pushed, or the human has asked for it to be pushed (AG-11).

## Checklist

| # | Check | How to verify | Passes when |
|---|---|---|---|
| 1 | **Specification completed** | Read the specification (or issue) and the plan against the full diff. | Everything in scope is delivered. The specification's status is updated (for example *Implemented*, with the PR reference to be filled in), and the plan records its differences from what was done. Anything deferred is listed with a follow-up. |
| 2 | **Acceptance criteria satisfied** | Use the acceptance-criteria table from the implementation report and check it against the **final** diff, not an earlier one. | Every criterion in scope is *Met*, with its code and test. Criteria out of scope were approved in the plan. |
| 3 | **Tests passing** | On the final commit, run `dotnet build Invoicing.sln` and `dotnet test Invoicing.sln`. | The build succeeds with no new warnings (C-6), and every test passes, including `Invoicing.ArchitectureTests`. The counts are recorded. |
| 4 | **Security review completed** | `security-reviewer` has run on the **final** diff (run it again if commits were added after its last run). Map each `SEC-*` requirement of the specification, and AI-GUARDRAILS §4 (S-1…S-16), to the change. | Every finding is fixed, or recorded with a reason and a follow-up. Accepted risks are in `architecture.md` §10 and `docs/deployment-notes.md` (S-11). No secrets are in the branch history (S-8). |
| 5 | **Architecture review completed** | `architecture-reviewer` has run on the final diff. | Every finding is fixed or recorded. `architecture.md` is updated for any rule, port or concept change (GOV-4), and §10 for any new or resolved deviation (GOV-5). The ADRs the change relies on are *Accepted*. |
| 6 | **AI review completed** | `ai-reviewer` has run on the final diff (run it again if commits were added after its last run; post-implementation check 6). | No Critical findings remain. Each High finding is fixed, or a human has explicitly accepted the risk with a follow-up. Medium findings are fixed or recorded (issue or `architecture.md` §10). Performance, observability and AI-generated code risks have been assessed. |
| 7 | **Test review completed** | `test-reviewer` has run on the final diff (post-implementation check 5). | Every finding is fixed or recorded, and every acceptance criterion in scope has a test. |

## Result

**Any check fails:** report `PRE-PR: FAIL` with each failed check. Don't create the PR. Fix the problem (running `post-implementation.md` and `pre-commit.md` again for code changes) or ask the human.

**All checks pass:**

1. Report `PRE-PR: PASS` and show the **PR summary** below to the human.
2. **Wait for human approval.** Don't create the PR, push, or request reviewers until a human explicitly approves *this* summary in the current session. Approval for an earlier PR or an earlier version of the summary doesn't count (AG-13).
3. Once approved, create the PR with the approved title, base and body. Don't change them without asking again.
4. After creating it, report the PR link. Then stop: don't merge, approve or close it (AG-12).

## PR summary

The repository has no PR template, so use this structure. It becomes the PR body.

```markdown
## <type>: <title> (<SPEC-NNN | fixes #N>)

**Base:** <base branch>   **Branch:** <branch>
**Specification:** [SPEC-NNN](docs/specifications/SPEC-NNN-*.md) | Issue #N
**Plan:** [PL-NNN](docs/plans/PL-NNN-*.md) | approved in session
**ADRs:** ADR-NNN (Accepted), …

### Summary
<What changed and why, in two to four sentences.>

### Changes
- **Domain:** …
- **Application:** …
- **Infrastructure:** …
- **Api:** …
- **Docs:** …

### Acceptance criteria
| # | Criterion | Test(s) | Status |
|---|---|---|---|
| 1 | … | `TestName` | Met |

### Verification
- Build: succeeded, <N> new warnings
- Tests: <passed> passed, <failed> failed, <skipped> skipped (architecture tests: <passed>)

### Reviews
| Reviewer | Result | Open items |
|---|---|---|
| architecture-reviewer | … | … |
| security-reviewer | … | … |
| test-reviewer | … | … |
| ai-reviewer | … | … |

### Security and risk
- <Accepted risks, interim controls, deployment notes, or "none">

### Behaviour and contract changes
- <API changes, breaking changes, configuration changes, or "none">

### Deviations and follow-ups
- <New §10 entries, deferred items, issues created>

🤖 Generated with [Claude Code](https://claude.com/claude-code)
```

## Report format

```
PRE-PR: PASS | FAIL
Branch: <branch> → <base>   Commits: <N>
1. Specification completed    PASS | FAIL — <evidence>
2. Acceptance criteria        PASS | FAIL — <met>/<in scope>
3. Tests passing              PASS | FAIL — <passed/failed/skipped>
4. Security review            PASS | FAIL — <reviewer run on final diff; open items>
5. Architecture review        PASS | FAIL — <reviewer run on final diff; open items>
6. AI review                  PASS | FAIL — <reviewer run on final diff; findings by severity>
7. Test review                PASS | FAIL — <reviewer run on final diff; open items>
Status: WAITING FOR HUMAN APPROVAL | BLOCKED
```
