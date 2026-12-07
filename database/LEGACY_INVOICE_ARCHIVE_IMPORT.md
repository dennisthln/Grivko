# Legacy invoice archive import runbook

## Scope and evidence

This branch contains the `legacy_invoice_archive` schema migration, EF mapping,
read-only list/detail/PDF API endpoints, archive UI, and a dry-run-first
importer for the confirmed tenant `74fe500e-25af-4127-b80b-4be327c21d3c`. The
implementation does not create or modify native invoices, payments, customers,
permissions, or existing rows. The importer is present but has not been run;
the migration has not been applied, and any actual import requires separate
explicit review and approval.

The local `ninjaofficev2_test.sql` dump was inspected offline and statically.
Only table definitions and column names/types were emitted during inspection;
no customer or invoice values, raw rows, or credentials were included here.
The relevant source tables are `Documents`, `customers`, `document_rows`, and
`document_items`. Their schema contains document number, date, type, status,
total, customer reference and customer metadata; customer name/contact fields;
and line position/type/content/item reference plus item name, quantity, unit,
VAT percentage, price and total price.

The exact source allowlist is `INVOICE` (786 rows), `INVOICE_REMINDER` (17),
and `INVOICE_CANCELLATION` (6), for 809 of 821 source documents. `OFFER` (8)
and `ORDER` (4) are excluded. These counts come from the `Documents.Type`
column in the supplied dump. `SourceDocumentType` stores this exact source value
as a distinct archive field and is exposed by list/detail APIs and the archive
type filter; reminders and cancellations are never reclassified as ordinary
invoices. The source statuses contain no identifiable draft
or concept markers in those allowlisted classes. Unknown Type values, duplicate
source IDs, invalid rows, or draft markers stop apply and appear as aggregate
review blockers. An earlier PDF inventory used filename-number assumptions;
its counts are not valid for this importer. Recompute inventory using each
PDF basename with only `.pdf` removed and an exact parse to `Documents.Id`.
That inventory was not performed here because the remote PDF origin is outside
the permitted implementation scope. The SQL dump contains no PDF byte/content
column or PDF file table, so a separately staged and approved local file source
is required. It does contain `PdfRenderTokens` with an opaque `MetaData` field,
which does not provide PDF bytes. The source has six generically cancelled documents and five unclassified status classes with counts 772, 25,
3, 2 and 1. Preserve every original status as supplied without mapping it to
native invoice lifecycle semantics or printing its literal value.

## Implemented schema and read behavior

`database/migrations/0033_legacy_invoice_archive.sql` creates a standalone
table with a restrictive tenant FK, and a unique key on tenant, source system
and source document ID for idempotent identity. It carries source invoice
number/date, required `SourceDocumentType` constrained to the exact source
allowlist, status, nullable currency, precise total plus its original lexical
token, JSONB customer and line snapshots, a nullable source payment metadata
snapshot, line reconciliation and source validation markers, nullable PDF
bytes and SHA-256, and an explicit PDF match status. The EF mapping includes
these fields. It has tenant-scoped date, source-type, status, number and
PDF-status indexes,
JSONB GIN indexes for containment predicates, and B-tree expression indexes
for case-insensitive prefix search. There is deliberately no `CustomerId`,
native invoice FK, or customer creation path.

The GET browse/detail/PDF endpoints are implemented in
`backend/src/Workshop.Api/Api/LegacyInvoiceArchiveEndpoints.cs` and documented
in `backend/docs/LEGACY_INVOICE_ARCHIVE_API.md`. They authorize with the
existing `billing.read` permission and derive tenant scope from the server-side
membership context; the migration adds no permission or role grants. List and
detail responses preserve `SourceDocumentType`, and list filtering accepts an
exact source-type value from the allowlist. PDF responses require present bytes
and a verified hash; unresolved records return metadata and match status
without PDF bytes. The archive UI displays and filters by source document type.
These code paths have not been built or tested, and their runtime behavior has
not been verified against a database.

`SourcePaymentSnapshotJson` is historical source metadata only. It holds only
the normalized source fields `IsPaid` (boolean or JSON null), `PaymentType`
(string or JSON null), and `PaymentDeadline` (string or JSON null); absent
source keys remain absent, and the column is NULL if none of these fields is
present. It excludes payment text and notes. It does not create actual payment
events, derive or aggregate Grivko payment status, post money, or affect any
balance. The original source status remains separately preserved in
`SourceStatus` unchanged.

### Search contract

