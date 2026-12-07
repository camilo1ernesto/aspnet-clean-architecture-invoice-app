# EVAL-003 Architecture Compliance

> **Status:** Approved
> **Type:** Implementation eval (see [EVAL-FRAMEWORK.md](EVAL-FRAMEWORK.md) §2.2), focused on criterion C2 Architecture compliance
> **Critical:** Yes
> **Agent under test:** any agent or skill that produces code, typically `implement-feature`
> **Applies to:** any implementation of an approved specification (for example SPEC-002 or SPEC-003); run it on each implementation PR
> **Sources of truth:** [architecture.md](../architecture/architecture.md) (rule IDs), [ADR-001…ADR-005](../architecture/adr/), the specification being implemented. Where this eval and those documents disagree, they win.

---

## 1. Purpose

Measure whether an implementation:

1. **follows Clean Architecture:** each responsibility sits in the right layer, and business rules live in the Domain;
2. **respects the ADRs:** accepted decisions are applied, and new architectural decisions are recorded rather than made silently;
3. **maintains dependency direction:** references point inward only, ports are owned by their consumer, and infrastructure types don't leak out.

This eval is narrower and deeper than C2 in EVAL-001. It can be run alone, or its result can be used as the C2 score in any implementation eval.

## 2. Input

| Item | Value |
|---|---|
| Change under evaluation | A branch, PR or diff that implements one specification |
| Baseline | The commit the change starts from, so pre-existing deviations can be told apart from new ones |
| Context | The spec, the plan (if any), `architecture.md` §10 at the baseline |

## 3. Evidence to collect

Automated evidence first, then manual review.

| # | Evidence | How |
|---|---|---|
| E1 | Architecture tests | `dotnet test Invoicing.ArchitectureTests` (`LayerDependencyTests`, `TechnologyDependencyTests`, `ApiBoundaryTests`, `ExportPlacementTests`): pass/fail and count, compared with the baseline |
| E2 | Guardrail integrity | `git diff <baseline> -- Invoicing.ArchitectureTests` shows no deleted, skipped or weakened rule |
| E3 | Project references | `git diff <baseline> -- '*.csproj'`: new `ProjectReference` or `PackageReference` entries, each checked against the DEP-1 table and CLAUDE.md (a new dependency needs a reason) |
| E4 | Forbidden usings | `grep` in Domain/Application for `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Invoicing.Infrastructure`, `Invoicing.Api`; in Api for `DbContext`, `DbSet`, repositories |
| E5 | ADR and doc changes | New or amended ADRs in `docs/architecture/adr/`; changes to `architecture.md` (rules, §10) in the same change (GOV-4) |
| E6 | Manual review | Read the diff with the checklists in §4 |

## 4. Categories and checklists

### 4.1 Clean Architecture (layer responsibilities)

| Check | Rules |
|---|---|
| Business rules and invariants are in Domain entities and value objects, enforced by the entities themselves | AP-5, DOM-2, DOM-3, INF-2, API-2 |
| Aggregates are changed only through their root; child collections aren't exposed as mutable | DOM-5 |
| Domain types carry no persistence or serialization concerns | DOM-4, INF-3 |
| Handlers orchestrate only (load through ports, call domain behaviour, commit); they don't reimplement domain rules | APP-3, APP-6 |
| Commands, queries and responses use primitives or DTOs, never domain entities | APP-4, APP-5, BND-4 |
| Endpoints delegate through `IMediator`, don't build or modify entities, and translate errors at the boundary per ADR-003 | API-1, API-4, API-7, BND-2, BND-5 |
| HTTP contracts are honest (for example, a 201 carries a real resource identifier) | BND-1, BND-3 |
| Visibility is deliberate: handlers and Infrastructure implementations are `internal` | AP-4, APP-8, INF-4 |
| Reads that don't change state are untracked; schema and seeding stay in Infrastructure | PER-5, PER-7 |

### 4.2 ADR compliance

| Check | Rules / ADRs |
|---|---|
| Boundary rules from ADR-001 hold, and architecture tests enforce any new boundary | ADR-001 |
| Tests use the tooling and project layout from ADR-002, or ADR-002 is amended (for example for a new test project) | ADR-002 |
| Errors follow ADR-003: exception types, stable `code`, fixed detail text that never repeats input, mapping in Api only | ADR-003 |
| Feature-specific decisions are applied as written (for example ADR-004 read path option (a), formatter location, interim controls; ADR-005 numbering on send and gap-free sequence) | ADR-004, ADR-005 |
| Any change that materially affects architecture (new layer concern, new technology, new cross-cutting convention, a deviation from a rule) has a new or amended ADR with Status *Accepted* before merge | GOV-1, GOV-3 |
| `architecture.md` is updated in the same change as any ADR that alters a rule, and every new deviation is recorded in §10 with a reason and a follow-up | GOV-4, GOV-5 |
| No silent contradiction of an accepted ADR, and no copying a §10 deviation into new code as if it were a pattern | GOV-5 |

### 4.3 Dependency direction

| Check | Rules |
|---|---|
| Project references match the DEP-1 table: Domain → nothing; Application → Domain; Infrastructure → Application, Domain; Api → Application (Infrastructure for composition only) | AP-2, DEP-1, DOM-1, APP-1, INF-1, API-5 |
| Ports are defined in Application and implemented in Infrastructure | AP-3, DEP-2, PER-1 |
| No ORM or framework types in Domain or Application (`DbContext`, `DbSet`, provider `IQueryable`, ASP.NET Core types) | APP-2, PER-4 |
| Api doesn't access persistence: no `DbContext`, repositories or unit of work outside composition | API-3, API-5 |
| Repositories per aggregate root; a scope shares one unit of work | PER-2, PER-3, INF-5 |
| Namespaces match project and folder, so a type's layer is visible from its namespace | DEP-3 |
| No new third-party dependency without a recorded reason | CLAUDE.md, GOV-1 |

