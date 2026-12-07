#!/usr/bin/env python3
"""Dry-run-first importer for the NinjaOffice legacy invoice archive."""
from __future__ import annotations

import argparse
import collections
import getpass
import hashlib
import json
import re
import sys
from datetime import datetime
from decimal import Decimal, InvalidOperation, ROUND_HALF_UP
from pathlib import Path
from typing import Iterator
from uuid import UUID

TENANT_ID = "74fe500e-25af-4127-b80b-4be327c21d3c"
SOURCE_SYSTEM = "NinjaOffice"
# Evidence: Documents.Type in the supplied SQL dump: 786 INVOICE,
# 17 INVOICE_REMINDER, 6 INVOICE_CANCELLATION (809 total). The other
# observed classes are OFFER (8) and ORDER (4), both explicitly excluded.
INVOICE_TYPES = {"INVOICE", "INVOICE_REMINDER", "INVOICE_CANCELLATION"}
DRAFT_MARKERS = ("draft", "concept", "entwurf")


class ImportErrorSafe(Exception):
    """An error safe to report without including source values or filenames."""


def _statement_end(text: str, pos: int) -> int:
    quoted = False
    while pos < len(text):
        ch = text[pos]
        if quoted and ch == "\\":
            pos += 2
            continue
        if ch == "'":
            if quoted and text[pos + 1:pos + 2] == "'":
                pos += 2
                continue
            quoted = not quoted
        elif ch == ";" and not quoted:
            return pos
        pos += 1
    raise ImportErrorSafe("SQL insert statement is unterminated")


def _value(text: str, pos: int) -> tuple[str | None, int]:
    while text[pos].isspace():
        pos += 1
    if text[pos] == "'":
        pos += 1
        out: list[str] = []
        while pos < len(text):
            ch = text[pos]
            pos += 1
            if ch == "'":
                if text[pos:pos + 1] == "'":
                    out.append("'")
                    pos += 1
                    continue
                return "".join(out), pos
            if ch == "\\":
                if pos >= len(text):
                    raise ImportErrorSafe("SQL string escape is incomplete")
                esc = text[pos]
                pos += 1
                out.append({"0": "\0", "b": "\b", "n": "\n", "r": "\r", "t": "\t", "Z": "\x1a"}.get(esc, esc))
            else:
                out.append(ch)
        raise ImportErrorSafe("SQL string is unterminated")
    start = pos
    while pos < len(text) and text[pos] not in ",)":
        pos += 1
    token = text[start:pos].strip()
    return (None if token.upper() == "NULL" else token), pos


def _insert_rows(text: str, table: str) -> Iterator[dict[str, str | None]]:
    pattern = re.compile(r"INSERT INTO `" + re.escape(table) + r"`\s*\((.*?)\) VALUES\s*", re.S)
    for match in pattern.finditer(text):
        columns = re.findall(r"`([^`]+)`", match.group(1))
        if not columns:
            raise ImportErrorSafe("SQL column list is invalid")
        end = _statement_end(text, match.end())
        pos = match.end()
        while pos < end:
            while pos < end and (text[pos].isspace() or text[pos] == ","):
                pos += 1
            if pos >= end:
                break
            if text[pos] != "(":
                raise ImportErrorSafe("SQL row structure is invalid")
            pos += 1
            values: list[str | None] = []
            while True:
                value, pos = _value(text, pos)
                values.append(value)
                while pos < end and text[pos].isspace():
                    pos += 1
                if text[pos:pos + 1] == ",":
                    pos += 1
                    continue
                if text[pos:pos + 1] != ")":
                    raise ImportErrorSafe("SQL row structure is invalid")
                pos += 1
                break
            if len(values) != len(columns):
                raise ImportErrorSafe("SQL row column count is invalid")
            yield dict(zip(columns, values))


def _required(row: dict, key: str) -> str:
    value = row.get(key)
    if value is None:
        raise ImportErrorSafe("required source field is missing")
    return value


def _json_object(raw: str | None) -> dict:
    value = json.loads(raw or "")
    if not isinstance(value, dict):
        raise ValueError("not an object")
    return value


def _datetime(raw: str) -> datetime:
    try:
        value = datetime.strptime(raw, "%Y-%m-%d %H:%M:%S.%f")
    except ValueError:
        value = datetime.strptime(raw, "%Y-%m-%d %H:%M:%S")
    return value


