# Legacy invoice archive API

The archive is read-only and uses the existing `billing.read` permission. All endpoints require authentication, an active membership in the tenant from `ITenantContext`, and ignore caller-supplied tenant identifiers. No legacy record is mapped to native invoice, payment, or customer data.

| Method | Path | Response |
| --- | --- | --- |
| GET | `/api/v1/legacy-invoices` | `{ items, total, page, pageSize, sourceStatusOptions, sourceDocumentTypeOptions }`; `page` defaults to 1, `pageSize` to 50 (maximum 100). |
| GET | `/api/v1/legacy-invoices/{id}` | Same archive fields as a list item plus `invoiceLinesSnapshot`. |
| GET | `/api/v1/legacy-invoices/{id}/pdf` | `application/pdf` only when stored bytes and SHA-256 are both present and validate; unresolved or invalid PDFs return 409 without bytes. |

List filters are `search`, `sourceStatus`, `sourceDocumentType`, `dateFrom`, `dateTo`, `pdfMatchStatus`, and `lineReconciliationStatus`. Both source filters match exactly. `sourceStatusOptions` and `sourceDocumentTypeOptions` contain distinct values for the active tenant, independent of list filters. `sourceDocumentType` is preserved as the source discriminator and constrained to `INVOICE`, `INVOICE_REMINDER`, or `INVOICE_CANCELLATION`; offers and orders are not archived. Dates are inclusive calendar dates. Search is a parameterized, case-insensitive literal prefix over invoice number and customer first name, last name, or company; email and other snapshot fields are not searched. Results sort by invoice date descending and ID ascending. Invalid filters or pagination return 400; absent or cross-tenant IDs return 404.

`totalAmountRaw` preserves `SourceTotalLexical`. Customer fields are normalized into `customerSnapshot`; historical source payment metadata is returned under `sourcePaymentSnapshot`. `sourceValidationFlags` and `invoiceLinesSnapshot` retain their JSON values. The API does not expose PDF bytes in JSON responses and does not log snapshot or PDF data.
