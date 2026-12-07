# Letter Generator API

OpenAPI exposes the routes below under `/api/v1/letters` and tags them as `Letters`. The route summaries are attached in endpoint metadata; the generated assembly XML comments document the DTO and enum schemas. The sender country policy is deliberately **DE-only**: `LetterSettings` has no persisted country field, so the API presents `sender.countryCode: "DE"` and rejects any other value in settings, create, and update requests. The recipient address `countryCode` is independent and accepts an optional uppercase ISO-3166-1 alpha-2 value.

## Authentication, tenant and permissions

Every route requires authentication and server-resolved tenant context. The tenant ID is never accepted as a request field. Reads require `letters.read`; writes require `letters.manage`. The permission check is membership-scoped and the built-in Owner / Administrator role has these permissions. Module state is read from tenant `letter_settings`; all routes except `GET /module` and `PUT /module` return `409 letters_module_disabled` when disabled.

| Method | Path | Permission | Request / response |
| --- | --- | --- | --- |
| GET | `/module` | `letters.read` | `LetterSettingsDto` |
| PUT | `/module` | `letters.manage` | `LetterSettingsRequest` → `LetterSettingsDto` |
| GET | `/catalog` | `letters.read` | `LetterCatalogDto` |
| GET | `/` | `letters.read` | Optional filters `status`, `customerId`, `workOrderId`, `createdFrom`, `createdTo`, `page`, `pageSize`, `sort`, `order` → `LetterListDto` |
| POST | `/` | `letters.manage` | `LetterCreateRequest` → 201 `LetterDto`, `ETag` |
| GET | `/{id}` | `letters.read` | `LetterDto`, `ETag` |
| POST | `/{id}/adopt` | `letters.manage` | `LegacyAdoptionRequest` → 201 new parent-linked `LetterDto`, `ETag` |
| PUT | `/{id}` | `letters.manage` | Full `LetterUpdateRequest` replacement → `LetterDto`, `ETag` |
| POST | `/{id}/preview` | `letters.read` | `PreviewRequest` → non-persisted `application/pdf` |
| POST | `/{id}/finalize` | `letters.manage` | `FinalizeRequest` → finalized `LetterDto`, `ETag` |
| GET | `/{id}/pdf` | `letters.read` | Stored PDF bytes only (`application/pdf`) |
| POST | `/{id}/cancel` | `letters.manage` | `CancelRequest` → cancelled `LetterDto`, `ETag` |

List bounds: `page` defaults to 1 and must be 1..100000; `pageSize` defaults to 25 and must be 1..100; `sort` is `createdAt` or `finalizedAt`; `order` is `asc` or `desc`; time bounds must be ordered. The list is tenant-scoped.

## DTO fields and validation

- `LetterSettingsRequest`: `enabled`; `sender` (`SenderSnapshotDto`). `companyName` is required (max 240); `countryCode` must be exactly `DE`; sender line max 500, street 300, postal code 30, city 160, phone 100, email 320, HTTPS website 320, tax number 120, bank details 1000, footer 2000, optional PNG/JPEG data URL logo decoded size at most 512 KiB.
- `LetterCreateRequest`: `title`, `template`, `layout`, optional `customerId`/`vehicleId`/`workOrderId`/`parentLetterId`, `recipient`, optional `subject`, `body`, `sender`. `LetterUpdateRequest` has the same mutable fields except `parentLetterId`, plus `expectedVersion`.
- `AddressDto`: optional `name` (240), `company` (240), `street` (300), `postalCode` (30), `city` (160), `countryCode` (uppercase two-letter code), `email` (320). Customer, vehicle and work-order references must exist in the active tenant and agree with work-order / ownership context.
- `RichTextDocumentDto`: `schemaVersion` must be 1; at most 200 blocks and 20,000 total text characters; request JSON maximum depth is 16 and total request maximum is 256 KiB. Only `paragraph` and `list` discriminators are accepted. Paragraphs have `alignment` (`LEFT`, `CENTER`, `RIGHT`) and up to 100 runs; lists have up to 100 items with up to 100 runs per item. A run contains plain `text` of at most 1,000 characters and marks from `BOLD`, `ITALIC`, `UNDERLINE`. HTML, URL-like content, markup, unknown fields, and malformed or non-allowlisted placeholders are rejected.
- `LetterTemplateValue`: `APPOINTMENT_HANDOVER`, `QUESTION_APPROVAL`, `STATUS_PICKUP`, `GENERAL_MESSAGE`. `LetterLayoutValue`: `CLASSIC`, `COMPACT`, `SERVICE_REPORT`; service report requires a work order. `LetterStatusValue`: `DRAFT`, `FINALIZED`, `CANCELLED`.
- `PreviewRequest` and `FinalizeRequest`: `expectedVersion`. `CancelRequest`: `expectedVersion` and reason length 5..1000. `LegacyAdoptionRequest`: confirmation must be exactly `COPY_TO_NEW_DRAFT`.
- `LetterDto` includes status/version, `legacyStatus`, `legacyReviewRequired`, immutable sender/recipient/body snapshots, context IDs, timestamps, optional document metadata, and `pdfSha256`; it never includes PDF bytes. `LetterListDto` contains `items`, `page`, `pageSize`, `total`. `LetterCatalogDto` contains allowed layouts, templates, placeholder descriptors and statuses.

