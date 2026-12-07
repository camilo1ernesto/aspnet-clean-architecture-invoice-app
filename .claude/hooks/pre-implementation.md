# Pre-Implementation Hook

> **Gate:** G1–G3 of [`docs/guardrails/AI-GUARDRAILS.md`](../../docs/guardrails/AI-GUARDRAILS.md) §1
> **Runs:** before any production code, test code or project file is created or changed for a work item.
> **Applies to:** Claude Code, its subagents and skills (including `implement-feature`), and human developers.

## Purpose

Validate that a work item is approved and ready **before coding starts**. This hook only reads and reports. It never writes code or changes any document.

## Inputs

- The work item: a specification (`SPEC-NNN`), or a GitHub issue for a bug fix.
- `docs/specifications/`, `docs/architecture/adr/`, `docs/plans/`
- `docs/architecture/architecture.md`

## Step 0: Choose the path

| Work item | Path |
|---|---|
| New feature, new business capability, architectural change, breaking change, security-sensitive change | **Specification path:** run every check |
| Bug fix that changes **no** specified behaviour | **Bug-fix path:** a GitHub issue replaces checks 1–2 (AI-GUARDRAILS §1) |
| Bug fix that changes business behaviour, a public API, the architecture, a security control or an acceptance criterion | **Specification path.** If there is no specification, the hook fails at check 1. |

If it's unclear which path applies, treat it as the specification path.

## Checklist

| # | Check | How to verify | Passes when |
|---|---|---|---|
| 1 | **Specification exists** | `docs/specifications/SPEC-NNN-*.md` is present. On the bug-fix path, the GitHub issue exists and describes the defect and the expected behaviour. | The file (or issue) exists and covers the work being started. |
| 2 | **Specification status is Approved** | Read the `Status` line in the specification header. | The status says **Approved**, the specification has no unresolved open questions, and it doesn't conflict with `architecture.md` or an accepted ADR (a conflict needs an ADR or a revised spec). Each new endpoint names its required permission (S-15). *Draft*, *Proposed* or a missing status fails. |
| 3 | **ADRs are accepted** | List every ADR the specification and plan depend on (its `Depends on` header, its governance section, and any change GOV-1 covers). Read each `Status`. | Every ADR the work needs is **Accepted**. A needed ADR that is *Proposed*, *Superseded* or missing fails. |
| 4 | **Dependencies identified** | The plan lists: prerequisite work items (issues, specs, PRs) and whether each is done; new NuGet packages, tools or services, each with a reason (C-13); and the ports, layers and existing tests affected. | Every prerequisite is done, or is explicitly part of this change. Every new package or tool is justified and approved. |
| 5 | **Implementation plan approved** | `docs/plans/PL-NNN-*.md` with an *Approved* status, or a plan a human explicitly approved in the current session for small changes. | A human approved the plan, and the plan matches the specification or issue being implemented. |

## Result

**All checks pass:** report `PRE-IMPLEMENTATION: PASS` with one line of evidence per check (the file and status line, or the approval). Implementation may start.

**Any check fails:**

1. **Stop.** Don't write or change code, tests or project files.
2. Report `PRE-IMPLEMENTATION: FAIL`, listing each failed check, what was missing, and where the hook looked.
3. **Request human approval.** Say exactly what the human must provide: an approved specification, an accepted ADR, an approved plan, or a decision on a dependency.
4. Wait. Don't approve on the human's behalf, change a status line yourself, or work around a failed check (AI-GUARDRAILS AG-1, AG-3, AG-4).

Agents may still read, analyse and draft documents (specifications, ADRs as *Proposed*, plans) to help a human reach approval.

## Report format

```
PRE-IMPLEMENTATION: PASS | FAIL
Work item: SPEC-NNN | Issue #N   Path: specification | bug fix
1. Specification exists      PASS | FAIL | N/A — <evidence>
2. Specification approved    PASS | FAIL | N/A — <evidence>
3. ADRs accepted             PASS | FAIL — <ADR list and statuses>
4. Dependencies identified   PASS | FAIL — <evidence>
5. Plan approved             PASS | FAIL — <evidence>
Action required: <none | what the human must approve>
```
