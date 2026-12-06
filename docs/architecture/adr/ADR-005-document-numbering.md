# ADR-005: Document Numbering

## Status

Accepted — 2026-12-06

## Context

SPEC-003 (Invoice Number) gives each invoice a readable number such as `INV-000042` when it is sent. It must be unique, gap-free and immutable. It belongs to one continuous series that never resets, uses a configurable prefix, and has a separate series reserved for future credit notes. Existing issued invoices must be numbered retroactively.

`architecture.md` §9 (GOV-1) requires an ADR because the feature decides:
- **persistence and transactional behaviour:** a shared counter updated under concurrency (PER-6);
- **cross-cutting configuration:** prefixes;
- **time:** the send time becomes injectable (§9 item 11);
- **Domain lifecycle:** what sending an invoice means (§9 item 7).

Forces:
- **Gap-free and unique under concurrency (SPEC-003 BR-4, BR-5).** The usual shortcuts don't meet this: `MAX(number) + 1` races, and database sequences or identity columns leave gaps when a transaction rolls back.
- **Shared unit of work.** The counter and the invoice must commit together, so they must share one unit of work. Today `IUnitOfWork` resolves to a separate `DbContext` (INF-5/PER-3 deviation, GitHub issue #2).
- **The current provider is EF Core InMemory.** It has no transactions and doesn't enforce unique indexes (EF Core docs; architecture review SC1).
- **Layering (ADR-001).** The number format is a business rule (Domain), the counter is persistence (Infrastructure), and the flow is orchestration (Application).
- **Time (TST-6).** `Invoice.MarkAsSent` reads `DateTime.UtcNow` directly, so the send order can't be tested deterministically.

## Decision

1. **Assign numbers at send.**
   - `Invoice.MarkAsSent(number, sentAt)` assigns the number as part of sending, and sets `SentAt` and `DueAt` from the time passed in.
   - The existing guard (only an `Unpaid` invoice can be sent) prevents a second assignment.
   - The number is read-only and `null` until sent.
   - A new `SendInvoice` use case and the `POST /invoices/{id}/send` endpoint make sending reachable.
   - **Payments require a sent invoice** (SPEC-003 BR-13, amending SPEC-001). `Invoice.RegisterPayment` rejects an `Unpaid` invoice with `invoice.payment.not_sent`. The lifecycle becomes `Unpaid` → `Sent` (numbered) → `Paid`, so every invoice that receives money already has a number.
2. **Domain value object.**
   - `DocumentNumber` (prefix + sequence) is the only place the format rule lives: a prefix of 1–10 characters from `A–Z` and `0–9`, a hyphen, and a sequence zero-padded to at least 6 digits that grows without limit.
   - Domain stays independent of configuration: it receives the prefix and sequence value, it doesn't read settings.
3. **Series and counter design.**
   - A `DocumentSeries` enumeration (`Invoice`, `CreditNote`).
   - The Application port `IDocumentNumberSequence.NextAsync(series, ct)`.
   - Infrastructure stores **one counter row per series** with the last value used. Numbers are never computed from existing invoices, and database sequences or identity columns are **not** used (they allow gaps).
4. **Atomic reserve and commit.**
   - The counter increment and the invoice update are saved in the **same unit of work**, so a failed send consumes no number.
   - **GitHub issue #2 must be fixed first**, so `IUnitOfWork`, the repositories and the sequence share one `DbContext` per scope.
5. **Concurrency control.**
   - The counter row and the `Invoice` row carry **optimistic concurrency tokens**.
   - On `DbUpdateConcurrencyException`, the `SendInvoice` handler retries the whole operation (reload the invoice, reserve a fresh value) up to **3 attempts**. After that, it raises a `ConflictException` (`invoice.number.concurrency_conflict`, 409 per ADR-003).
   - A unique index on the number is the final safety net.
6. **InMemory interim.**
   - On the InMemory provider, the Infrastructure implementation also serialises reserve-and-commit with an **in-process lock**.
   - This guarantees uniqueness and no gaps **within a single process only**. Multi-instance deployment is already unsupported on InMemory (architecture review SC1).
   - When a relational provider is adopted, the lock is removed and the database's transactions and concurrency tokens provide the guarantee. That change is part of the persistence ADR.
7. **Prefix configuration.**
   - Prefixes come from configuration, one per series (defaults `INV` and `CN`), through an Application-owned options type.
   - **Validated at startup.** The app fails to start if a prefix is invalid or two series share one.
   - **Changing a prefix doesn't reset the counter** and doesn't change numbers already issued.
8. **Retrofit.**
   - A one-off, idempotent Infrastructure step (PER-7) runs during initialisation, before requests are accepted.
   - It numbers existing issued invoices (`Sent`, `Overdue`, `Paid`) that have no number, ordered by `SentAt`, then `CreatedAt`, then `Id`, and sets the invoice counter to the last value used.
   - It runs in batches and is all-or-nothing.
9. **Time source.**
   - Sending takes its time from an injectable `TimeProvider`, through an Application-owned abstraction.
   - That resolves the TST-6 deviation for sending. Other uses of `DateTime.UtcNow` (`CreatedAt`, payment `ReceivedAt`) are not changed by this ADR and stay recorded in §10 until the general time-source ADR.

### Rules in `architecture.md` this ADR adds or changes

Applied in the change that implements SPEC-003 (GOV-4):
- §3.1: add `DocumentNumber` and the send-time numbering rule to the Domain concepts.
- §3.2 and §6 (PER-1): add `IDocumentNumberSequence` to the Application-owned ports.
- §10: narrow the TST-6 deviation (sending no longer reads the clock directly), and remove the INF-5/PER-3 deviation once issue #2 is fixed.

No existing rule is relaxed.

### Amendment 1 — implementation details (2026-12-06)

Recorded while implementing SPEC-003. These refine the decisions above; none relaxes a rule.

- **C1 — Concurrency exception translation.** Application can't reference EF Core (PER-4), so the unit of work in Infrastructure translates `DbUpdateConcurrencyException` into the Application `ConcurrencyConflictException`, a subclass of `ConflictException` (409 per ADR-003). `SendInvoice` catches it to retry, and after the last attempt raises `invoice.number.concurrency_conflict`.
- **C2 — The InMemory lock is kept.** A spike showed that EF Core InMemory enforces concurrency tokens but **does not save atomically** when a check fails: other changes in the same `SaveChanges` can still be persisted. Tokens alone could therefore leave a gap or an orphan update, so decision 6's in-process lock stays. The lock is taken when a number is reserved and released on commit, on reset, or when the scope's `DbContext` is disposed. `SendInvoice` reserves the number **before** loading the invoice, so the invoice is read inside the serialised section and concurrent sends of the same invoice see it as already sent.
- **C3 — Retry from fresh state.** `IUnitOfWork` gains `Reset()`, which discards tracked changes (and releases the lock) so each retry reloads the invoice and reserves a fresh value.
- **C4 — Retrofit through the Domain.** The retrofit uses a guarded `Invoice.AssignRetrofitNumber(number)`. It accepts only issued invoices (`Sent`, `Overdue`, `Paid`) without a number and doesn't change their status or dates. The retrofit orders by the send time, or the creation time for invoices without one, then `CreatedAt`, then `Id`; `Invoice.SentAt` became nullable to represent "never sent".
- **Other details.**
  - Sending uses the BCL `TimeProvider` directly; no extra Application abstraction was added (C6).
  - Prefixes are bound from configuration in the composition root and validated when first resolved, during startup.
  - The `Invoice` concurrency token is renewed only when the invoice row changes. It doesn't protect concurrent payments that don't change the status (see `architecture.md` §10, PER-6).
  - On InMemory, the retrofit is one save. A relational provider must batch it inside a transaction, and the unique index on `InvoiceNumber` must be filtered to non-null values (C7).

## Consequences

### Positive

- Numbers are gap-free and unique by design, not by luck, and a failed send never leaves a hole.
- The number format lives in one Domain type. Storage, configuration and HTTP don't repeat it.
- New series (credit notes) need only a new enumeration value and a prefix, with no change to the mechanism.
- Sending becomes reachable and testable, with deterministic time.
- No new third-party dependencies.

### Negative / Trade-offs

- **Each series' counter row serialises sends.** Throughput is limited by contention on one row. SPEC-003 sets a target of 50 sends per second, which must be proven on the relational database.
- **Retries add latency under contention**, and a heavily contended send can fail with 409 after 3 attempts. Clients must be prepared to retry.
- **On InMemory, the guarantee is single-process only.** That's acceptable only because InMemory itself is single-instance and not production-grade (architecture review SC1).
- **Sending now depends on fixing GitHub issue #2.** SPEC-003 can't be delivered without it.
- **Sending is irreversible and issues a legal number,** but until identity exists, anyone who can reach the API can send any invoice (architecture review S1; SPEC-003 SEC-5).
- **Behaviour change for SPEC-001.** Payments on unsent invoices, allowed until now, are rejected (amendment A-1). Existing SPEC-001 tests that pay unsent invoices must send them first. Any client that pays invoices without sending them will start getting 422 responses.