## Versioning and immutable states

Successful create/detail/update/finalize/cancel responses carry a strong integer ETag, for example `ETag: "4"`. `PUT /{id}`, `POST /{id}/finalize` and `POST /{id}/cancel` require both `If-Match: "<version>"` and a JSON `expectedVersion` with the same positive integer. Missing/malformed/mismatched values return `400 validation_failed`. A stale version returns `409 letter_version_conflict` with the database's current `version`; the mutation transaction is rolled back. EF compare-and-swap checks the original tenant, version, status and legacy review state. Finalize and cancel run their audit and state changes transactionally; finalize inserts stored PDF bytes and append-only audit before changing the letter row, satisfying the migration's deferred constraint trigger. A failure rolls back the document, audit and letter update together.

Finalized content and its saved PDF are immutable. Cancellation changes only status, cancellation timestamp, actor, reason, update timestamp and version and appends an audit event; the final PDF remains byte-for-byte stored. There are no delete or send routes. PDF GET never rerenders: it verifies stored byte count, content type and SHA-256 before returning the bytes.

## Legacy behavior

A legacy row with `legacyReviewRequired: true` is returned by detail as readonly data. Update, preview, finalize and cancel return `409 legacy_review_required`; the PDF route returns saved PDF bytes only if valid legacy bytes already exist, otherwise `409 legacy_pdf_unavailable`. Adoption requires explicit confirmation and creates a new editable draft with `parentLetterId` pointing to the legacy row; it does not mutate the source. Unusable cross-tenant legacy context is omitted from the new draft rather than trusted.

## Error contract

JSON errors use `{ code, message, correlationId, fieldErrors }`. The version conflict additionally returns `version`; missing placeholder values additionally return `tokens`, containing token names only. Expected codes and statuses:

| Status | Codes |
| --- | --- |
| 400 | `validation_failed`, `rich_text_invalid`, `legacy_adoption_confirmation_required` |
| 401 | unauthenticated or unresolved tenant |
| 403 | permission denied |
| 404 | `resource_not_found` |
| 409 | `letters_module_disabled`, `letter_not_editable`, `legacy_review_required`, `legacy_pdf_unavailable`, `letter_version_conflict`, `letter_already_finalized` |
| 422 | `context_mismatch`, `template_context_invalid`, `placeholder_not_allowed`, `placeholder_value_missing`, `pdf_render_failed` |
| 500 | `internal_error` (including stored PDF integrity failure) |

## PDF renderer constraint

Final content is rendered only from persisted sender, recipient, body, template, layout and context values; finalization passes its single `FinalizedAt` value as the document date and fixes date/list formatting to invariant culture. Preview uses current time and is not persisted. The selected QuestPDF version exposes no public deterministic document-ID setting in `DocumentMetadata`; therefore the library may emit runtime-generated PDF identifiers and byte-for-byte deterministic output is **not guaranteed**. Final PDF bytes are generated once and stored, so subsequent GETs return and verify exactly those stored bytes; a future change to guarantee reproducible regeneration would need a renderer/PDF post-processing path with a stable document ID.