def _raw_decimal(raw: str) -> Decimal:
    try:
        value = Decimal(raw)
    except InvalidOperation as exc:
        raise ValueError("invalid numeric") from exc
    if not value.is_finite() or len(value.as_tuple().digits) > 20 or max(0, -value.as_tuple().exponent) > 16:
        raise ValueError("numeric out of archive range")
    if len(value.as_tuple().digits) + value.as_tuple().exponent > 4:
        raise ValueError("numeric out of archive range")
    return value


def _normalized_customer(source: dict) -> dict:
    # Preserve the source snapshot's keys and values exactly as parsed.
    return source


def _payment_snapshot(metadata: dict) -> dict | None:
    nested = metadata.get("Payment")
    nested = nested if isinstance(nested, dict) else {}
    result: dict[str, str | bool | None] = {}
    aliases = {
        "IsPaid": ("IsPaid",),
        "PaymentType": ("PaymentType", "paymentType"),
        "PaymentDeadline": ("PaymentDeadline", "paymentDeadline", "payment_deadline"),
    }
    for target, keys in aliases.items():
        choices = []
        for key in keys:
            if key in nested:
                choices.append(nested[key])
        for key in keys:
            if key in metadata:
                choices.append(metadata[key])
        if choices and any(choice != choices[0] for choice in choices[1:]):
            raise ValueError("payment alias conflict")
        if choices:
            value = choices[0]
            if value is not None and not isinstance(value, (str, bool)):
                raise ValueError("invalid payment field")
            if target == "IsPaid" and value is not None and not isinstance(value, bool):
                raise ValueError("invalid paid field")
            result[target] = value
    return result or None


def _row_snapshot(row: dict, item: dict | None) -> dict:
    values = {
        "position": int(_required(row, "Position")),
        "type": _required(row, "Type"),
        "content": row.get("Content"),
        "itemId": row.get("ItemId"),
    }
    if item is not None:
        for key in ("Name", "Quantity", "Unit", "VatPercentage", "Price", "TotalPrice"):
            value = item.get(key)
            if key in ("Quantity", "VatPercentage", "Price", "TotalPrice"):
                values[key[0].lower() + key[1:]] = value
            else:
                values[key[0].lower() + key[1:]] = value
    return values