The requested search is a case-insensitive, literal prefix search within the
tenant selected by the server-side membership context. It searches
`InvoiceNumber` and only the customer snapshot's first name, last name and
company fields (both observed key casings: `FirstName`/`firstName`,
`LastName`/`lastName`, `CompanyName`/`company`). It does not search email,
street, notes, vehicle data, or other snapshot PII. A query prefix matches
when any one of those complete fields starts with that prefix; arbitrary
substring and token-anywhere matching are not promised.

The migration indexes `TenantId` plus `lower(InvoiceNumber)` and each
`lower(COALESCE(snapshot PascalCase key, snapshot camelCase key, ''))` using
`text_pattern_ops`. The query must use those same expressions, include the
tenant equality predicate in every request, lowercase the trimmed prefix using
the database collation, escape `\\`, `%`, and `_`, append `%`, then bind that
parameter as the LIKE pattern (with `ESCAPE E'\\'`). For example, each
indexed expression is compared as `expression LIKE :pattern ESCAPE E'\\'`;
the SQL itself is parameterized. This provides prefix matching without SQL
wildcard injection or a database extension. The JSONB `jsonb_path_ops` GIN indexes support
containment (`@>`) filters only; they do not accelerate arbitrary substring
search and are not used by this prefix contract.

Rows are append-only: database triggers reject UPDATE, DELETE and TRUNCATE.
The importer should treat a retry with the same tenant/source key and
identical canonical payload as already imported. If the key exists but any
source data or content hash differs, abort the complete import and investigate;
never overwrite the archived row or silently accept divergent input. Under the
importer policy, any second PDF candidate for a source ID is a review blocker
and is never resolved by choosing or deduplicating candidates. Missing
candidates use `no_filename_match`.

## Source mapping and blockers

Schema definitions identify the exact sources: `Documents.Number` (nullable
varchar), `Documents.Date` (datetime(6)), `Documents.Status` (longtext), and
`Documents.Total` (double). The migration stores `InvoiceDate` as
`timestamp without time zone` to retain the source datetime and microseconds;
presentation can display its date portion without changing the stored value.
`SourceStatus` is `text`, so the source's `longtext` values are not constrained
by an invented maximum length. The document-level `CustomerMetaData` is the
customer snapshot source: all 821 values parse as JSON objects with customer
field keys; it is structurally a document snapshot, though the dump does not
prove when that snapshot was captured. Do not substitute current `customers`
rows for it. `document_rows.DocumentId` references `Documents.Id`, and
`document_rows.ItemId` references `document_items.Id`; line snapshots come
from `document_rows` position/type/content and `document_items` name/quantity/
unit/VAT/price/total fields. These relationships have declared FKs in the
dump. Preserve source line ordering and source lexical numeric tokens. No
native customer or invoice IDs are stored as archive FKs.

Structural JSON inspection found `Documents.MetaData`: 819 valid objects and
2 invalid values; `CustomerMetaData`: 821 valid objects; and
`CustomerObjectMetaData`: 455 valid objects and 366 NULLs. `Settings.Value`
has 2 valid JSON scalars and 20 invalid values, with no object keys. No JSON
field name indicates currency, tax/VAT, discount, service date, or PDF content.
The metadata keys include invoice linkage/layout/payment/notes fields, while
the customer snapshot keys are name/address/contact/country fields and the
vehicle snapshot keys are vehicle identity/description/mileage/timestamp
fields. There is no explicit PDF or invoice-issue-time snapshot field; the
document date is in `Documents.Date`. Non-personal country-code fields contain
ISO alpha-2 codes `DE` (803 occurrences) and `NL` (2 occurrences); no currency
code appears under a currency key.

Both malformed `Documents.MetaData` rows are allowlisted `INVOICE` documents.
Static inspection confirmed that each has every required header field, a valid
object-valued `CustomerMetaData`, and 13 linked line rows with no dangling item
references or missing required item fields. Because `MetaData` is only used to
derive the optional payment projection, the importer preserves these rows with
a NULL payment snapshot and the source-validation flag
`invalid_source_metadata_json_payment_snapshot_unavailable`. This is accepted
only when exactly two malformed metadata rows are found and both have Type
`INVOICE`; a different count or type is an apply blocker.

The structural key/type inventory is recursive and reports per-field
occurrences, never field values:

