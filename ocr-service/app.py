import base64
import io
import json
import re
from typing import Any

import cv2
import numpy as np
from fastapi import FastAPI, File, HTTPException, UploadFile
from PIL import Image, ImageOps
from paddleocr import PaddleOCR

app = FastAPI(title="Werkstatt document OCR")
ocr = PaddleOCR(
    lang="de",
    ocr_version="PP-OCRv5",
    text_detection_model_name="PP-OCRv5_mobile_det",
    text_recognition_model_name="latin_PP-OCRv5_mobile_rec",
    use_doc_orientation_classify=False,
    use_doc_unwarping=False,
    use_textline_orientation=False,
)


def normalize_image(raw: bytes) -> np.ndarray:
    with Image.open(io.BytesIO(raw)) as image:
        image = ImageOps.exif_transpose(image).convert("RGB")
        image.thumbnail((2400, 2400), Image.Resampling.LANCZOS)
        return cv2.cvtColor(np.asarray(image), cv2.COLOR_RGB2BGR)


def order_points(points: np.ndarray) -> np.ndarray:
    points = points.astype("float32")
    sums = points.sum(axis=1)
    diffs = np.diff(points, axis=1).reshape(-1)
    return np.array([points[np.argmin(sums)], points[np.argmin(diffs)], points[np.argmax(sums)], points[np.argmax(diffs)]], dtype="float32")


def rectify_document(image: np.ndarray) -> np.ndarray:
    height, width = image.shape[:2]
    gray = cv2.cvtColor(image, cv2.COLOR_BGR2GRAY)
    blurred = cv2.GaussianBlur(gray, (5, 5), 0)
    edges = cv2.Canny(blurred, 35, 120)
    contours, _ = cv2.findContours(edges, cv2.RETR_LIST, cv2.CHAIN_APPROX_SIMPLE)
    image_area = float(height * width)
    candidates = []
    for contour in sorted(contours, key=cv2.contourArea, reverse=True)[:30]:
        area = cv2.contourArea(contour)
        if area < image_area * 0.18:
            continue
        perimeter = cv2.arcLength(contour, True)
        polygon = cv2.approxPolyDP(contour, 0.02 * perimeter, True)
        if len(polygon) == 4:
            candidates.append((area, polygon.reshape(4, 2)))
    if not candidates:
        return image
    corners = order_points(max(candidates, key=lambda candidate: candidate[0])[1])
    (tl, tr, br, bl) = corners
    max_width = max(int(np.linalg.norm(br - bl)), int(np.linalg.norm(tr - tl)))
    max_height = max(int(np.linalg.norm(tr - br)), int(np.linalg.norm(tl - bl)))
    if max_width < 400 or max_height < 300:
        return image
    target = np.array([[0, 0], [max_width - 1, 0], [max_width - 1, max_height - 1], [0, max_height - 1]], dtype="float32")
    matrix = cv2.getPerspectiveTransform(corners, target)
    warped = cv2.warpPerspective(image, matrix, (max_width, max_height), borderMode=cv2.BORDER_REPLICATE)
    # A German registration certificate is wider than it is high when opened.
    # Camera photos are frequently taken after rotating the document by 90°.
    # Rotate the rectified result so the stored image is immediately readable.
    if warped.shape[0] > warped.shape[1] * 1.15:
        warped = cv2.rotate(warped, cv2.ROTATE_90_COUNTERCLOCKWISE)
    return warped


def result_payload(result: Any) -> dict[str, Any]:
    raw = result.json if hasattr(result, "json") else result
    if isinstance(raw, str):
        raw = json.loads(raw)
    data = raw.get("res", raw) if isinstance(raw, dict) else {}
    texts = data.get("rec_texts", []) or []
    scores = data.get("rec_scores", []) or []
    boxes = data.get("rec_boxes", data.get("rec_polys", [])) or []
    lines = []
    for index, text in enumerate(texts):
        if not str(text).strip():
            continue
        lines.append({"text": str(text), "confidence": float(scores[index]) if index < len(scores) else 0.0, "box": boxes[index].tolist() if index < len(boxes) and hasattr(boxes[index], "tolist") else boxes[index] if index < len(boxes) else []})
    lines.sort(key=lambda line: (min(point[1] for point in line["box"]) if line["box"] and isinstance(line["box"][0], list) else line["box"][1] if len(line["box"]) > 1 else 0, min(point[0] for point in line["box"]) if line["box"] and isinstance(line["box"][0], list) else line["box"][0] if line["box"] else 0))
    raw_text = "\n".join(line["text"] for line in lines)
    return {"lines": lines, "rawText": raw_text, "candidates": extract_candidates(lines, raw_text)}


