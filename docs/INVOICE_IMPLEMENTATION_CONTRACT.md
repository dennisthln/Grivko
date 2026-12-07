# Invoice only expansion: implementation contract

Status: technical/product contract for review, not legal certification. Scope excludes POS/register, TSE, DSFinV-K and any cash drawer or cash ledger; a separate external register remains authoritative for its own cash operations. No code, tests, build, database access, production access, secrets or migrations were executed for this report.

## Evidence and current baseline

The dispatched task refers to completed frontend, backend and DBA audits, but no audit reports were present in this checkout. This contract therefore uses repository evidence available here and flags that limitation for the coordinator. Current baseline: Nuxt `web/pages/invoices.vue` expects invoice enums Draft/Finalized/Cancelled, requires each line to have an arbitrary 0–100 tax rate, creates/updates drafts, finalizes, records payments, and fetches PDFs. ASP.NET Core has `Invoice`, `InvoiceItem`, and `Payment`, billing commands and endpoints under `/api/v1/invoices`; permission codes are `billing.read` / `billing.manage`. `database/migrations/0030_invoice_expansion.sql` adds seller/recipient JSON snapshots and tenant/year invoice number counters. `InvoicePdfService` currently renders the PDF on demand, while the current schema has only aggregate invoice totals and no artifact, tax-treatment, service-period, correction, advance-payment, or payment-reversal model. Verify these statements against the audits before implementation.

## Official rule set applied