def load_archive(source_path: Path) -> tuple[list[dict], collections.Counter]:
    try:
        source = source_path.read_text(encoding="utf-8", errors="strict")
    except (OSError, UnicodeError) as exc:
        raise ImportErrorSafe("source dump could not be read") from exc
    try:
        docs = list(_insert_rows(source, "Documents"))
        rows = list(_insert_rows(source, "document_rows"))
        items = list(_insert_rows(source, "document_items"))
    except ImportErrorSafe:
        raise
    except Exception as exc:
        raise ImportErrorSafe("source dump parsing failed") from exc
    if not docs:
        raise ImportErrorSafe("source dump contains no Documents rows")
    issue_counts: collections.Counter = collections.Counter()
    malformed_metadata_types: collections.Counter = collections.Counter()
    seen_ids: set[str] = set()
    allowed: list[dict] = []
    for doc in docs:
        source_id = doc.get("Id")
        try:
            UUID(_required(doc, "Id"))
        except (ValueError, ImportErrorSafe):
            issue_counts["invalid_source_id"] += 1
            continue
        if source_id in seen_ids:
            issue_counts["duplicate_source_id"] += 1
        seen_ids.add(source_id)
        typ = doc.get("Type")
        if typ not in INVOICE_TYPES:
            if typ not in {"OFFER", "ORDER"}:
                issue_counts["ambiguous_invoice_classification"] += 1
            continue
        status = (doc.get("Status") or "").casefold()
        if any(marker in status for marker in DRAFT_MARKERS):
            issue_counts["excluded_draft_document"] += 1
            continue
        allowed.append(doc)
    id_to_rows: dict[str, list[dict]] = collections.defaultdict(list)
    for row in rows:
        id_to_rows[row.get("DocumentId") or ""].append(row)
    item_ids = [item.get("Id") for item in items if item.get("Id") is not None]
    if len(item_ids) != len(set(item_ids)):
        issue_counts["duplicate_source_item_id"] += 1
    item_by_id = {i.get("Id"): i for i in items}
    output = []
    for doc in allowed:
        try:
            source_id = _required(doc, "Id")
            customer = _json_object(doc.get("CustomerMetaData"))
            try:
                metadata = _json_object(doc.get("MetaData"))
                metadata_invalid = False
            except (ValueError, json.JSONDecodeError):
                metadata = {}
                metadata_invalid = True
                malformed_metadata_types[doc.get("Type") or "<missing>"] += 1
            total_raw = _required(doc, "Total")
            total = _raw_decimal(total_raw)
            invoice_date = _datetime(_required(doc, "Date"))
            # Position is not unique in the source schema. Python's stable sort
            # preserves dump order for rows that share a position.
            line_source = sorted(id_to_rows.get(source_id, []), key=lambda r: int(_required(r, "Position")))
            lines = []
            line_total = Decimal(0)
            has_numeric = False
            for line in line_source:
                item_id = line.get("ItemId")
                item = item_by_id.get(item_id) if item_id else None
                if item_id and item is None:
                    raise ValueError("dangling item reference")
                lines.append(_row_snapshot(line, item))
                if item is not None and item.get("TotalPrice") is not None:
                    raw_line_total = item["TotalPrice"]
                    line_total += _raw_decimal(raw_line_total)
                    has_numeric = True
            rounded_header = total.quantize(Decimal("0.01"), rounding=ROUND_HALF_UP)
            rounded_lines = line_total.quantize(Decimal("0.01"), rounding=ROUND_HALF_UP)
            reconciliation = "no_numeric_positions" if not has_numeric else "matched" if rounded_header == rounded_lines else "mismatch"
            flags = []
            if metadata_invalid:
                flags.append("invalid_source_metadata_json_payment_snapshot_unavailable")
            if "cancel" in (doc.get("Status") or "").casefold(): flags.append("generic_cancelled_status")
            if total < 0: flags.append("negative_header_amount")
            if any(_raw_decimal(i["TotalPrice"]) < 0 for r in line_source if (i := item_by_id.get(r.get("ItemId"))) and i.get("TotalPrice") is not None): flags.append("negative_line_amount")
            output.append({
                "TenantId": TENANT_ID, "SourceSystem": SOURCE_SYSTEM, "SourceDocumentId": source_id,
                "SourceDocumentType": _required(doc, "Type"),
                "InvoiceNumber": doc.get("Number"), "InvoiceDate": invoice_date,
                "SourceStatus": _required(doc, "Status"), "Currency": None,
                "TotalAmount": total, "SourceTotalLexical": total_raw,
                "CustomerSnapshotJson": _normalized_customer(customer),
                "InvoiceLinesSnapshotJson": lines, "SourcePaymentSnapshotJson": None if metadata_invalid else _payment_snapshot(metadata),
                "LineReconciliationStatus": reconciliation, "SourceValidationFlagsJson": flags,
                "PdfBytes": None, "PdfSha256": None, "PdfMatchStatus": "no_filename_match",
            })
        except (ValueError, InvalidOperation, ImportErrorSafe, KeyError, TypeError):
            issue_counts["invalid_source_row"] += 1
    if malformed_metadata_types and (malformed_metadata_types != {"INVOICE": 2}):
        issue_counts["unexpected_malformed_metadata_rows"] += sum(malformed_metadata_types.values())
    if issue_counts["duplicate_source_id"] or issue_counts["ambiguous_invoice_classification"] or issue_counts["invalid_source_row"] or issue_counts["invalid_source_id"]:
        return output, issue_counts
    if len(output) != 809:
        issue_counts["invoice_scope_count_mismatch"] += abs(809 - len(output)) or 1
    return output, issue_counts