def extract_candidates(lines: list[dict[str, Any]], raw_text: str) -> dict[str, str | None]:
    # The registration certificate has a stable German layout. Keep this pass
    # deliberately conservative and only return values matching field formats.
    plate_pattern = re.compile(r"\b[A-HJ-NP-ZÄÖÜ]{1,3}\s+[A-HJ-NP-ZÄÖÜ]{1,2}\s*\d{1,4}[A-HJ-NP-ZÄÖÜ]?\b", re.I)
    # Include ambiguous OCR characters here; normalize O/Q/I only after the
    # complete VIN token has been captured.
    vin_pattern = re.compile(r"\b[A-Z0-9]{15,20}\b", re.I)
    date_pattern = re.compile(r"\b\d{1,2}[./-]\d{1,2}[./-]\d{2,4}\b")
    plate = next((match.group(0) for line in lines for match in [plate_pattern.search(line["text"])] if match), None)
    manufacturer_names = {
        "AUDI", "BMW", "CITROEN", "DACIA", "FIAT", "FORD", "HONDA", "HYUNDAI",
        "KIA", "MAZDA", "MERCEDES", "NISSAN", "OPEL", "PEUGEOT", "RENAULT",
        "SEAT", "SKODA", "SMART", "SUZUKI", "TESLA", "TOYOTA", "VOLVO", "VW",
        "VOLKSWAGEN", "PORSCHE", "LAND ROVER", "JAGUAR",
        # Motorcycles, scooters and quad/ATV brands
        "APRILIA", "BENELLI", "BETA", "BUELL", "CFMOTO", "DUCATI", "HARLEY-DAVIDSON",
        "HUSQVARNA", "INDIAN", "KAWASAKI", "KTM", "MOTO GUZZI", "MV AGUSTA",
        "PIAGGIO", "ROYAL ENFIELD", "TRIUMPH", "VESPA", "ZERO", "KYMCO", "SYM",
        "CAN-AM", "GASGAS", "MASH", "MOTO MORINI", "MOTOBECANE", "PEUGEOT MOTOCYCLES",
        "RIEJU", "SHERCO", "SWM", "UM", "VICTORY", "VOXAN", "LML"
    }
    manufacturer = None
    manufacturer_index = -1
    for index, line in enumerate(lines):
        value = re.sub(r"[^A-ZÄÖÜ -]", "", line["text"].upper()).strip()
        if value in manufacturer_names:
            manufacturer = value
            manufacturer_index = index
            break
    model = None
    excluded_model_words = {"BENZIN", "DIESEL", "ELEKTRO", "HYBRID", "M1", "OPEL", "VW", "AUDI", "BMW"}
    if manufacturer_index >= 0:
        for line in lines[manufacturer_index + 1:manufacturer_index + 8]:
            value = re.sub(r"[^A-Z0-9ÄÖÜ -]", "", line["text"].upper()).strip()
            if 2 <= len(value) <= 24 and value not in excluded_model_words and re.fullmatch(r"[A-Z0-9ÄÖÜ][A-Z0-9ÄÖÜ -]*", value):
                if not any(word in value for word in ("ZULASS", "FAHRZEUG", "EURO", "PERS", "MEHRZWECK")):
                    model = value
                    break
    vin = None
    for line in lines:
        for match in vin_pattern.finditer(line["text"].upper()):
            value = re.sub(r"[^A-Z0-9]", "", match.group(0)).replace("O", "0").replace("Q", "0").replace("I", "1")
            if len(value) == 17:
                vin = value
                break
        if vin:
            break
    dates = []
    for match in date_pattern.finditer(raw_text):
        day, month, year = re.split(r"[./-]", match.group(0))
        year = f"20{year}" if len(year) == 2 else year
        dates.append((f"{year}-{int(month):02d}-{int(day):02d}", match.group(0)))
    dates = sorted(set(dates))
    first_registration = dates[1][0] if len(dates) >= 2 else dates[0][0] if dates else None
    return {"licensePlate": plate, "vin": vin, "manufacturer": manufacturer, "model": model, "firstRegistrationDate": first_registration}


@app.get("/health")
def health() -> dict[str, str]:
    return {"status": "ok"}


@app.post("/ocr")
async def recognize(file: UploadFile = File(...)) -> dict[str, Any]:
    raw = await file.read()
    if not raw or len(raw) > 12 * 1024 * 1024:
        raise HTTPException(status_code=400, detail="invalid image")
    try:
        image = rectify_document(normalize_image(raw))
        result = next(iter(ocr.predict(image)))
        success, encoded = cv2.imencode(".jpg", image, [cv2.IMWRITE_JPEG_QUALITY, 88])
        if not success:
            raise RuntimeError("could not encode processed image")
        payload = result_payload(result)
        payload["processedImage"] = "data:image/jpeg;base64," + base64.b64encode(encoded.tobytes()).decode("ascii")
        return payload
    except Exception as error:
        raise HTTPException(status_code=503, detail=f"ocr failed: {error}") from error
