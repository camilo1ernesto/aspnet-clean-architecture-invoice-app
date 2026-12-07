# PROJECT-STATUS.md

## Project

ASP.NET Clean Architecture Invoice App

Purpose:
Learn and demonstrate AI-Native Software Engineering practices using:

- Claude Code
- Specification Driven Development (SDD)
- MCP (Model Context Protocol)
- ADRs (Architecture Decision Records)
- Agentic workflows
- Multi-agent engineering patterns
- Guardrails and governance
- Evals and quality gates

---

# Current Status

## Phase 0 - Baseline

Status: Complete

Completed:
- Repository cloned
- Solution builds locally
- Tests execute successfully
- Baseline architecture understood

---

## Phase 1 - Repository Analysis

Status: Complete

Completed:
- Repository structure reviewed
- Architecture analysed
- Key components identified
- Risks and technical debt documented

Artifacts:
- Architecture review documentation

---

## Phase 2 - Architecture

Status: Complete

Completed:
- Architecture review performed
- Clean Architecture boundaries documented
- Architectural concerns identified

Artifacts:
- Architecture documentation
- Architecture diagrams
- Architecture review notes

---

## Phase 3 - ADRs

Status: Complete

Completed:
- ADR process established
- Initial ADRs created
- ADR lifecycle defined

Current ADR Status:
- ADR-001 Clean Architecture boundaries: Accepted
- ADR-002 Test tooling: Accepted (Amendment 1: Infrastructure test project)
- ADR-003 Error handling: Accepted (Amendments 2 and 3: binding failures, generic error details)
- ADR-004 Invoice export: Accepted (Amendment 1: options binding, audit timing, deferred hardening)
- ADR-005 Document numbering: Accepted (Amendment 1: implementation details)

---

## Phase 4 - Claude Configuration

Status: Complete

Completed:
- CLAUDE.md created
- Development standards defined
- Engineering principles documented
- Agent behavior guidance documented

---

## Phase 5 - Specifications

Status: Complete

Completed:
- Specification process established
- Specification templates created
- Functional and non-functional requirements documented

Current Specifications:

### SPEC-001

Purpose:
Register a payment against an invoice (`POST /invoices/{invoiceId}/payments`).

Status:
Implemented (commits 291b5ec, a2f5a83). Amended by SPEC-003: payments require a sent invoice.

### SPEC-002

Purpose:
Invoice Export capability (`GET /invoices/export`, CSV, behind a feature flag).

