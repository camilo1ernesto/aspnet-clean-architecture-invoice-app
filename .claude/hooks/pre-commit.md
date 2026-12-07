# Pre-Commit Hook

> **Gate:** G5 of [`docs/guardrails/AI-GUARDRAILS.md`](../../docs/guardrails/AI-GUARDRAILS.md) §1, checked again on the exact content being committed.
> **Runs:** immediately before every `git commit`, by an agent or a developer.
> **Follows:** [`post-implementation.md`](post-implementation.md) for implementation work.
> **Applies to:** Claude Code, its subagents and skills, and human developers.

## Purpose

Make sure that nothing broken, badly formatted, secret or untraceable enters the history. **If any check fails, the commit is blocked.**

## Scope

- Run against the **staged** content (`git diff --cached`). Unstaged or untracked changes that aren't part of the commit are reported but don't count.
- **Documentation-only commits** (only `*.md` files under `docs/` or `.claude/`, with no code, project or configuration files) skip checks 1–4. Checks 5 and 6 still run.
- An agent commits only when a human has asked it to (AG-11), and only on a feature branch, never on `main` (AG-10).

## Checklist

Run from the repository root.

### 1. Build the solution

```bash
dotnet build Invoicing.sln
```

**Passes when:** the build succeeds with **no new warnings** compared with the base branch (C-6; checked by hand until automated).

### 2. Run the tests

```bash
dotnet test Invoicing.sln
```

**Passes when:** every test passes and none was newly skipped (T-7). Record the counts of passed, failed and skipped tests.

### 3. Check the architecture tests

```bash
dotnet test Invoicing.ArchitectureTests
```

**Passes when:** every test passes, and the diff doesn't delete, skip or weaken any architecture test (A-1, AG-7). Step 2 already runs these tests; this step confirms their result separately so that a boundary violation is reported as such.

### 4. Check formatting

```bash
dotnet format Invoicing.sln --verify-no-changes --include <staged .cs files>
```

**Passes when:** the command exits with code `0` for the files in the commit.

> **Baseline debt (2026-12-07):** `dotnet format Invoicing.sln --verify-no-changes` currently exits with code `2` on the existing code, with whitespace findings in 8 files (for example `InvoiceExportReader.cs` and `CreateInvoiceRequest.cs`). Running it on the whole solution would therefore block every commit. Until the existing code is reformatted in its own approved change, this check covers **only the C# files staged in the commit** (`--include`). Run the full-solution check once that debt is cleared. Don't reformat unrelated files in a feature commit (C-9).

To get the staged C# files:

```bash
git diff --cached --name-only --diff-filter=ACMR -- '*.cs'
```

### 5. Verify no secrets are committed

Look through the staged diff and file names:

```bash
git diff --cached --name-only
git diff --cached
```

**Fails when the commit contains any of:**
- files such as `.env*`, `*.pfx`, `*.key`, `*.pem`, `secrets.json`, `appsettings.*.local.json`, `.claude/settings.local.json`, or MCP configuration that holds credentials;
- values that look like secrets: private keys (`-----BEGIN ... PRIVATE KEY-----`), tokens (`ghp_`, `github_pat_`, `sk-`, `xox`), `password=` / `pwd=` in connection strings, or API keys in `appsettings*.json`;
- real personal or financial data in seed data, fixtures or logs.

Security requirement S-8 applies. If a secret was ever staged, removing it from the commit isn't enough: report it to the human so it can be revoked.

### 6. Verify specification references exist

**Passes when:**
- the commit message names its work item: `SPEC-NNN`, `ADR-NNN`, `PL-NNN`, or `#N` for a GitHub issue (the bug-fix path). Trivial changes (AI-GUARDRAILS §1) may omit it;
- every `SPEC-`, `ADR-` or `PL-` identifier in the commit message or in changed documents points to a file that exists under `docs/specifications/`, `docs/architecture/adr/` or `docs/plans/`;
- for implementation commits, that specification and plan passed [`pre-implementation.md`](pre-implementation.md).

To check that a reference exists:

```bash
ls docs/specifications/SPEC-NNN-*.md docs/architecture/adr/ADR-NNN-*.md docs/plans/PL-NNN-*.md
```

## Result

**All checks pass:** report `PRE-COMMIT: PASS` and commit. Commit messages follow the repository convention (`feat:`, `fix:`, `docs:`, … followed by the work-item reference).

**Any check fails:**

1. **Block the commit.** Don't run `git commit`.
2. Report `PRE-COMMIT: FAIL` with each failed check and its output.
3. Fix it within the approved plan and run the hook again. If a fix is outside the plan, or a secret was involved, **stop and ask the human**.
4. Never bypass the hook: no `--no-verify`, no deleting or skipping tests, no committing with partial staging to hide failures (AG-7).

## Report format

```
PRE-COMMIT: PASS | FAIL
Branch: <branch>   Staged files: <N>   Docs-only: yes | no
1. Build               PASS | FAIL | SKIPPED — <warnings: N new>
2. Tests               PASS | FAIL | SKIPPED — <passed/failed/skipped>
3. Architecture tests  PASS | FAIL | SKIPPED — <passed/failed>
4. Formatting          PASS | FAIL | SKIPPED — <files checked>
5. Secrets             PASS | FAIL — <findings or "none">
6. Spec references     PASS | FAIL — <references and whether each file exists>
Action required: <none | what to fix or decide>
```
