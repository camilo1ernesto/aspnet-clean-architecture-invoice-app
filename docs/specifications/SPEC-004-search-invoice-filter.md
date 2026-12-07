# SPEC-004: Invoice Search & Filtering API

> **Status:** Proposed

## 1. Business goal

Allow authenticated users to search their invoices using:

- Invoice Status
- Date Range
- Minimum Amount
- Maximum Amount

without downloading the full invoice history.

## 2. Functional requirements

| ID | Requirement |
|---|---|
| **FR-1** | Provide endpoint: `GET /api/invoices/search` |
| **FR-2** | Users may filter by: `status`, `fromDate`, `toDate`, `minAmount`, `maxAmount`. All filters optional. |
| **FR-3** | Users may combine filters. Example: `/api/invoices/search?status=paid&minAmount=100` |
| **FR-4** | Results must only contain invoices belonging to the authenticated user. |
| **FR-5** | Return the response shown below. |
| **FR-6** | Pagination is mandatory. Default: `pageSize = 25`. Maximum: `pageSize = 100`. |

FR-5 response:

```json
{
  "items": [],
  "totalCount": 123,
  "page": 1,
  "pageSize": 25
}
```

## 3. Security requirements

| ID | Requirement |
|---|---|
| **SR-1** | User must never access another user's invoices. |
| **SR-2** | Authorization mandatory. |
| **SR-3** | Inputs must be validated. Example: `fromDate > toDate` must return `400 BadRequest`. |
| **SR-4** | No SQL Injection vulnerabilities. Repository abstraction must be preserved. |

## 4. Performance requirements

| ID | Requirement |
|---|---|
| **PR-1** | Do not load all invoices into memory. Filtering must occur in the database. |
| **PR-2** | Response time must remain under `500ms` for `10,000 invoices`. |

## 5. Architecture requirements

| ID | Requirement |
|---|---|
| **AR-1** | Follow existing Clean Architecture boundaries. |
| **AR-2** | No business logic in controllers. |
| **AR-3** | All filtering logic must be implemented in the Application layer. |

## 6. Acceptance criteria

| ID | Criterion |
|---|---|
| **AC-1** | User can filter by status. |
| **AC-2** | User can filter by amount range. |
| **AC-3** | User can filter by date range. |
| **AC-4** | Pagination works. |
| **AC-5** | Unauthorized users receive `401`. |
| **AC-6** | User cannot retrieve invoices from another user. |

## 7. Out of scope

- Export
- PDF generation
- Sorting
- Full-text search