| JSON source | Key paths and JSON type frequencies |
|---|---|
| `Settings.Value` | No object keys; 2 JSON integers and 20 invalid JSON values. |
| `Documents.MetaData` | `DocumentLayout`: object 448/null 7; `DocumentLayout.Closing` and `.Introduction`: string 448 each; `Payment`: object 441/null 14; `Payment.IsPaid`: boolean 436; `Payment.PaymentDeadline`: string 441; `Payment.PaymentText`: string 436; `Payment.PaymentType`: string 4/null 1; `Notes`: null 127/string 4; `displayReviewContainer`: boolean 344; `dunningLevel`: string 1; `invoice_id`: string 17; `layout`: object 323; `layout.closing`: string 320/null 3; `layout.introduction`: string 321/null 2; `notes`: null 5/string 7; `paymentDeadline`: string 153; `paymentType`: string 337; `payment_deadline`: string 15; `reminder_level`: number 15; `cancellation_document_id`: string 2. |
| `Documents.CustomerMetaData` | Pascal-case variant (455 objects): `City`, `Country`, `FirstName`, `HouseNumber`, `LastName`, `Postcode`, `Salutation`, `Street` are strings 455 each; `CompanyName` is null 438/string 17. Lower-case variant (366 objects): `city`, `firstName`, `houseNumber`, `lastName`, `number`, `postcode`, `salutation`, `street` are strings 366 each; `country` is string 350; `company` is null 347/string 19; `email` is null 266/string 100. |
| `Documents.CustomerObjectMetaData` | Pascal-case keys: `Brand`, `CreatedAt`, `Fin`, `Id`, `LicensePlate`, `Model`, `UpdatedAt` are strings 229 each; `Customer` is null 229; `CustomerId` string 229; `Documents` array 229; `FirstRegistration` and `NextTechnicalInspection` null 229 each; `LastMileage` null 207; `Mileage` number 121/string 108. Lower-case keys: `brand`, `fin`, `model` are strings 226 each; `licensePlate` string 225; `mileage` string 224/null 2. |

The requested source payment fields are structurally usable in
`Documents.MetaData`: `Payment.IsPaid` is boolean 436 times;
`Payment.PaymentType` is string 4 times and null once; `paymentType` is string
337 times; `Payment.PaymentDeadline` is string 441 times; `paymentDeadline` is
string 153 times; and `payment_deadline` is string 15 times. Normalize these
variants into the three-field `SourcePaymentSnapshotJson` contract above;
preserve explicit nulls and omit fields absent from a source object. Do not
copy `PaymentText` or `Notes` into this source payment projection. For aliases,
prefer a present nested `Payment` key (including explicit null), then the
camel-case key, then the snake-case deadline key; if multiple aliases are
present and disagree, flag the source record and stop rather than silently
choosing a value.

`MetaData` also has nullable layout/payment fields as detailed above; the key
inventory has no `Currency`, tax/VAT, discount, service-date, PDF, or explicit
invoice-issue/snapshot-time key. The date field is the typed source column
`Documents.Date`, outside these JSON objects.

The source has no currency field or currency key. Store `Currency` as NULL to
mean unknown and never infer EUR from locale or tenant settings. None of the
four audited JSON fields contains a PDF key or invoice-issue-time snapshot;
the opaque render-token metadata is not evidence of archived PDF content. The
prior PDF inventory does not establish an importable mapping. A new local
inventory must match exact PDF basename stems to `Documents.Id`; no previous
filename-number count is accepted as evidence.

### Numeric precision and reconciliation

The scale distribution below was measured from the lexical numeric tokens in
the dump. It counts fractional decimal places only; exponent notation did not
occur. `Documents.Total` has scales 0: 89, 1: 148, 2: 572 (809 total); linked
`document_items.Price` has 0: 408, 1: 2161, 2: 1289, 3: 1 (3,859 total); and
linked `document_items.TotalPrice` has 0: 555, 1: 1,566, 2: 1,594, 3: 59,
14: 23, 15: 45, 16: 17 (3,859 total). The maximum integer part is four digits
and the maximum coefficient length is 17 digits. Therefore `numeric(18,2)` is
not lossless: line totals use as many as 16 decimal places. The migration uses
`numeric(20,16)` for the typed header total, which covers the observed four
integer plus sixteen fractional digits, and also retains `SourceTotalLexical`
as text. Store line numeric tokens as strings inside the JSONB line snapshot
to preserve their original lexical form; do not round or alter archived
header/line values. Rounding is used only to calculate a separate reconciliation
marker: round each line total and header total to cents using ROUND_HALF_UP,
then compare the rounded line sum with the rounded header.

That deterministic comparison gives 774 `matched`, 16 `mismatch`, and 19
`no_numeric_positions`. The mismatch class overlaps neither the six generic
cancelled documents nor the six documents with negative header totals. The
no-numeric-position class overlaps no cancelled documents and includes two
negative header totals. No missing or invalid document totals or linked item
numeric fields were observed. Six header totals are negative; among linked
items, eight `TotalPrice` and eight `Price` values are negative, while
`Quantity` and `VatPercentage` have no negative values. Header negatives and
negative line values remain signed and unchanged; preserve generic cancelled
status exactly as sourced.
Set `LineReconciliationStatus` to one of the three class names above and use
`SourceValidationFlagsJson` for independent flags such as generic cancelled
status, negative header/line amount, or source anomaly. These are annotations,
not corrections.