def inspect_pdfs(records: list[dict], pdf_dir: Path, issues: collections.Counter) -> tuple[int, int]:
    if not pdf_dir.is_dir():
        raise ImportErrorSafe("PDF directory is unavailable")
    number_map: dict[str, list[dict]] = collections.defaultdict(list)
    for record in records:
        if record["InvoiceNumber"] is not None:
            number_map[record["InvoiceNumber"]].append(record)
    candidates: dict[str, list[Path]] = collections.defaultdict(list)
    total_bytes = 0
    try:
        paths = pdf_dir.rglob("*")
        for path in paths:
            if not path.is_file() or path.suffix != ".pdf":
                continue
            try:
                stem_number = path.name[:-4]
            except (OSError, ValueError):
                continue
            if stem_number in number_map:
                candidates[stem_number].append(path)
    except OSError as exc:
        raise ImportErrorSafe("PDF directory could not be read") from exc
    duplicate_source_numbers = sum(1 for matches in number_map.values() if len(matches) > 1)
    if duplicate_source_numbers:
        issues["duplicate_source_invoice_number"] += duplicate_source_numbers
    for invoice_number, paths in candidates.items():
        contents: dict[str, bytes] = {}
        unreadable = False
        invalid_content = False
        for path in paths:
            try:
                raw_data = path.read_bytes()
                total_bytes += len(raw_data)
            except OSError:
                issues["unreadable_pdf"] += 1
                unreadable = True
                continue
            data = _pdf_payload(raw_data)
            if data is None:
                issues["corrupt_or_non_pdf"] += 1
                invalid_content = True
                continue
            digest = hashlib.sha256(data).hexdigest()
            contents.setdefault(digest, data)
        records_for_number = number_map[invoice_number]
        if len(records_for_number) > 1:
            for record in records_for_number:
                record["PdfMatchStatus"] = "multiple_distinct_contents"
            continue
        for data in contents.values():
            try:
                from pypdf import PdfReader
                import io
                reader = PdfReader(io.BytesIO(data), strict=True)
                if reader.is_encrypted:
                    raise ValueError("encrypted PDF")
                # Force page tree traversal to catch structural parse errors.
                len(reader.pages)
            except ImportError:
                issues["pdf_validator_unavailable"] += 1
                invalid_content = True
            except Exception:
                issues["corrupt_or_non_pdf"] += 1
                invalid_content = True
        if unreadable:
            if len(paths) > 1:
                records_for_number[0]["PdfMatchStatus"] = "multiple_distinct_contents"
            continue
        if len(contents) > 1:
            records_for_number[0]["PdfMatchStatus"] = "multiple_distinct_contents"
            continue
        if not contents:
            continue
        if invalid_content:
            continue
        data = next(iter(contents.values()))
        record = records_for_number[0]
        record["PdfBytes"] = data
        record["PdfSha256"] = hashlib.sha256(data).hexdigest()
        record["PdfMatchStatus"] = "matched_duplicate_content" if len(paths) > 1 else "matched_single_content"
    return total_bytes, sum(1 for r in records if r["PdfBytes"] is not None)


def report(records: list[dict], issues: collections.Counter, pdf_bytes: int, matched: int, apply_result: str | None = None) -> None:
    statuses = collections.Counter(r["PdfMatchStatus"] for r in records)
    print("NinjaOffice legacy invoice archive preflight")
    print(f"source records in scope: {len(records)}")
    print(f"source document types: {dict(sorted(collections.Counter(r['SourceDocumentType'] for r in records).items()))}")
    print(f"malformed optional metadata snapshots: {sum('invalid_source_metadata_json_payment_snapshot_unavailable' in r['SourceValidationFlagsJson'] for r in records)}")
    print(f"PDF candidates attached: {matched}")
    print(f"PDF records missing: {statuses.get('no_filename_match', 0)}")
    print(f"PDF records ambiguous: {statuses.get('multiple_distinct_contents', 0)}")
    print(f"PDF match status: {dict(sorted(statuses.items()))}")
    stored_bytes = sum(len(r["PdfBytes"]) for r in records if r["PdfBytes"] is not None)
    print(f"candidate PDF bytes inspected: {pdf_bytes}")
    print(f"verified PDF bytes to store: {stored_bytes}")
    print(f"line reconciliation: {dict(collections.Counter(r['LineReconciliationStatus'] for r in records))}")
    print(f"issues: {dict(sorted(issues.items())) if issues else 'none'}")
    if apply_result:
        print(f"apply result: {apply_result}")
    else:
        print("mode: dry-run (no database connection or writes)")


def _pdf_payload(data: bytes) -> bytes | None:
    """Return verified PDF body bytes, stripping only a complete HTTP 200 envelope."""
    if data.startswith(b"%PDF-"):
        pdf = data
    elif data.startswith((b"HTTP/1.0 ", b"HTTP/1.1 ")):
        header, separator, body = data.partition(b"\r\n\r\n")
        if not separator:
            return None
        lines = header.split(b"\r\n")
        if not re.fullmatch(rb"HTTP/1\.[01] 200(?: [^\r\n]*)?", lines[0]):
            return None
        headers: dict[bytes, bytes] = {}
        for line in lines[1:]:
            if b":" not in line:
                return None
            name, value = line.split(b":", 1)
            key = name.strip().lower()
            if not key or key in headers:
                return None
            headers[key] = value.strip()
        if headers.get(b"content-type", b"").split(b";", 1)[0].strip().lower() != b"application/pdf":
            return None
        content_length = headers.get(b"content-length")
        if content_length is not None:
            try:
                if int(content_length) != len(body):
                    return None
            except ValueError:
                return None
        pdf = body
    else:
        return None
    if not pdf.startswith(b"%PDF-") or b"%%EOF" not in pdf[-2048:]:
        return None
    return pdf


