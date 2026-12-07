# Legacy invoice archive import proposal

## Scope and evidence

This proposal adds a dedicated, read-only `legacy_invoice_archive` entity for
the confirmed tenant `74fe500e-25af-4127-b80b-4be327c21d3c`. It does not modify
native invoices, payments, customers, permissions, or existing rows. The SQL
migration creates schema only; the import is a separate, explicitly reviewed
operation and is not included in this branch.

The local `ninjaofficev2_test.sql` dump was inspected offline and statically.
Only table definitions and column names/types were emitted during inspection;
no customer or invoice values, raw rows, or credentials were included here.
The relevant source tables are `Documents`, `customers`, `document_rows`, and
`document_items`. Their schema contains document number, date, type, status,
total, customer reference and customer metadata; customer name/contact fields;
and line position/type/content/item reference plus item name, quantity, unit,
VAT percentage, price and total price.

The confirmed reconciliation scope is 809 invoice-like documents: 608 with
exactly one distinct PDF content (330 with one physical candidate and 278 with
multiple byte-identical physical candidates), 178 with multiple distinct PDF
contents, and 23 without a filename match. The 278 duplicate physical copies
collapse to one stored content per source document. The other 201 documents
have no selected PDF and must retain explicit unresolved statuses. Eighteen
distinct PDFs without an invoice association are excluded (three belong to
duplicate-content groups; fifteen are unique contents). The dump reports six
generic cancelled statuses and 803 values in five currently unclassified
categories (counts 772, 25, 3, 2 and 1); retain the original status string
without mapping it to native invoice lifecycle semantics.

## Proposed schema and read behavior

`database/migrations/0033_legacy_invoice_archive.sql` creates a standalone
table with a restrictive tenant FK, and a unique key on tenant, source system
and source document ID for idempotent identity. It carries source invoice
number/date/status, currency and total, JSONB customer and line snapshots,
nullable PDF bytes and SHA-256, and an explicit PDF match status. It has
tenant-scoped date, status, number and PDF-status indexes plus JSONB GIN
indexes for snapshot search. There is deliberately no `CustomerId`, native
invoice FK, or customer creation path.

The intended GET browse/detail/PDF endpoints must authorize with the existing
`billing.read` permission and derive tenant scope from the server-side
membership context. The migration adds no permission or role grants. A PDF
response is available only when bytes and hash exist and the stored hash is
verified; unresolved records return metadata and their match status without a
PDF response. This is a storage proposal, not endpoint implementation.

Rows are append-only: database triggers reject UPDATE, DELETE and TRUNCATE.
The importer should treat a retry with the same tenant/source key and
identical canonical payload as already imported. If the key exists but any
source data or content hash differs, abort the complete import and investigate;
never overwrite the archived row or silently accept divergent input. For
matched duplicate-content PDFs, verify bytes/hash equality and persist one
copy. For multiple distinct contents or no filename match, persist no PDF and
set respectively `multiple_distinct_contents` or `no_filename_match`.

## Source mapping and blockers

The proposed JSONB snapshot columns hold structured objects/arrays, but the
importer must construct them only from the source values after their encoding
and shape are validated. The source schema itself declares `CustomerMetaData`
and `MetaData` as opaque `longtext`, not a typed JSON contract; the static
inspection here did not validate those payloads. Structured customer data can
be assembled from the present customer columns, but that is not proven to be an
invoice-time snapshot. Preserve only fields present in the dump and record
which source fields were used; do not infer missing addresses or other data.
Map line rows by `DocumentId` and `Position`, validate item references, and
build line snapshots from the listed row/item columns. Do not copy native
customer or invoice identifiers into foreign keys.

**Import blocker:** there is no explicit currency field in the inspected source
table definitions. `Currency` is nullable in the schema to allow this draft to
remain reviewable, but no import may proceed until currency is established
from an authoritative source or the product owner approves an explicit
unknown-currency representation. Do not default to EUR based on locale.

The source `Total`, `Quantity`, `VatPercentage`, `Price` and `TotalPrice` are
floating-point (`double`) values. Before import, define a deterministic
decimal conversion and reconcile line totals to document totals; reject
non-reconciling documents instead of silently rounding. Confirm date-only
conversion from source `datetime(6)` and inspect metadata JSON shape using a
privacy-preserving structural check. Confirm the intended source-system name
and source-ID normalization before the first insert.

## Transaction, volume and recovery

No byte-size totals or WAL estimates were established by the schema-only
inspection. Before scheduling import, statically inventory selected unique PDF
byte lengths and sum them, then assess available database storage, WAL
retention/replication capacity, backup impact, transaction duration and API
timeouts with the operations owner. `bytea` stores PDF contents in PostgreSQL;
the actual storage and WAL cost depends on the selected PDF bytes and database
configuration and is not quantified here.

Once source mapping, currency, size and operational limits are approved, the
whole 809-document batch should run in one transaction so the archive is
either complete or absent. Stage/validate candidate mappings before writes;
within the transaction verify the target tenant exists, enforce the unique
source key, compare existing rows on retries, insert only the specified 809
documents, and verify counts/status/hash totals before commit. Any unexpected
tenant, source-key, payload, PDF, or reconciliation result aborts the
transaction. The 18 unassociated PDFs are never staged for insertion.

Before commit, rollback the transaction to undo a failed or rejected import.
After commit, do not edit or delete append-only rows; use an approved additive
forward-fix design (which may require a separately reviewed correction
relation/migration) and preserve the original record. The current schema does
not itself define such a correction relation, so post-commit correction
handling remains an open design item.

## Migration and validation limits

The migration uses quoted PascalCase column names to match EF-style entities
and dynamically supports either existing tenant key casing (`Id` or `id`),
with `ON DELETE RESTRICT`. `CREATE TABLE IF NOT EXISTS`, indexes and guarded FK
creation are idempotent for the expected clean schema. It adds no backfill and
no permission changes. It has not been applied or executed against any
database; SQL syntax and EF model compatibility remain to be verified in an
approved isolated migration environment before release.

Open validation before import/release: verify tenant existence through an
approved environment; validate JSON encodings and snapshot provenance; settle
currency and decimal reconciliation; confirm source status preservation and
source ID mapping; measure selected PDF size/WAL implications; confirm
PostgreSQL and Npgsql/EF type/index mapping; define a correction relation for
post-commit errors; and implement/verify server-side `billing.read` tenant
scoping and PDF hash checks. No tests, SQL execution, database connection,
migration application, data import or file import were performed for this
draft.
