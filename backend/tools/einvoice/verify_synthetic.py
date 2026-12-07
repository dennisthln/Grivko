#!/usr/bin/env python3
"""Build and validate a synthetic settlement CII invoice with pinned Mustang 2.26.0."""
from __future__ import annotations

import hashlib
from decimal import Decimal
import json
import pathlib
import shutil
import subprocess
import tempfile
import urllib.request
import xml.etree.ElementTree as ET

ROOT = pathlib.Path(__file__).resolve().parents[3]
JAVA_SOURCE = ROOT / "backend/tools/einvoice/src/InvoiceTool.java"
ARTIFACT_URL = "https://repo.maven.apache.org/maven2/org/mustangproject/validator/2.26.0/validator-2.26.0-shaded.jar"
ARTIFACT_SHA256 = "23e9a985858e9926bd4d820634d7cf1dad418267fe3fa22df14ce2613c106057"

SYNTHETIC_INVOICE = {
    "invoiceNumber": "SYNTH-2026-001",
    "issueDate": "2026-06-01",
    "dueDate": "2026-06-15",
    "serviceDate": "2026-05-30",
    "kind": "Final",
    "currency": "EUR",
    "remainingDue": 119,
    "seller": {
        "legalName": "Synthetic Seller GmbH", "street": "Musterstrasse 1",
        "postalCode": "10115", "city": "Berlin", "taxNumber": "12/345/67890",
        "vatId": "DE123456789",
    },
    "recipient": {
        "legalName": "Synthetic Customer GmbH", "street": "Beispielweg 2",
        "postalCode": "20095", "city": "Hamburg", "vatId": "DE987654321",
    },
    "items": [{
        "description": "Synthetic labor service", "unit": "h", "quantity": 2,
        "unitPriceNet": 100, "discountAmount": 0,
        "taxCategory": "StandardRate", "taxRate": 19,
    }],
    "settlements": [{
        "advanceInvoiceNumber": "SYNTH-ADV-2026-001", "allocatedAmount": 119,
        "allocatedNet": 100, "allocatedTaxAmount": 19,
        "taxCategory": "StandardRate", "taxRate": 19, "taxReason": None,
    }],
}


def run() -> dict[str, object]:
    required_tools = ("javac", "java", "jar")
    if any(shutil.which(tool) is None for tool in required_tools):
        raise RuntimeError("JAVA_TOOLCHAIN_UNAVAILABLE")

    with tempfile.TemporaryDirectory(prefix="invoice-synthetic-") as temp_name:
        temp = pathlib.Path(temp_name)
        jar = temp / "mustang-validator-2.26.0-shaded.jar"
        with urllib.request.urlopen(ARTIFACT_URL, timeout=60) as response:
            jar.write_bytes(response.read())
        artifact_hash = hashlib.sha256(jar.read_bytes()).hexdigest()
        if artifact_hash != ARTIFACT_SHA256:
            raise RuntimeError("PINNED_ARTIFACT_HASH_MISMATCH")

        classes = temp / "classes"
        classes.mkdir()
        compile_run = subprocess.run(
            ["javac", "-encoding", "UTF-8", "-cp", str(jar), "-d", str(classes), str(JAVA_SOURCE)],
            capture_output=True, timeout=60, check=False,
        )
        if compile_run.returncode != 0:
            raise RuntimeError("WRAPPER_COMPILE_FAILED")
        adapter = temp / "invoice-einvoice-tool.jar"
        archive_run = subprocess.run(
            ["jar", "--create", "--file", str(adapter), "-C", str(classes), "."],
            capture_output=True, timeout=30, check=False,
        )
        if archive_run.returncode != 0:
            raise RuntimeError("WRAPPER_ARCHIVE_FAILED")

        request_path = temp / "synthetic-request.json"
        result_path = temp / "result.xml"
        request_path.write_text(json.dumps(SYNTHETIC_INVOICE, separators=(",", ":")), encoding="utf-8")
        java_run = subprocess.run(
            ["java", "-Djava.io.tmpdir=" + str(temp), "-cp", str(jar) + ":" + str(adapter),
             "workshop.invoice.InvoiceTool", str(request_path), str(result_path)],
            cwd=temp, capture_output=True, text=True, timeout=90, check=False,
        )
        try:
            envelope = json.loads(java_run.stdout.strip())
        except (json.JSONDecodeError, TypeError):
            raise RuntimeError("REDACTED_TOOL_RESULT_INVALID") from None
        if java_run.returncode != 0 or envelope.get("valid") is not True:
            raise RuntimeError("SYNTHETIC_CII_VALIDATION_FAILED")
        if envelope.get("toolVersion") != "Mustangproject 2.26.0":
            raise RuntimeError("UNEXPECTED_TOOL_VERSION")
        if envelope.get("rulesetVersion") != "EN16931 CII 1.3.16":
            raise RuntimeError("UNEXPECTED_RULESET_VERSION")
        if not result_path.is_file() or result_path.stat().st_size <= 0 or result_path.stat().st_size > 10 * 1024 * 1024:
            raise RuntimeError("GENERATED_XML_INVALID_SIZE")
        xml_root = ET.parse(result_path).getroot()
        xml_text = " ".join((node.text or "") for node in xml_root.iter())
        expected_xml_markers = ("SYNTH-ADV-2026-001", "verrechnet netto", "Restforderung nach Verrechnung")
        if any(marker not in xml_text for marker in expected_xml_markers):
            raise RuntimeError("SETTLEMENT_DETAIL_MISSING_FROM_XML")
        local_name = lambda element: element.tag.rsplit("}", 1)[-1]
        prepaid = [Decimal(node.text or "0") for node in xml_root.iter() if local_name(node) == "TotalPrepaidAmount"]
        due = [Decimal(node.text or "0") for node in xml_root.iter() if local_name(node) == "DuePayableAmount"]
        if prepaid != [Decimal("119.00")] or due != [Decimal("119.00")]:
            raise RuntimeError("SETTLEMENT_TOTALS_MISMATCH")
        return {
            "artifactSha256": artifact_hash,
            "valid": True,
            "toolVersion": envelope["toolVersion"],
            "rulesetVersion": envelope["rulesetVersion"],
            "ruleIds": envelope.get("ruleIds", []),
            "xmlBytes": result_path.stat().st_size,
            "syntheticOnly": True,
            "invoiceContentLogged": False,
            "settlementReferenceAndBreakdownPresent": True,
            "prepaidAndDueTotalsMatchSyntheticCase": True,
        }


if __name__ == "__main__":
    try:
        print(json.dumps(run(), separators=(",", ":")))
    except Exception as error:
        # Never print compiler/runtime output or synthetic invoice values.
        print(json.dumps({"valid": False, "failure": str(error), "invoiceContentLogged": False}, separators=(",", ":")))
        raise SystemExit(1)