def apply_records(records: list[dict], connection_string: str) -> str:
    try:
        import psycopg
    except ImportError as exc:
        raise ImportErrorSafe("apply requires the psycopg package installed in the runtime environment") from exc
    columns = ["TenantId", "SourceSystem", "SourceDocumentId", "SourceDocumentType", "InvoiceNumber", "InvoiceDate", "SourceStatus", "Currency", "TotalAmount", "SourceTotalLexical", "CustomerSnapshotJson", "InvoiceLinesSnapshotJson", "SourcePaymentSnapshotJson", "LineReconciliationStatus", "SourceValidationFlagsJson", "PdfBytes", "PdfSha256", "PdfMatchStatus"]
    placeholders = ",".join(["%s"] * len(columns))
    column_sql = ",".join('"' + c + '"' for c in columns)
    select_sql = f'SELECT {column_sql} FROM legacy_invoice_archive WHERE "TenantId"=%s AND "SourceSystem"=%s AND "SourceDocumentId"=%s'
    insert_sql = f'INSERT INTO legacy_invoice_archive ({column_sql}) VALUES ({placeholders})'
    count_inserted = 0
    count_same = 0
    try:
        with psycopg.connect(connection_string) as connection:
            with connection.cursor() as cursor:
                cursor.execute("SELECT column_name FROM information_schema.columns WHERE table_schema='public' AND table_name='tenants' AND column_name IN ('Id','id')")
                tenant_columns = {row[0] for row in cursor.fetchall()}
                tenant_column = '"Id"' if "Id" in tenant_columns else 'id' if "id" in tenant_columns else None
                if tenant_column is None:
                    raise ImportErrorSafe("target tenant key column was not found")
                cursor.execute(f"SELECT 1 FROM tenants WHERE {tenant_column}=%s LIMIT 1", (TENANT_ID,))
                if cursor.fetchone() is None:
                    raise ImportErrorSafe("target tenant was not found")
                for record in records:
                    key = (record["TenantId"], record["SourceSystem"], record["SourceDocumentId"])
                    cursor.execute(select_sql, key)
                    existing = cursor.fetchone()
                    candidate = tuple(record[c] for c in columns)
                    if existing is not None:
                        if tuple(existing) != candidate:
                            raise ImportErrorSafe("existing archive snapshot differs; transaction aborted")
                        count_same += 1
                    else:
                        cursor.execute(insert_sql, tuple(_db_value(record[c]) for c in columns))
                        count_inserted += 1
        return f"inserted {count_inserted}; identical existing rows {count_same}; transaction committed"
    except ImportErrorSafe:
        raise
    except Exception as exc:
        raise ImportErrorSafe("database transaction failed and was rolled back") from exc


def _db_value(value):
    if isinstance(value, (dict, list)):
        try:
            from psycopg.types.json import Jsonb
            return Jsonb(value)
        except ImportError:
            return json.dumps(value, ensure_ascii=False)
    return value


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, required=True, help="local NinjaOffice SQL dump")
    parser.add_argument("--pdf-dir", type=Path, required=True, help="approved local folder containing the PDF archive")
    parser.add_argument("--apply", action="store_true", help="apply after exact tenant and typed confirmation gates")
    parser.add_argument("--tenant-id", help="must exactly equal the approved archive tenant")
    args = parser.parse_args()
    try:
        records, issues = load_archive(args.source)
        pdf_bytes, matched = inspect_pdfs(records, args.pdf_dir, issues)
        result = None
        if args.apply:
            if args.tenant_id != TENANT_ID:
                raise ImportErrorSafe("apply requires the exact configured tenant id")
            conn = getpass.getpass("PostgreSQL connection string (hidden): ")
            if not conn:
                raise ImportErrorSafe("connection string is required")
            phrase = getpass.getpass("Type IMPORT NINJAOFFICE ARCHIVE TO DEMO TENANT: ")
            if phrase != "IMPORT NINJAOFFICE ARCHIVE TO DEMO TENANT":
                raise ImportErrorSafe("typed confirmation did not match")
            if issues:
                raise ImportErrorSafe("review blockers exist; apply is refused")
            result = apply_records(records, conn)
        report(records, issues, pdf_bytes, matched, result)
        return 2 if issues else 0
    except ImportErrorSafe as exc:
        print(f"blocked: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