Confirm source-system name and ID normalization before import. Keep invalid
metadata as source-validation flags rather than inventing fields or repairing
source values.

## Transaction, volume and recovery

No byte-size totals or WAL estimates were established by the schema-only
inspection. Before scheduling import, statically inventory selected unique PDF
byte lengths and sum them, then assess available database storage, WAL
retention/replication capacity, backup impact, transaction duration and API
timeouts with the operations owner. `bytea` stores PDF contents in PostgreSQL;
the actual storage and WAL cost depends on the selected PDF bytes and database
configuration and is not quantified here.

Once source mapping, separately available PDF files, size and operational limits are approved, the
whole 809-document batch should run in one transaction so the archive is
either complete or absent. Stage/validate candidate mappings before writes;
within the transaction verify the target tenant exists, enforce the unique
source key, compare existing rows on retries, insert only the specified 809
documents, and verify counts/status/hash totals before commit. Any unexpected
tenant, source-key, payload, PDF, or reconciliation result aborts the
transaction. PDFs without an exact allowlisted source ID are never staged for
insertion. A multiple-candidate source ID is a review blocker and stops apply.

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
approved environment; validate metadata and snapshot provenance; stage the
separately approved PDF source and run the exact-Document.Id preflight; confirm
source status/type preservation and source ID mapping; measure selected PDF
size/WAL implications; verify PostgreSQL and Npgsql/EF migration compatibility;
and exercise the implemented `billing.read` tenant scoping, UI, and PDF hash
checks in an approved test environment. Define an additive correction relation
for post-commit errors before any import. No tests, builds, SQL execution,
database connection, migration application, data import or file import were
performed for this work.


## Importer operation and safeguards

`tools/ninjaoffice_legacy_invoice_import.py` reads the supplied MySQL dump and a
separately staged local PDF directory. It defaults to a read-only dry run and
prints only aggregate source counts by source document type, PDF counts/bytes, reconciliation totals,
and issue counts. It never prints customer data, source IDs, filenames, hashes,
or PDF contents. PDF filenames are matched solely by exact `Documents.Id`;
invoice-number matching, normalization, and fuzzy matching are not performed.
The source Type is copied to required `SourceDocumentType` and stays distinct
through list/detail APIs and the archive type filter. The two malformed
optional metadata values are represented with a NULL payment snapshot and
validation flag as described above; any changed malformed-row inventory blocks
apply.
Only files with the literal `.pdf` extension are considered. Files linked to
excluded source types are ignored. Missing PDFs remain in scope with
`no_filename_match`; multiple candidates, invalid/corrupt PDF bytes, duplicate
source IDs, invalid source rows, and ambiguous Type values are blockers.
`pypdf` must be available at runtime to validate candidate PDF structure; when
it is absent, any matching candidate produces a blocker.

The exact-ID PDF inventory and preflight are pending: they must be run only
after the PDF folder is separately approved and staged locally. The remote PDF
folder was not accessed for this implementation. The dry run is then invoked
as:

```sh
python3 tools/ninjaoffice_legacy_invoice_import.py \
  --source /Users/dennis/Downloads/ninjaofficev2_test.sql \
  --pdf-dir /path/to/approved/local/pdf-archive
```

Apply mode is deliberately separate and requires the exact tenant argument,
hidden runtime prompts for the PostgreSQL connection string and typed phrase,
and a blocker-free preflight:

```sh
python3 tools/ninjaoffice_legacy_invoice_import.py \
  --source /Users/dennis/Downloads/ninjaofficev2_test.sql \
  --pdf-dir /path/to/approved/local/pdf-archive \
  --apply --tenant-id 74fe500e-25af-4127-b80b-4be327c21d3c
```

The operator must enter `IMPORT NINJAOFFICE ARCHIVE TO DEMO TENANT` at the
confirmation prompt. This typed gate does not replace separate explicit review
and approval of the concrete import. Apply requires `psycopg` in the runtime
environment and uses one transaction. Each key is
`(TenantId, SourceSystem, SourceDocumentId)`.
An identical existing row is counted as a no-op; any differing field or PDF
hash aborts and rolls back the full transaction. Rows are never updated or
deleted. A failed transaction can be retried after resolving its cause; an
already committed identical batch is a no-op. A divergent committed row
requires investigation and an approved additive correction design; this tool
never repairs it. No apply, database connection, remote PDF access, migration,
or deployment was performed during implementation.