Status:
Implemented and merged (PR #6, plan PL-001).

### SPEC-003

Purpose:
Invoice Number: a unique, gap-free, immutable number (for example `INV-000042`) assigned when an invoice is sent, with a retrofit for issued invoices.

Status:
Implemented and merged (PR #4).

---

## Phase 6 - Agent Implementation

Status: Complete

Completed:
- Agent patterns established
- Structured implementation workflow created

---

## Phase 7 - Testing Strategy

Status: Complete

Completed:
- Testing standards defined
- Architecture testing introduced
- Quality expectations documented

Artifacts:
- Architecture tests (NetArchTest)
- Testing guidance
- Test projects: Domain, Application, Infrastructure (added for SPEC-002), Architecture, Api integration
- Latest run before the SPEC-002 merge: 244 tests passing

---

## Phase 8 - Skills

Status: Complete

Completed:
- Reusable skills created
- Domain knowledge documented
- AI workflows standardized

Artifacts:
- `.claude/skills/implement-feature`

---

## Phase 9 - Specialized Agents

Status: Complete

Completed:
- Specialized agent roles created
- Review workflows defined
- Agent responsibilities documented

Artifacts:
- `.claude/agents/architecture-reviewer.md`
- `.claude/agents/security-reviewer.md`
- `.claude/agents/test-reviewer.md`
- `.claude/agents/ai-reviewer.md` (added in Phase 11: security, performance, architecture, tests and AI-generated code; findings by severity; never approves)

Completed Work:
- Multi-agent review process tested
- Three-agent review workflow executed (SPEC-001, then again for SPEC-003 and SPEC-002)

Repository Evidence:
- Commit: a2f5a83
- Commit: 291b5ec

---

## Phase 10 - MCP Integration

Status: Complete

Completed:

- Repository forked to personal GitHub account
- GitHub repository connected
- MCP exploration completed
- Specification Driven Development workflow validated
- Dependency analysis performed
- GitHub MCP server used for issues and pull requests (credentials kept in user scope, not in the repository)
- Context7 MCP server used for current library documentation
- Delivery chain completed through MCP-driven PRs:
  - Issue #2, Unit of Work registration (fixed in 96d9f6e)
  - PR #3 and PR #5: await the create-invoice use case, return 404 for an unknown customer
  - PR #4: SPEC-003 Invoice Number (ADR-005)
  - PR #6: SPEC-002 Invoice Export (ADR-004, PL-001)
- Each feature followed: spec → ADR → plan → approval → implementation → three-agent review → fixes → PR

Repository:

https://github.com/camilo1ernesto/aspnet-clean-architecture-invoice-app

Branch:

agentic-case-study

---

# GitHub Issues

## Issue #2

Status: Complete

Summary:
Unit Of Work registration implementation.

Purpose:
Provide prerequisite dependency required by SPEC-003.

Result:
Implemented and verified (commit 96d9f6e, "Share one DbContext between IUnitOfWork and repositories"). Prerequisite for SPEC-003 satisfied.

---

# Accepted Decisions

## Decision 1

Implement work through approved specifications only.

Reason:
Avoid prompt-driven development and improve traceability.

---

## Decision 2

Architectural decisions require ADR approval prior to implementation.

Reason:
Prevent uncontrolled architectural drift.

---

## Decision 3

Implementation order:

1. Issue #2 — Complete (96d9f6e)
2. SPEC-003 — Complete (PR #4)
3. SPEC-002 — Complete (PR #6)
4. Phase 11 Guardrails and Hooks — Complete (documents; not yet committed)

Reason:
Dependency chain identified during planning.

---

## Decision 4 (2026-12-07)

When a specification is required.

- New features, new business capabilities, architectural changes, breaking changes and security-sensitive changes require an approved specification.
- Bug fixes that don't change specified behaviour may proceed from a GitHub issue and an approved implementation plan, without a specification.
- A bug fix that changes business behaviour, a public API, the architecture, a security control or an acceptance criterion requires a specification.

Reason:
Keep small fixes lightweight without bypassing approval. Recorded in `docs/guardrails/AI-GUARDRAILS.md` §1.

---

## Decision 5 (2026-12-07)

C-6 (no new build warnings) stays a policy requirement. Until a later phase automates it, code review treats every build warning as a defect.

Reason:
The build doesn't enforce warnings yet.

---

# Current Repository State

Current Branch:

agentic-case-study

Latest Commit:

8c254af
feat: Update specifications for payment registration and invoice number

Recent Commits:

8c254af feat: Update specifications for payment registration and invoice number (project status, SPEC-001 amendment, SPEC-003 status)

4947295 Merge pull request #6 (SPEC-002 invoice export)

f6d73aa feat: Implement invoice export functionality (SPEC-002, ADR-004)

04848b5 Merge pull request #5 (create-invoice fix)

d36d4f4 Merge pull request #4 (SPEC-003 invoice number)

8137f53 Merge pull request #3 (create-invoice fix)

0e68bda Implement SPEC-003 invoice numbering

96d9f6e Share one DbContext between IUnitOfWork and repositories (fixes #2)

---

# Next Recommended Action

## Phase 11 - Guardrails and Hooks

Status: Complete (2026-12-07; not yet committed)

Completed:
- `docs/guardrails/AI-GUARDRAILS.md` written and approved (2026-12-07). It covers the workflow and approval gates (G1–G7), coding standards, architecture constraints, security standards (S-1…S-16, including no hardcoded secrets, no connection strings in source, parameterised access, OWASP, authorization on protected endpoints and CSV formula injection), testing requirements, the Definition of Done and agent restrictions.
- `.claude/hooks/pre-implementation.md`: checks for an approved specification (or issue, for bug fixes), accepted ADRs, identified dependencies and an approved plan; stops and asks for approval on failure.
- `.claude/hooks/post-implementation.md`: build and tests, acceptance criteria, coding standards, architecture, security, tests and the three-agent review; generates the implementation report.
- `.claude/hooks/pre-commit.md`: build, tests, architecture tests, formatting, secrets and specification references; blocks the commit on failure.
- `.claude/hooks/pre-pr.md`: specification complete, acceptance criteria, tests, and the security, architecture, AI and test reviews on the final diff; generates the PR summary and waits for human approval.
- `docs/guardrails/PR-REVIEW-CHECKLIST.md` (draft): review items for security, performance, reliability, architecture, testing, observability and AI-generated code risks.
- `.claude/agents/ai-reviewer.md`: lead reviewer persona; findings by severity (Critical, High, Medium, Low); never approves.

Known limitations:
- The hooks are checklists that agents and the `implement-feature` skill follow. They aren't executable yet (no git hooks or `settings.json` hook entries).
- `dotnet format --verify-no-changes` fails on existing code (whitespace findings in 8 files), so the pre-commit formatting check covers only staged files until a separate approved reformatting change.
- C-6 (no new build warnings) is checked in code review until automated.
- S-15 (authorization) can't be enforced until an identity ADR exists; interim controls apply.

Objectives:

- Introduce AI governance
- Introduce validation hooks
- Introduce implementation gates
- Introduce pre-commit validation
- Introduce pre-PR validation

Deliverables:

docs/guardrails/AI-GUARDRAILS.md (done)

.claude/hooks/pre-implementation.md (done)

.claude/hooks/post-implementation.md (done)

.claude/hooks/pre-commit.md (done)

.claude/hooks/pre-pr.md (done)

---

# Immediate Next Task

Phase 11 documents are complete. Next:

1. Review and commit the Phase 11 documents.
2. Decide whether to make the hooks executable (git hooks or Claude Code `settings.json` hooks) and whether to reformat the 8 files that fail `dotnet format`, each as a separate approved change.
3. Align the `implement-feature` skill's report with `post-implementation.md`.
4. Start Phase 12.

Open follow-ups from the completed work:

1. Decide the deferred SPEC-002 hardening items before enabling the export behind a proxy (`architecture.md` §10, ADR-004 Amendment 1).
2. Prove SPEC-002 PERF-2 and SPEC-003 throughput on a relational database (persistence ADR).

---

# AI Engineering Principles

The project follows:

- Specification Driven Development
- Human-in-the-loop engineering
- Architecture-first design
- Security-first development
- Test-driven validation
- Agent-assisted implementation
- Controlled autonomy
- Explicit approval gates

---

# Success Criteria

The repository demonstrates:

- Clean Architecture
- Agentic Development
- MCP Integration
- ADR-driven decisions
- Specification-driven delivery
- AI Governance
- Multi-agent reviews
- Enterprise-quality engineering workflow

Current Progress:

11 / 18 phases complete (Phase 11 documents not yet committed).