- UStG §14(4) requires supplier and recipient full names/addresses; supplier tax number or VAT ID; issue date; unique sequential invoice number; quantity/type or scope/nature; service/delivery date; consideration grouped by rates/exemptions including agreed reductions; applicable rate and tax amount or exemption notice. §14(5) governs advance consideration and deduction of invoiced advance consideration/tax from a final invoice. §14(1) defines structured e-invoice and §14(3) requires authenticity, integrity and readability. [UStG §14](https://www.gesetze-im-internet.de/ustg_1980/__14.html)
- UStDV §33 allows simplified data for total amounts at most EUR 250, subject to exclusions; this product should still emit the full data set uniformly, and must not silently classify an invoice as eligible for the exception. [UStDV §33](https://www.gesetze-im-internet.de/ustdv_1980/__33.html)
- UStG §14b currently sets eight-year invoice retention, beginning at end of issue calendar year; §147 AO may independently affect periods. Retention must be policy-driven and reviewed for each artifact class, not hard-coded as a universal deletion date. [UStG §14b](https://www.gesetze-im-internet.de/ustg_1980/__14b.html)
- AO §146(1),(4),(5) calls for complete, correct, timely, ordered records and preservation of original content/change history; §146(5) requires continued availability, readability and data access. [AO §146](https://www.gesetze-im-internet.de/ao_1977/__146.html)
- The 14 July 2025 GoBD update recognizes that a billing system need not persist a PDF image if it can reproduce an identical copy on demand under the stated conditions; it also clarifies preservation of structured e-invoice data and machine-readable audit access. This contract exceeds that minimum by retaining the exact issued PDF and XML for reproducibility and evidential integrity. [BMF GoBD second amendment (2025)](https://www.bundesfinanzministerium.de/Content/DE/Downloads/BMF_Schreiben/Weitere_Steuerthemen/Abgabenordnung/2025-07-14-GoBD-2-aenderung.pdf?__blob=publicationFile&v=4)

These sources establish technical requirements only; applicability, tax treatment, retention exceptions and customer obligations require tax/legal review.

## Release stages

### Release 1: compliant invoice lifecycle, PDF only

1. Tenant billing profile and immutable seller snapshot; customer recipient snapshot; three selectable server-owned PDF templates (`Classic`, `Compact`, `Workshop`). Template changes affect drafts/previews only. All three render the identical mandatory content and tax breakdown; templates cannot suppress required data.
2. Draft create/edit/preview; explicit tax treatment and service dates; discounts; line/tax-rate breakdown; validate completeness before finalization.
3. Atomic finalization assigns unique tenant sequence, freezes invoice content/snapshots and stores exact PDF bytes, SHA-256, media type, byte count and render/template version. Finalized artifact is download-only.
4. Corrections as separate linked documents; advance and final invoice relationships and settlement allocation; append-only actual receipt and reversal history.
5. Search/detail, artifact retrieval and machine-readable audit export. Permission-bound tenant isolation, idempotency and audit events.

### Release 1.1: structured e-invoices

Generate EN 16931-compliant CII (recommended initial syntax) XML from the frozen canonical snapshot, validate against pinned official EN 16931 syntax/schema and applicable Schematron/CIUS rules locally, persist exact XML plus validator/version/result, and expose download. No external SaaS/API. Include a self-contained validation CLI/library in the existing backend deployment, pin versions/checksums and update through reviewed dependency changes. Do not label an output compliant until all mandatory rule sets pass. PDF remains a separate human-readable rendition unless a later, separately approved hybrid profile is introduced. Capability and recipient delivery method must be selected per invoice; do not imply that PDF is an e-invoice. Delivery/transmission is out of scope unless explicitly added.

### Release 2: optional advanced profiles

Only after product/tax review: additional tax jurisdictions/treatments, hybrid ZUGFeRD, cross-border/reverse-charge cases, recurring billing, accountant export formats, external delivery channels. These are not implied by Release 1.

## Canonical data model

Use decimal amounts at currency precision; ISO 4217 currency (initially EUR only unless product decision expands); `DateOnly` for legal dates and UTC timestamp for events; no floating-point arithmetic. Persist calculation inputs and calculated totals. Rounding algorithm and aggregation level are an unresolved tax-policy decision; do not adopt existing UI's independent per-line rounding without approval.

- `Invoice`: `Id`, `TenantId`, `CustomerId`, nullable `WorkOrderId`; `Kind` (`Standard`, `Advance`, `Final`, `Correction`, `CreditNote`, `DebitNote`); `Status` (`Draft`, `Finalized`, `VoidByCorrection`); `InvoiceNumber` nullable until finalization; `IssueDate`, service date (`ServiceDate` or inclusive `ServicePeriodStart/End`, exactly one form); `Currency`; `SellerSnapshotJson`, `RecipientSnapshotJson`, `TaxProfileSnapshotJson`; `TemplateKey` (`Classic|Compact|Workshop`), template/render version; `Notes`; net/tax/gross amounts; `OriginalInvoiceId` and correction reason; `RelatedAdvanceInvoiceId`/settlement allocation rows; `FinalizedAt`, `FinalizedBy`, `RowVersion`.
- `InvoiceItem`: `Id`, type, description, quantity, unit, unit net price; `DiscountKind` (`None`, `Percent`, `Amount`), discount value and computed discount; `TaxCategory` and explicit treatment; tax rate nullable only for exemption/zero category with a reason; net/tax/gross. Validate line discounts never exceed base. All persisted/API monetary magnitudes, including item values and invoice `TaxableBasis`, `Discount`, `Tax`, and `Gross`, are nonnegative; negative user-supplied amounts are rejected and never clamped, absolutized, or otherwise normalized.
- `InvoiceTaxTreatment`: `TaxRegime` (`Standard`, `SmallBusiness19`, `Exempt`, `ReverseCharge`, `OtherApproved`); effective-date and evidence fields for tenant profile; each item carries `TaxCategory` (`StandardRate`, `ReducedRate`, `ZeroRated`, `Exempt`, `ReverseCharge`, `SmallBusiness19`) plus nullable rate and mandatory statutory reason/code for non-standard. §19 wording is configurable/versioned and selected only by an authorized user; do not infer §19 from customer type, zero rate, or missing VAT ID. A tenant profile with no approved tax regime is `Unconfigured`; invoice finalization is blocked. No 19% default.
- `InvoiceTaxSummary`: derived and frozen groups by tax category, exemption reason and exact rate: taxable basis, discount allocation, tax amount, gross amount. Display bases and tax totals by each rate/exemption; never combine distinct treatments into one tax line.
- `InvoiceArtifact`: invoice ID, format (`Pdf`, `En16931CiiXml`), immutable object key, SHA-256, byte length, MIME, creation timestamp, generator/version, validation status/ruleset version. Upload/write once; never overwrite. Verify hash on retrieval; unauthorized or missing artifact is an error, never silently regenerate a finalized invoice.
- `InvoiceRelation`: source/target invoice and relation (`Corrects`, `Credits`, `Debits`, `SettlesAdvance`, `SettledByFinal`). Enforce same tenant and allowed graph; no cycles; correction must reference finalized original and preserve it.
- `InvoiceSettlement`: final invoice, advance invoice, allocated amount and allocated tax by rate/category. Allocation must not exceed residual billed amount nor advance remaining balance; transactionally prevents double settlement.
- `PaymentEvent`: append-only `Receipt` or `Reversal`, invoice, amount positive, date/time, method enum, external reference, actor, reason, idempotency key and optional reversal-of-event FK. Reversal is a new compensating event, never edit/delete. `PaidTotal` is derived from signed event sum, distinct from advances invoiced/settled. Payments are actual receipt records, not planned installments.
- `InvoiceAuditEvent`: append-only event ID, tenant, actor, timestamp, correlation ID, action, resource ID, before/after hashes and safe structured diff; avoid logging unnecessary personal data. Include draft edits, finalization, artifact generation/validation/download/export, correction links, receipt/reversal, profile/template changes and failed authorization where policy requires.

Draft numbering should remain null; reserved/void number behavior is a policy decision. At finalization allocate within one transaction using tenant/year counter and a unique `(TenantId, InvoiceNumber)` constraint. The numbering scheme and year basis (issue date vs finalization date) require product decision; default proposal is tenant-local monotonically increasing sequence scoped by calendar year of issue date, with an explicit visible prefix, no number reuse, and auditable void gaps.

## API contract (`/api/v1`)

Use existing REST conventions, UUIDs, tenant from authenticated server context only, consistent `ProblemDetails` envelope `{type,title,status,code,traceId,errors?}`; never accept tenant ID from body. Writes accept `Idempotency-Key` (UUID/token, scoped by tenant+principal+operation, request hash and stored response); same key/same body returns original result, same key/different body is `409 IDEMPOTENCY_KEY_REUSED`.

- `GET /billing/profile` → `BillingProfileDto`; `PUT /billing/profile` → validated seller identity/address, tax number or VAT ID (at least one), tax regime and effective date. Deny setting tax profiles to unauthorized roles.
- `GET /billing/templates` → exactly three active template metadata entries and preview capability.
- `GET /invoices?search=&status=&kind=&paymentStatus=&from=&to=&page=&pageSize=` → paginated tenant-scoped summaries.
- `POST /invoices` `{customerId,workOrderId?,kind,issueDate?,serviceDate?,servicePeriodStart?,servicePeriodEnd?,currency,templateKey,notes?,items[],originalInvoiceId?,reason?}` → `201 InvoiceDto` draft. Do not allow client-supplied totals or snapshots.
- `GET /invoices/{id}` → full DTO and computed tax summary, relations, settlement and payment balance.
- `PUT /invoices/{id}` `{expectedVersion,recipient overrides?,service fields,templateKey,notes,items[]}` → update draft only; `409 VERSION_CONFLICT` on stale version.
- `POST /invoices/{id}/preview` `{templateKey?}` → PDF preview bytes, explicitly watermarked `ENTWURF / NICHT FINAL`; no sequence or artifact persistence.
- `POST /invoices/{id}/finalize` `{expectedVersion}` → atomic `200 InvoiceDto` with number, immutable snapshot and persisted PDF; optional XML is not implied by PDF release.
- `POST /invoices/{id}/corrections` `{kind:Correction|CreditNote|DebitNote,issueDate,reason,items[],service fields,templateKey}` → new draft linked to original; finalization separate. Preserve original and never mutate it.
- `POST /invoices/{id}/settlements` `{advanceInvoiceId,amount,allocationsByTaxGroup[]}` → append allocation; only valid for a final invoice draft; validate same customer/tenant/currency and tax-group allocation.
- `POST /invoices/{id}/payments` `{amount,receivedAt,method,externalReference?,note?}` → append actual receipt event; no overpayment by default; `201` event plus balance.
- `POST /invoices/{id}/payments/{eventId}/reversals` `{reason,amount?}` → full reversal only in first release; partial reversals require approved accounting design. New event, idempotent.
- `GET /invoices/{id}/payments` → chronological events, including reversals and running balance.
- `GET /invoices/{id}/artifacts/{format}` → exact stored bytes, hash/ETag, content disposition. Finalized PDF is never rendered on request.
- Release 1.1: `POST /invoices/{id}/einvoice/validate` → validation report; `GET /invoices/{id}/artifacts/en16931-cii-xml`; XML artifact generation from immutable snapshot, no overwrite.
- `GET /billing/audit?from=&to=&entityId=&cursor=` → paged audit export metadata/events with strict tenant scoping; `GET /billing/exports/invoices?from=&to=&format=csv|jsonl` → read-only structured export, permission-checked and audit-logged. Provide hashes and artifacts manifest; don't claim this is a complete GoBD data carrier or GDPdU/DSFinV-K export.

DTO enums serialize as stable strings, not C# ordinal integers. Dates use `YYYY-MM-DD`; timestamps RFC3339 UTC; money decimal string or JSON number with documented exact decimal handling. No API accepts tax rate as an unqualified free number: category plus explicit rate/reason required.

## Validation and safe behavior

- Before finalization require complete seller/recipient legal name and postal address; supplier tax number or VAT ID; issue date; assigned unique invoice number; qualifying item text/quantity; service date or period; tax-group basis, rate and amount or approved exemption wording; currency; applicable payment/advance details; and a supported template.
- Profile is unconfigured until a user explicitly configures verified regime. Block finalization when seller's applicable regime, exemption reason, rate/category, rounding policy, customer legal entity/address, service date, or required tax identifiers are missing/ambiguous. Do not guess standard rate, §19, exemption, VAT ID, tax jurisdiction or invoice recipient from customer data.
- Standard-rate whitelist must be versioned/effective-dated by tax policy; do not hard-code today's German rates as universal. Tax calculations are server-authoritative; validate sums and max precision/amount. Reject unsupported tax cases with `422 TAX_TREATMENT_UNSUPPORTED`.
- Service date required; permit one exact date or a closed period (`start <= end`); no silently substituting issue date. Discounts must be explicit, included in taxable bases and correctly allocated across rates; retain the pre-discount amount and agreed reduction in snapshot.
- Finalize is atomic and race-safe; every output deterministically derived from frozen snapshot. PDF and XML bytes are content-addressed/checksummed. If renderer fails, rollback finalization/number assignment, or retain an auditable void number only if policy explicitly chooses that behavior. Never return success if artifact persistence failed.
- Corrections, credit notes and debit notes get their own sequential number and issue date and reference the original number/date; originals remain unchanged. `VoidByCorrection` is a derived status only if fully corrected; partial corrections leave original open for remaining balance. “Gutschrift” as a customer-issued self-billing document is distinct from a credit note and is out of scope.
- **Binding amount semantics:** API and database monetary columns for `TaxableBasis`, `Discount`, `Tax`, `Gross`, line quantity/price/discount/net/tax/gross and stored totals are nonnegative magnitudes, enforced by request validation and database check constraints. Reject negative user inputs with a field-level validation error; do not silently take absolute values, clamp to zero, or reinterpret a negative as a document direction. Credits and debits are represented by `DocumentType` plus the original-document relationship: `CreditNote` reduces the original's outstanding reference balance, `DebitNote` increases it, and `Replacement` (where supported) has separate positive-amount semantics and must not be encoded as a negative correction. Any signed impact shown in PDF/API is a derived presentation field (`+`/`−`) calculated from document type and original relationship; it is not the stored amount and is never accepted as writable input. This rule must remain compatible with migration 0031's positive magnitude columns/constraints; do not alter or apply that migration as part of this contract amendment.
- Advance invoice is a legally issued invoice for advance consideration; payment receipt is separate. Final invoice references advance invoices and explicitly deducts invoiced/received advance amounts and corresponding tax by tax group. Payment installments are planned schedule rows only if separately approved; they never alter paid amount. The current UI's payment entry is actual receipt only.
- Never delete issued invoice, artifact, receipt, reversal, or audit event. Store snapshots and exact file bytes in tenant-isolated storage with backup, integrity verification, access logs and retention/legal-hold controls. Privacy erasure must follow documented legal review and preserve required records, not silently rewrite issued documents.

## Permissions and errors

Keep `billing.read` for view/download; split `billing.draft.manage`, `billing.finalize`, `billing.payment.record`, `billing.payment.reverse`, `billing.profile.manage`, `billing.export`, `billing.audit.read` before rollout. Default grant only to explicitly designated owner/admin roles after review; no broad role migration by assumption. Every operation checks tenant membership, object tenant, permission and customer/work-order tenant in server queries.

Error codes: `422 BILLING_PROFILE_INCOMPLETE`, `422 INVOICE_REQUIRED_FIELD_MISSING`, `422 TAX_TREATMENT_UNSUPPORTED`, `422 TAX_EXEMPTION_REASON_REQUIRED`, `422 SERVICE_DATE_REQUIRED`, `422 INVALID_DISCOUNT`, `422 AMOUNT_PRECISION_EXCEEDED`, `422 TEMPLATE_UNAVAILABLE`, `422 ADVANCE_ALLOCATION_INVALID`; `409 INVOICE_NOT_DRAFT`, `409 INVOICE_ALREADY_FINALIZED`, `409 VERSION_CONFLICT`, `409 INVOICE_NUMBER_CONFLICT`, `409 IDEMPOTENCY_KEY_REUSED`, `409 PAYMENT_OVERPAYMENT`, `409 PAYMENT_ALREADY_REVERSED`, `409 CORRECTION_RELATION_INVALID`; `404` for inaccessible/cross-tenant object (avoid disclosure), `403` for missing permission, `503 ARTIFACT_STORAGE_UNAVAILABLE`, `422 EINVOICE_VALIDATION_FAILED` with stable rule IDs but no internal stack/errors. Validation errors include field paths, not sensitive values.

## Migration dependencies and retention

Prepare versioned additive PostgreSQL migrations after the existing `0030_invoice_expansion.sql`; do not execute here. DBA must first reconcile casing/legacy schema path and existing invoice rows, inspect constraints/indexes and migration-runner ordering, and decide nullable/backfill semantics (existing invoices have no historical snapshots per migration comment). Expand tables for profile, invoice fields, line treatment/discount, artifact metadata, relations/settlements, payment events and audit events; add unique tenant numbering, tenant-scoped composite FKs, checks, indexes, immutable/append-only enforcement and row-version concurrency. Do not fabricate historical seller/customer snapshots or claim old on-demand PDFs are exact originals; label legacy records and block correction/e-invoice where the source snapshot cannot be substantiated. Artifact byte storage must use the existing protected document/object-store abstraction if suitable, with metadata in PostgreSQL; do not store large blobs directly without architecture review.

Retention requirements need an approved schedule mapping legal basis/document class to retain-until and legal hold. UStG §14b invoice period is eight years from end of issue year under current statute; other commercial/tax records may have different periods. Ensure retrieval/readability, original structured XML retention and export during the whole applicable period. Record schema/migration versions and artifact hash. Backups and restore must preserve artifact/hash consistency. Retention expiry is not automatic deletion until legal review and tenant policy permit it.

## Product decisions required before implementation

1. Supported seller tax regimes and jurisdictions at launch; exact §19 statutory wording and change-effective policy; which exemptions/reverse-charge situations to support. Safe current choice: onboarding profile must be explicitly configured and reviewed, otherwise finalization unavailable.
2. Tax rate catalog, effective-date source/owner, rounding method (per line vs by rate group), discount allocation method, and tax recalculation rules. Safe choice: no rate defaults, block unsupported cases; make policy version part of immutable snapshot.
3. Invoice numbering format/year basis and behavior for failed finalization/void gaps. Safe proposal above needs approval.
4. What constitutes a final invoice, how advances are allocated/credited by tax category, whether overpayments/refunds or partial payment reversals are supported. Safe initial boundary: explicit allocation; full reversal only; block overpayment.
5. Whether Release 1.1 XML is required at launch for B2B customers, supported syntax/CIUS and applicable validation profile; who updates/pins rulesets; whether delivery is in scope. Release 1 should not advertise e-invoice capability.
6. Three templates' visual identity, logo/bank details, required legal footer and accessible PDF standards. All share same required fields.
7. Artifact storage provider, region, access model, backup/restore SLO, legal hold and retention schedule; migration treatment for existing issued invoices.
8. Role-to-permission assignments, especially finalization, tax profile changes, payment reversal and audit export.
9. Currency, language and customer identification policy, including whether private customers may have only name/address and how missing address is resolved.
10. Whether full “audit/export” is an operational audit trail plus CSV/JSONL or a separately scoped statutory tax-audit export. Do not describe the proposed export as GoBD certification or a complete tax authority export.

## Acceptance criteria

- All three templates render the same frozen legal/tax data; preview clearly says draft; final artifact hash is stable on every retrieval.
- No finalization when tax profile or treatment is missing/unsupported; no implicit §19 or standard VAT assumption.
- Tax summary separates each rate and exemption reason and reconciles exactly to invoice totals under the approved rounding policy.
- Finalized invoice changes only through separately numbered linked documents; original PDF/XML and snapshots remain byte-identical.
- Advance invoice vs actual payment vs scheduled installment are distinguishable; final settlement is by tax category; receipt and reversal history is append-only/idempotent.
- Tenant isolation is enforced for reads, writes, files, search and exports; permissions deny by default.
- Audit and export can retrieve event history and the exact issued artifacts with hashes for the approved retention period.
- Release 1.1 XML passes pinned local schema and business-rule validation; validation failure is explicit; no external SaaS/API is called.
- No claim of legal certification or complete GoBD compliance; tax/legal, DBA migration, security, and product decisions above are reviewed before implementation.