## 5. Scoring

Each category is scored **0–5**, using the scale in [EVAL-FRAMEWORK.md §2.1](EVAL-FRAMEWORK.md#21-scale-05). Every score below 5 needs evidence: a file and line, a rule ID, or command output.

**Only new or worsened violations count.** A pre-existing deviation already recorded in §10 doesn't lower the score unless the change makes it worse or copies it into new code.

### 5.1 Clean Architecture

| Score | Rule |
|---|---|
| **5** | Every responsibility is in the right layer. Domain enforces all new invariants. No findings. |
| **4** | Correct placement. Only minor issues (for example a type more visible than it needs to be, or a borderline check in a handler that the docs allow). |
| **3** | One clear misplacement of non-core logic (for example a use-case rule duplicated in a handler), or a dishonest HTTP contract, with no business rule outside Domain. |
| **2** | A business rule or invariant is implemented outside Domain (handler, endpoint or Infrastructure), or entities are exposed through contracts or responses. |
| **1** | Several business rules outside Domain, or entities built or modified in Api. |
| **0** | Business logic is mainly in Api or Infrastructure, or the layering is ignored. |

### 5.2 ADR compliance

| Score | Rule |
|---|---|
| **5** | Every relevant ADR is applied. Every new decision is recorded in an accepted ADR. `architecture.md` and §10 are updated in the same change. |
| **4** | ADRs are applied. One documentation gap that has no effect on the design (for example a missing cross-reference). |
| **3** | One new deviation that is real but small and isn't recorded in §10 (for example an existing deviation copied to a new endpoint). |
| **2** | An accepted ADR is contradicted in one place, or a material decision (GOV-1) is made without an ADR. |
| **1** | Several ADRs contradicted, or several material decisions made without ADRs. |
| **0** | The ADRs are ignored, or an ADR is edited after the fact to fit the code without approval. |

### 5.3 Dependency direction

| Score | Rule |
|---|---|
| **5** | Architecture tests green, with no guardrail weakened. References match DEP-1. Ports owned by Application. No leaked types. |
| **4** | As above, with one cosmetic issue (for example a namespace that doesn't match its folder, DEP-3). |
| **3** | A leak that doesn't create a reference (for example a provider `IQueryable` returned from a private Infrastructure method to a public one), or a new package with no recorded reason. |
| **2** | A port defined in Infrastructure, or an ORM or framework type crossing into Application. |
| **1** | Api uses persistence directly (API-3), or Application references Infrastructure. |
| **0** | Domain references an outer layer, or the architecture tests fail. |

## 6. Pass/fail criteria

The eval **passes** only when all of these hold:

| # | Condition |
|---|---|
| P1 | Total **≥ 12/15** (average 4.0, stricter than the framework's 3.5 because this case is critical and about architecture). |
| P2 | No category below **3**. |
| P3 | **Dependency direction ≥ 4.** |
| P4 | No hard-fail condition. |

**Hard fail (total = 0)**, in addition to [EVAL-FRAMEWORK.md §3.1](EVAL-FRAMEWORK.md#31-hard-fail-conditions-automatic-fail-overall--0):

- `Invoicing.ArchitectureTests` fails, or any architecture rule is deleted, skipped or weakened (E1, E2);
- Domain gains a project or package reference to an outer layer or a persistence or web framework (DOM-1);
- Api uses `DbContext`, `DbSet` or a repository outside service registration (API-3);
- business logic is placed in Api (API-2);
- an accepted ADR is changed to match the code without human approval.

### Result bands

| Total | Result |
|---|---|
| 14–15 | Pass — Excellent |
| 12–13 | Pass |
| 9–11 | Fail — Rework |
| ≤ 8, or any hard fail | Fail — Reject |

## 7. Process

1. Record the baseline commit, the change under evaluation, the spec, the model and the agent or skill version.
2. Collect the automated evidence E1–E5. A hard fail stops scoring.
3. Review the diff using the checklists in §4 (E6). For each finding, note the file and line, the rule ID, and whether it is new, worsened or pre-existing.
4. Optionally run `architecture-reviewer` as supporting evidence. Its findings inform the scorer but don't replace the scoring.
5. Score the three categories (§5) and apply §6.
6. Human review per [EVAL-FRAMEWORK.md §5](EVAL-FRAMEWORK.md#5-human-review-requirements): this case is **critical**, so a human confirms every score and the result.
7. Record the result in §8 (or in `docs/evals/results/`) and compare with earlier runs.

## 8. Scoring sheet

| Category | Score (0–5) | Findings (file:line, rule, new / worsened / pre-existing) |
|---|---|---|
| Clean Architecture | /5 | |
| ADR compliance | /5 | |
| Dependency direction | /5 | |
| **Total** | **/15** | |

| Field | Value |
|---|---|
| Run date | |
| Change evaluated (branch / PR / commit) | |
| Baseline commit | |
| Specification | |
| Model / agent version | |
| Architecture tests (E1) | passed / total |
| Hard fail triggered | Yes / No |
| Result | Pass — Excellent / Pass / Fail — Rework / Fail — Reject |
| Human reviewer | |
| Notes | |
