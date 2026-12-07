# Letter Generator API

The OpenAPI document served by the API exposes these routes under `/api/v1/letters`. All routes require authentication and a resolved tenant. Permission checks use the server-side membership: reads require `letters.read`; writes require `letters.manage`. Except `/module`, generator operations return `409 letters_module_disabled` when the tenant setting is disabled.

| Method and path | Permission | Purpose |
| --- | --- | --- |
| `GET /module` | `letters.read` | Read module state and sender defaults |
| `PUT /module` | `letters.manage` | Update module state and sender defaults |
| `GET /catalog` | `letters.read` | Supported enums and placeholder allowlist |
| `GET /` | `letters.read` | Tenant scoped and paged letter list |
| `POST /` | `letters.manage` | Create a draft |
| `GET /{id}` | `letters.read` | Read a draft, final letter, or legacy read-only letter |
| `POST /{id}/adopt` | `letters.manage` | Copy a legacy letter into a new draft; requires `confirmation: COPY_TO_NEW_DRAFT` |
| `PUT /{id}` | `letters.manage` | Replace a draft using `If-Match` and `expectedVersion` |
| `POST /{id}/preview` | `letters.read` | Render the stored draft version without persistence |
| `POST /{id}/finalize` | `letters.manage` | Atomically snapshot and finalize a draft |
| `GET /{id}/pdf` | `letters.read` | Return only stored final PDF bytes |
| `POST /{id}/cancel` | `letters.manage` | Cancel a finalized letter with an audit reason |

There is no delete or send route. Writes use positive integer versions. `PUT`, `finalize`, and `cancel` require both `If-Match: "<version>"` and the same `expectedVersion` in JSON. Successful reads and writes return an ETag. A stale version returns `409 letter_version_conflict` and the current version without document content.

Request objects reject unknown properties. The letter body is version 1 restricted rich text: paragraph blocks use `alignment` and `runs`; list blocks use `ordered` and `items`; runs contain only `text` and `marks` (`BOLD`, `ITALIC`, `UNDERLINE`). HTML and URL content is rejected. Layouts are `CLASSIC`, `COMPACT`, `SERVICE_REPORT`; templates are `APPOINTMENT_HANDOVER`, `QUESTION_APPROVAL`, `STATUS_PICKUP`, `GENERAL_MESSAGE`.

Errors use `{ code, message, correlationId, fieldErrors }`. Expected business codes include `validation_failed`, `rich_text_invalid`, `resource_not_found`, `letters_module_disabled`, `letter_not_editable`, `legacy_review_required`, `legacy_pdf_unavailable`, `legacy_adoption_confirmation_required`, `letter_version_conflict`, `letter_already_finalized`, `context_mismatch`, `template_context_invalid`, `placeholder_not_allowed`, `placeholder_value_missing`, `pdf_render_failed`, and `internal_error`. Binary PDF responses use `application/pdf` and a server-generated filename.
