# Briefgenerator – verbindlicher Implementierungsvertrag

**Status:** verbindliche Implementierungsgrundlage für Backend und Frontend
**Sprache/Region:** Oberfläche und Briefe zunächst Deutsch; Datumsanzeige `dd.MM.yyyy`; Papierformat A4. EUR wird nur für tatsächlich geldbezogene Inhalte verwendet.
**Geltungsbereich:** Entwurf, Vorschau/Finalisierung, PDF-Abruf, Stornierung und Absenderprofil. Kein Versand und keine externen Dienste.

## 1. Baseline und Entscheidungen

Der bestehende Backend-Stand enthält `LetterSettings`, `Letter`, `LetterEndpoints` und `LetterPdfService` sowie Migrationen `0026_letters.sql` und `0027_backfill_letter_documents.sql`. Die beschlossene DBA-Migration `0032` setzt alle vorhandenen Letters auf `Status=DRAFT`, `LegacyStatus=UNKNOWN`, `LegacyReviewRequired=true`. Sie lässt die von `0027` angelegten leeren Dokumentdatensätze unverändert; für diese Briefe wird weder `FINALIZED` gesetzt noch ein historisches PDF angenommen oder erzeugt. Der bisherige Ablauf rendert bei jedem PDF-Abruf neu aus veränderlichen Einstellungen und erlaubt hartes Löschen. Der Vertrag ersetzt dieses Verhalten für neu angelegte Briefe und sperrt Legacy-Datensätze bis zur Übernahme in einen neuen Brief.

Die abgeschlossenen Backend- und UX-Audits sind Baseline. Produktentscheidungen dieses Vertrags sind genehmigt und verbindlich:

- Briefe können frei ohne Auftrag erstellt oder aus Kunden-/Auftragsakten begonnen werden. Kontextangaben werden passend vorausgefüllt und bleiben bis zur Finalisierung bearbeitbar.
- Layouts: `CLASSIC`, `COMPACT`, `SERVICE_REPORT`. Vorlagen: `APPOINTMENT_HANDOVER`, `QUESTION_APPROVAL`, `STATUS_PICKUP`, `GENERAL_MESSAGE`.
- Der Inhalt ist eingeschränkter Rich Text. Beliebiges HTML, Skripte, eingebettete oder remote geladene Ressourcen werden nie akzeptiert oder gerendert.
- Platzhalter sind ausschließlich serverseitig whitelist-basiert; unbekannte oder im jeweiligen Kontext nicht verfügbare Platzhalter verhindern die Finalisierung.
- Entwürfe sind bearbeitbar und versioniert. Finalisierung rendert einmalig und persistiert in einer Transaktion den exakten PDF-Byteinhalt und alle für die Ausgabe maßgeblichen Snapshots. Diese gespeicherten Bytes samt SHA-256 sind das unveränderliche finale Artefakt; eine erneute PDF-Erzeugung mit byte-identischem Ergebnis wird nicht zugesichert.
- Fehlerkorrektur oder Neuausgabe wird durch einen neuen Brief mit `parentLetterId` abgebildet; der ursprüngliche finale Brief wird niemals überschrieben.
- Druck und PDF-Download sind möglich. E-Mail-/Postversand und externe Dienste sind ausgeschlossen.
- Kontext-IDs werden ausschließlich im serverseitigen Tenant-Kontext aufgelöst. Auftrag und Kunde müssen zusammenpassen.
- Absenderdaten kommen initial aus `LetterSettings`; der Brief hält einen editierbaren Absender-Snapshot.
- Zuordnung des finalen Briefdokuments zu Kunde, Fahrzeug und Auftrag erfolgt, soweit vorhanden.
- Finalisierte Briefe werden nicht hart gelöscht. Stornierung ist nachvollziehbar und reversibel nur durch einen neuen Folgebrief, nicht durch Entsperren.
- Legacy-Briefe aus dem Bestand von Migration `0032` sind trotz `status=DRAFT` Review-gesperrt: `legacyStatus=UNKNOWN` und `legacyReviewRequired=true`. Sie sind nicht editierbar, finalisierbar oder stornierbar. Der Review-Flag wird durch keine Briefgenerator-Aktion freigeschaltet.
- Legacy-Briefe können nach ausdrücklicher Nutzerbestätigung als neuer Draft übernommen werden. Der neue Brief referenziert den Legacy-Brief via `parentLetterId`; Originalbrief und leeres Legacy-Dokument bleiben byte- und feldidentisch.
- Alle Generator-Endpunkte beachten `LetterSettings.Enabled`.

## 2. API-Konventionen

Basis: `/api/v1/letters`. JSON ist UTF-8, Feldnamen in `camelCase`, IDs UUID, Zeitstempel ISO-8601 UTC. Alle Routen benötigen die bestehende Authentifizierung und einen aufgelösten Werkstatt-Tenant. Tenant-ID wird nie aus Request-Body, Query oder Header als autoritativ übernommen. Unbekannte JSON-Felder werden abgelehnt; DTOs sind keine Mass-Assignment-Modelle.

### 2.1 Endpunkte

| Methode und Pfad | Zweck | Berechtigung | Erfolg |
|---|---|---|---|
| `GET /module` | Modulstatus und Absenderprofil lesen | `letters.read` | `200 LetterSettingsDto` |
| `PUT /module` | Modul aktivieren/deaktivieren, Absenderprofil pflegen | `letters.manage` | `200 LetterSettingsDto` |
| `GET /catalog` | Unterstützte Layouts, Vorlagen und Platzhalter für Tenant-/Aktenkontext | `letters.read` | `200 LetterCatalogDto` |
| `GET /` | Tenant-eigene Briefe, Filter/Pagination | `letters.read` | `200 LetterListDto` |
| `POST /` | Neuen Entwurf anlegen, auch frei ohne Kontext | `letters.manage` | `201 LetterDto`, `Location` |
| `GET /{id}` | Entwurf oder finalen Brief lesen | `letters.read` | `200 LetterDto` |
| `POST /{id}/adopt` | Legacy-Brief nach ausdrücklicher Bestätigung als neuen Draft übernehmen | `letters.manage` | `201 LetterDto`, `Location` |
| `PUT /{id}` | Entwurf vollständig ersetzen | `letters.manage`, `If-Match` erforderlich | `200 LetterDto` |
| `POST /{id}/preview` | Nicht persistente PDF-Vorschau eines Entwurfs | `letters.read` | `200 application/pdf` |
| `POST /{id}/finalize` | Snapshot + finale PDF-Bytes atomar fixieren | `letters.manage`, `If-Match` erforderlich | `200 LetterDto` |
| `GET /{id}/pdf` | Ausschließlich gespeicherte finale PDF-Bytes laden | `letters.read` | `200 application/pdf` |
| `POST /{id}/cancel` | Finalen Brief stornieren, Grund protokollieren | `letters.manage`, `If-Match` erforderlich | `200 LetterDto` |

Keine `DELETE`-Route, kein `send`-Endpunkt. Bei deaktiviertem Modul liefern alle Generatorrouten außer `GET/PUT /module` `409 letters_module_disabled`; `GET /module` bleibt zum Anzeigen des Zustands verfügbar. `PUT /module` bleibt Admin-Konfiguration und setzt keine Briefinhalte zurück.

Listenparameter: `status` ist optionaler einzelner `LetterStatus`; `customerId`, `workOrderId` optionale UUIDs; `createdFrom`, `createdTo` optionale UTC-Zeitstempel; `page` default `1`, Bereich `1..100000`; `pageSize` default `25`, Bereich `1..100`, `sort` ausschließlich `createdAt` oder `finalizedAt`, `order` `asc|desc` (Default `desc`). Ungültige oder widersprüchliche Filter ergeben `400 validation_failed`. Tenantübergreifende IDs ergeben dasselbe `404 resource_not_found` wie unbekannte IDs.

## 3. Exakte DTOs

Nullable Felder sind im JSON enthalten, sofern das DTO sie aufführt. `DateTimeOffset` wird als ISO-8601 UTC (`Z`) serialisiert. Geldbeträge, falls spätere Vorlagen sie benötigen, verwenden `amount` als Dezimalzahl und `currency: "EUR"`; aktuelle Brief-DTOs enthalten keine impliziten Geldbeträge.

### 3.1 Rich-Text-Dokument

```json
{
  "schemaVersion": 1,
  "blocks": [
    {
      "type": "paragraph",
      "alignment": "LEFT",
      "runs": [
        { "text": "Guten Tag ", "marks": [] },
        { "text": "{{customer.firstName}}", "marks": ["BOLD"] }
      ]
    }
  ]
}
```

Exakte Typen: `RichTextDocument { schemaVersion: integer, blocks: RichTextBlock[] }`; `RichTextBlock` ist ausschließlich `ParagraphBlock { type: "paragraph", alignment: "LEFT"|"CENTER"|"RIGHT", runs: RichTextRun[] }` oder `ListBlock { type: "list", ordered: boolean, items: RichTextRun[][] }`; `RichTextRun { text: string, marks: TextMark[] }`; `TextMark = "BOLD"|"ITALIC"|"UNDERLINE"`. Keine Links, Farben, Schriftarten, Tabellen, Bilder, HTML-Nodes, URLs oder freien Attribute. Neue Block-/Marktypen bedürfen einer Vertragsversion.

Platzhalter stehen als exakte Tokens in `text`; Token-Namen werden nicht aus Nutzereingaben interpretiert. Ein Token kann nicht über mehrere Runs getrennt sein. Nicht vertrauenswürdige Werte werden als Text ausgegeben und dürfen keine Rich-Text-Struktur erzeugen.

### 3.2 Snapshot- und Vorlagen-DTOs

`AddressDto { name: string|null, company: string|null, street: string|null, postalCode: string|null, city: string|null, countryCode: string|null, email: string|null }`.

`SenderSnapshotDto { companyName: string, senderLine: string|null, street: string|null, postalCode: string|null, city: string|null, countryCode: string|null, phone: string|null, email: string|null, website: string|null, taxNumber: string|null, bankDetails: string|null, footerText: string|null, logoDataUrl: string|null }`. Logo nur `data:image/png;base64,...` oder `data:image/jpeg;base64,...`; SVG und andere MIME-Typen verboten; maximal 512 KiB dekodierte Daten.

`LetterCreateRequest`:

```json
{
  "title": "Rückfrage zum Auftrag",
  "template": "QUESTION_APPROVAL",
  "layout": "CLASSIC",
  "customerId": "uuid-or-null",
  "vehicleId": "uuid-or-null",
  "workOrderId": "uuid-or-null",
  "parentLetterId": null,
  "recipient": { "name": "Max Beispiel", "company": null, "street": "Werkstattweg 1", "postalCode": "12345", "city": "Musterstadt", "countryCode": "DE", "email": null },
  "subject": "Freigabe erbeten",
  "body": { "schemaVersion": 1, "blocks": [] },
  "sender": { "companyName": "Grivko Werkstatt", "senderLine": null, "street": null, "postalCode": null, "city": null, "countryCode": "DE", "phone": null, "email": null, "website": null, "taxNumber": null, "bankDetails": null, "footerText": null, "logoDataUrl": null }
}
```

Felder alle erforderlich, Nullable-Felder explizit `null`; `customerId`, `vehicleId`, `workOrderId`, `parentLetterId` dürfen `null` sein. `sender` ist beim Create der vom Client zuvor gelesene/editiert übergebene Absender-Snapshot. `POST` ignoriert keine Felder stillschweigend; serverseitig belegte IDs und Tenant-/Erstellerinformationen sind nicht Teil des Requests.

`LetterUpdateRequest` hat exakt dieselben Felder wie `LetterCreateRequest` außer `parentLetterId` (unveränderlich nach Anlage). Kontextangaben und Empfänger-/Absenderangaben bleiben im Entwurf editierbar, vorbehaltlich der Konsistenzvalidierung.

`LetterDto`:

```json
{
  "id": "uuid", "status": "DRAFT", "version": 1, "legacyStatus": "UNKNOWN", "legacyReviewRequired": true,
  "title": "Rückfrage zum Auftrag", "template": "QUESTION_APPROVAL", "layout": "CLASSIC",
  "customerId": "uuid-or-null", "vehicleId": "uuid-or-null", "workOrderId": "uuid-or-null",
  "parentLetterId": null, "recipient": {}, "subject": "Freigabe erbeten", "body": {}, "sender": {},
  "createdByUserId": "uuid", "createdAt": "2026-12-07T10:00:00Z", "updatedAt": "2026-12-07T10:00:00Z",
  "finalizedAt": null, "cancelledAt": null, "cancellationReason": null,
  "documentId": null, "pdfFileName": null, "pdfSizeBytes": null, "pdfSha256": null
}
```

`GET /{id}` liefert dieses DTO für Draft, Finalized und Cancelled. `legacyStatus` hat den Typ `LegacyStatus|null`, wobei `LegacyStatus=UNKNOWN` der einzige derzeit definierte Wert ist; für nicht-legacy Briefe ist es `null`. `legacyReviewRequired` ist immer ein nicht-nullbarer Boolean: für jeden von Migration `0032` markierten Altbrief `true`, für jeden regulär neu erstellten Brief `false`. `status=DRAFT` allein bedeutet daher nicht, dass der Brief editierbar ist.

Für `legacyReviewRequired=true` gilt ein deterministischer GET-Fallback: Wenn `body` als neues `BodyDocument` fehlt, wird der alte gespeicherte `Body` verlustfrei als ein einzelner Plain-Text-Absatz ausgegeben (Zeilenumbrüche bleiben Textzeilenumbrüche; keine HTML-/Markdown-Interpretation, keine Platzhalterauswertung). Fehlende neue `recipient`-Snapshotwerte werden aus `RecipientName`, `RecipientCompany`, `RecipientStreet`, `RecipientPostalCode`, `RecipientCity` und `RecipientEmail` übernommen; `countryCode` ist `null`, sofern kein alter Feldwert existiert. Vorhandene neue Snapshotwerte haben Vorrang. `GET /{id}` bleibt lesend und verändert weder Legacy-Felder noch `LegacyReviewRequired` oder Dokumente. Die UI muss den Legacy-Status und den gesperrten Zustand anhand des Flags eindeutig anzeigen.

Entwurfsantworten haben `finalizedAt`, Stornofelder und PDF-Metadaten `null`. Finale/stornierte Antworten liefern Werte des festgeschriebenen Snapshots und PDF-Metadaten; `documentId` referenziert das gespeicherte finale Dokument.

`LetterListItemDto { id: UUID, status: LetterStatus, version: integer, title: string, recipientDisplayName: string, subject: string|null, customerId: UUID|null, workOrderId: UUID|null, parentLetterId: UUID|null, createdAt: DateTimeOffset, updatedAt: DateTimeOffset, finalizedAt: DateTimeOffset|null, cancelledAt: DateTimeOffset|null }`; `LetterListDto { items: LetterListItemDto[], page: integer, pageSize: integer, total: integer }`.

`LetterSettingsDto { enabled: boolean, sender: SenderSnapshotDto, updatedAt: DateTimeOffset }`. `LetterSettingsRequest { enabled: boolean, sender: SenderSnapshotDto }`.

`LetterCatalogDto { layouts: LetterLayout[], templates: LetterTemplate[], placeholders: PlaceholderDescriptor[], statusValues: LetterStatus[] }`; `PlaceholderDescriptor { token: string, label: string, contexts: LetterContext[] }`; `LetterContext = "FREE"|"CUSTOMER"|"WORK_ORDER"`.

`PreviewRequest { expectedVersion: integer }`; Vorschau verwendet ausschließlich gespeicherten Draft-Stand. `FinalizeRequest { expectedVersion: integer }`. `CancelRequest { expectedVersion: integer, reason: string }`. Cancel-Reason ist Pflicht.

`LegacyAdoptionRequest { confirmation: "COPY_TO_NEW_DRAFT" }`. Das Literal ist die ausdrückliche Bestätigung zur Erstellung einer separaten Kopie. Weitere Requestfelder sind nicht erlaubt; Änderungen an den kopierten Inhalten erfolgen anschließend am neuen Draft. `POST /{id}/adopt` ist ausschließlich für `legacyReviewRequired=true` zulässig und verlangt aktive Modul- sowie `letters.manage`-Berechtigung. Es erzeugt einen neuen regulären `DRAFT` mit neuer ID und Version `1`, `parentLetterId` auf den Legacy-Brief, `legacyStatus=null`, `legacyReviewRequired=false`; es kopiert den lesbaren Titel, Empfänger und Body-Fallback als Plain Text, setzt ein unterstütztes Standardtemplate/-layout und nutzt das aktuelle Senderprofil. Alte Kontext-IDs werden nur übernommen, falls sie tenant-validiert und untereinander konsistent sind; andernfalls bleiben die neuen Kontext-IDs `null`. Der neue Draft muss vor Finalisierung editierbar sein. Der Legacy-Datensatz und sein Dokumentdatensatz werden nicht verändert. Ein wiederholter Aufruf erzeugt jeweils einen eigenständigen neuen Draft, nur bei erneuter expliziter Bestätigung.

### 3.3 Status und Enums

- `LetterStatus = DRAFT | FINALIZED | CANCELLED`. Bei `legacyReviewRequired=true` ist `DRAFT` ein gespeicherter Altstatus und kein bearbeitbarer Draft.
- `LegacyStatus = UNKNOWN` (nur für bestehende Briefe aus Migration `0032`; `null` für neue Briefe).
- `LetterLayout = CLASSIC | COMPACT | SERVICE_REPORT`.
- `LetterTemplate = APPOINTMENT_HANDOVER | QUESTION_APPROVAL | STATUS_PICKUP | GENERAL_MESSAGE`.
- `LetterContext = FREE | CUSTOMER | WORK_ORDER`.
- `LetterStatus`-Übergänge: `DRAFT -> FINALIZED`; `FINALIZED -> CANCELLED`; `CANCELLED` terminal. Es gibt keinen Rückweg und kein Löschen. Korrektur/Neuausgabe: `POST /` mit `parentLetterId` auf einen Brief desselben Tenants; Bezug darf auch auf einen stornierten Brief zeigen.

## 4. Validierung

Validierung erfolgt serverseitig vor jeder Speicherung und erneut vollständig vor Finalisierung. Strings werden Unicode-normalisiert (NFC), Rand-Leerraum entfernt; leere optionale Strings werden als `null` persistiert. Steuerzeichen außer Zeilenumbruch/Tab werden verworfen oder mit `400 validation_failed` zurückgewiesen (einheitlich zurückweisen). JSON-Größenlimit Request 256 KiB.

- `title`: erforderlich, 1..240 Zeichen nach Trim; kein CR/LF.
- `subject`: optional, max. 500 Zeichen, einzeilig.
- `recipient.name/company`: max. 240; `street` 300; `postalCode` 30; `city` 160; `countryCode` genau ISO-3166-1 alpha-2 uppercase; `email` max. 320 und syntaktisch gültig.
- `sender.companyName`: erforderlich, 1..240; `senderLine` max. 500; Straße 300; PLZ 30; Ort 160; Telefon 100; E-Mail 320 syntaktisch gültig; Website 320 als `https` URL ohne Zugangsdaten; Steuernummer 120; Bankdaten 1000; Fußtext 2000.
- Rich Text `schemaVersion` muss `1` sein; maximal 200 Blöcke, 100 Runs je Absatz/Listenelement, 1000 Zeichen pro Run und 20.000 Zeichen gesamt; Listen maximal 100 Items. Nur die oben genannten Typen, Alignment- und Markwerte. Unbekannte Felder, nicht unterstützte JSON-Typen, HTML-Tags/Entities, `javascript:`, `data:` (außer Logo), URLs, externe Ressourcen, Inline-Styles, Skripte oder Eventattribute ergeben `400 rich_text_invalid`.
- Layout und Template müssen exakte Enumwerte sein. `SERVICE_REPORT` verlangt `workOrderId`; sonst `422 template_context_invalid`. Jede Vorlage darf weitere kontextabhängige Pflichtfelder im Catalog deklarieren; diese Liste ist verbindlich für den Client und wird serverseitig durchgesetzt.
- Beziehungen: `vehicleId` muss tenant-eigen sein. Wenn `customerId` gesetzt ist, muss Fahrzeug diesem Kunden gemäß bestehender Fahrzeugzuordnung zugeordnet sein. Wenn `workOrderId` gesetzt ist, muss der Auftrag tenant-eigen sein; gesetzter `customerId` muss Auftragskunde sein; `vehicleId` muss Auftragsfahrzeug sein. Bei fehlendem `customerId` wird er aus dem Auftrag übernommen. Fremde oder inkonsistente Beziehungen werden als `404 resource_not_found` (fremd/fehlend) bzw. `422 context_mismatch` (tenant-eigene, widersprüchliche IDs) behandelt. `parentLetterId` muss ein tenant-eigener Brief sein.
- Platzhalter: unterstützte Tokens werden durch `/catalog` pro Kontext ausgewiesen. Nur Tokens aus der Whitelist sind erlaubt. Unbekannte Tokens -> `422 placeholder_not_allowed`; fehlende Werte im Kontext bei Finalisierung -> `422 placeholder_value_missing` und Liste der Token-Namen ohne personenbezogene Werte.
- Stornogrund: erforderlich, Trim-Länge 5..1000.
- PDF-Ausgabe: A4, deutschsprachiges Layout, keine externen Ressourcen. Semantischer Briefinhalt und Layout ergeben sich aus dem eingefrorenen Snapshot und der gespeicherten Renderer-Version. Eine erneute Ausführung des Renderers muss keine byte-identische Datei ergeben, da interne Dokument-IDs oder PDF-Metadaten variieren können. Vorschau darf Datum/Uhrzeit nur aus dem Draft-Preview-Zeitpunkt beziehen und ist ausdrücklich nicht die finale Datei.

Whitelist mindestens: `{{workshop.name}}`, `{{workshop.street}}`, `{{workshop.postalCode}}`, `{{workshop.city}}`, `{{workshop.phone}}`, `{{workshop.email}}`, `{{customer.name}}`, `{{customer.firstName}}`, `{{customer.lastName}}`, `{{customer.company}}`, `{{customer.street}}`, `{{customer.postalCode}}`, `{{customer.city}}`, `{{vehicle.make}}`, `{{vehicle.model}}`, `{{vehicle.licensePlate}}`, `{{vehicle.vin}}`, `{{workOrder.number}}`, `{{workOrder.appointmentAt}}`, `{{workOrder.status}}`. `/catalog` darf kontextabhängig Teilmengen liefern, aber keine dynamische Auswertung freier Property-Namen zulassen. Fehlende Werte dürfen nicht still als leere Zeichenfolge finalisiert werden.

## 5. Berechtigungen und Tenant-Grenzen

Neue serverseitige Berechtigungen: `letters.read` und `letters.manage`. Vorhandene Werkstatt-Owner- und Admin-Rollen erhalten beide Berechtigungen über die Rollen-/Berechtigungsinitialisierung. Benutzerdefinierte Rollen erhalten keine automatische Berechtigungszuweisung; ein Owner/Admin muss sie explizit erteilen. `letters.manage` berechtigt zu Entwurfserstellung/-änderung, Finalisierung, Absenderprofiländerung und Stornierung. Lesen, Listen, Catalog, Preview und PDF-Abruf erfordern `letters.read`. Manage impliziert nicht automatisch Read; bei UI-Nutzung benötigen Manager beide Grants.

Jede Abfrage und Mutation bindet Tenant-ID aus `ITenantContext`; Ressourcenauflösung, Dokumentzugriff, Elternbrief, Kunde/Fahrzeug/Auftrag, Moduleinstellungen und Listenfilter sind tenant-gefiltert. Bei jeder Dokumentausgabe muss die zugehörige Letter-ID und Tenant-ID erneut geprüft werden. Keine vom Client gelieferte Tenant-ID darf Datenzugriff steuern. Antwortdetails unterscheiden nicht zwischen fremdem und unbekanntem Datensatz.

## 6. Fehlervertrag

Alle Fehler außer binärem PDF-Download verwenden:

```json
{
  "code": "validation_failed",
  "message": "Die Anfrage ist ungültig.",
  "correlationId": "uuid",
  "fieldErrors": [{ "field": "title", "code": "required" }]
}
```

`fieldErrors` ist stets Array (leer, wenn nicht feldbezogen). Keine Stacktraces, SQL-Details oder fremden Datensatzwerte. Festgelegte Codes:

| HTTP | `code` | Bedeutung |
|---|---|---|
| 400 | `validation_failed` | DTO-, Query- oder Feldvalidierung fehlgeschlagen |
| 400 | `rich_text_invalid` | Inhalt außerhalb erlaubter Rich-Text-Grammatik |
| 401 | `unauthorized` | Authentifizierung/Tenantkontext fehlt |
| 403 | `forbidden` | Berechtigung fehlt |
| 404 | `resource_not_found` | Nicht vorhanden oder anderer Tenant |
| 409 | `letters_module_disabled` | Modul deaktiviert |
| 409 | `letter_not_editable` | Aktion für aktuellen Status unzulässig, einschließlich Legacy-Review-Sperre |
| 409 | `legacy_pdf_unavailable` | Legacy-Brief hat keine nachweisbaren PDF-Bytes; leere `0027`-Dokumente werden nicht ausgeliefert oder neu gerendert |
| 409 | `legacy_review_required` | Legacy-Brief ist für Editieren, Finalisieren und Stornieren gesperrt; zuerst als neuen Brief übernehmen |
| 400 | `legacy_adoption_confirmation_required` | Übernahmebestätigung fehlt oder ist nicht exakt `COPY_TO_NEW_DRAFT` |
| 409 | `letter_version_conflict` | Optimistische Version veraltet; Response enthält aktuelle `version`, keinen Body-Inhalt |
| 409 | `letter_already_finalized` | Wiederholte Finalisierung; finale Ressource bleibt unverändert |
| 422 | `context_mismatch` | Tenant-eigene Kontext-IDs widersprechen einander |
| 422 | `template_context_invalid` | Vorlagenkontext fehlt/ist unzulässig |
| 422 | `placeholder_not_allowed` | Token nicht in Whitelist/im Kontext freigegeben |
| 422 | `placeholder_value_missing` | Freigegebener Kontextwert fehlt |
| 422 | `pdf_render_failed` | PDF konnte nicht erstellt werden; keine Finaldaten persistiert |
| 500 | `internal_error` | Nicht offengelegter interner Fehler |

`401/403` folgen Middleware-Konventionen; falls diese nicht denselben Fehlerbody bereitstellen, bleibt Status maßgeblich. Fehler bei Finalisierung dürfen nie teilweise gespeicherte Dokumente oder Snapshotdaten hinterlassen.

## 7. Versionierung, Finalisierung und PDF-Speicherung

Jeder reguläre Draft besitzt positive ganzzahlige `version`, initial `1`. `GET /{id}` und jede erfolgreiche Schreibantwort liefern `ETag: "{version}"`. `PUT`, `finalize`, `cancel` verlangen `If-Match: "{expectedVersion}"`; Request-DTO `expectedVersion` muss denselben Wert enthalten. Abweichung zwischen Header und Body -> `400 validation_failed`. Update erfolgt als atomare Compare-and-Swap-Bedingung auf Tenant, Brief-ID, `status=DRAFT`, `legacyReviewRequired=false` und `version`; erfolgreicher Schreibzugriff erhöht Version exakt um eins. Veraltete Version -> `409 letter_version_conflict` ohne mutierende Nebenwirkung. Legacy-Datensätze mit `legacyReviewRequired=true` werden unabhängig von ihrer Version und ihrem `DRAFT`-Status für `PUT`, `finalize` und `cancel` mit `409 legacy_review_required` abgewiesen. `POST /{id}/adopt` ist die einzige mutierende Ausnahme und schreibt ausschließlich einen neuen Datensatz.

Finalisierung führt genau einmal und in einer DB-Transaktion folgende Schritte aus: Draftversion prüfen; Beziehungen/Modul/Berechtigung/Platzhalter erneut validieren; alle Referenzwerte auflösen; Sender-, Empfänger-, Kontext-, Layout-, Template-, Rich-Text- und gerenderte Platzhalterwerte als unveränderlichen Snapshot speichern; PDF aus Snapshot und festgelegter Renderer-Version rendern; exakt diese Bytes als genau ein `Document` mit `ContentType=application/pdf`, `Content`, `SizeBytes`, `LetterId`, `CustomerId`, `VehicleId`, `WorkOrderId`, `UploadedByUserId` und `Category=Brief` persistieren; Letter auf `FINALIZED` setzen, `FinalizedAt`/Renderer-Version/PDF-SHA-256 referenzieren und Version erhöhen; Audit-Ereignis schreiben. Commit nur, wenn alle Schritte gelingen. SHA-256 wird über die gespeicherten Bytes berechnet und dient der Integritätsprüfung, nicht als Ersatz für die Bytes. Nach erfolgreicher Finalisierung wird der Renderer für diesen Brief nicht erneut ausgeführt. Jeder weitere Aufruf von `POST /{id}/finalize`, auch mit derselben Version, liefert `409 letter_already_finalized`; Snapshot, PDF-Bytes, Hash und sonstiger Artefaktbestand bleiben unverändert. `GET /{id}/pdf` liefert ausschließlich die gespeicherten Bytes aus `Document.Content`; es darf hierfür niemals neu gerendert werden. Daher wird bytegenaue Identität zwischen separaten Renderings aus demselben Snapshot ausdrücklich nicht zugesichert.

Finalisierte Inhalte, PDF-Bytes, Sender-/Empfänger-Snapshot, Kontext-Snapshot, Vorlagen-/Layoutversion und Dokumentbezug sind unveränderlich. Stornierung setzt ausschließlich Status, Zeitpunkt, Grund, Benutzer/Auditdaten; PDF und Snapshots bleiben erhalten. Korrektur erzeugt Folgebrief mit Parent-Bezug; das alte Dokument bleibt mit dem ursprünglichen Brief verbunden. Für Legacy-Datensätze wird `GET /{id}/pdf` nur dann mit `200` beantwortet, wenn bereits nicht-leere, nachweisbare PDF-Bytes zugeordnet sind; die von `0027` angelegten leeren Dokumente gelten nicht als PDF. Andernfalls liefert der Endpunkt `409 legacy_pdf_unavailable` und erzeugt oder persistiert keine PDF-Bytes. `POST /{id}/preview` ist für Legacy-Briefe ebenfalls nicht verfügbar (`409 legacy_review_required`), da keine validierte editierbare Draftfassung vorliegt.

## 8. Minimale Daten-/Schemaänderungen und Migration

**Migration 0032 ist die festgelegte DBA-Baseline für den Altbestand**: bestehende Letters erhalten `Status=DRAFT`, `LegacyStatus=UNKNOWN`, `LegacyReviewRequired=true`. Die bestehenden leeren Dokumente aus `0027` bleiben unverändert. Es wird kein `FINALIZED`-Status und kein historisches PDF gesetzt oder vorgetäuscht. Neue Briefgenerator-Funktionen erfordern darüber hinaus Schemaänderungen für reguläre Drafts, Finalisierung und Dokument-Snapshots; diese sind separat zu planen. Dieser Auftrag erstellt oder appliziert keine Migration.

Minimale Erweiterung des bestehenden Modells, keine neue Letter-/Document-Subsystemarchitektur:

- `letters`: bereits durch Migration `0032` belegte `Status`, `LegacyStatus`, `LegacyReviewRequired` für den Altbestand erhalten; keine davon abweichende Backfill-Semantik. Für reguläre neue Briefe `Version`, `Template`, `Layout`, `CustomerId`, `VehicleId`, `WorkOrderId`, `ParentLetterId`, JSONB `RecipientSnapshot`, `SenderSnapshot`, `BodyDocument`, `ContextSnapshot`, `FinalizedAt`, `CancelledAt`, `CancellationReason`, `CancelledByUserId`, `RendererVersion`, `PdfSha256`; vorhandene Beziehung über `documents.LetterId` weiterverwenden, keinen konkurrierenden Dokument-FK einführen.
- Bestehendes `documents.Content bytea` ist Speicherort neuer unveränderlicher PDF-Bytes. Für Legacy-Dokumente gibt es keinen PDF-Backfill. Leere Platzhalterdokumente aus `0027` bleiben unverändert und sind nie als PDF auszugeben.
- FK und Tenant-Konsistenz für Kunden/Fahrzeug/Auftrag/Parent/Dokument mit bestehenden Mustern sichern; Tenant-übergreifende Beziehungen verbieten. Finaldaten nur bei `Status=FINALIZED|CANCELLED`, Stornofelder nur bei `CANCELLED` per Constraints soweit praktikabel.
- Berechtigungskatalog und Rolleninitialisierung um `letters.read`/`letters.manage` erweitern; Zuordnung ausschließlich Owner/Admin, keine benutzerdefinierten Rollen automatisch migrieren.
- Bestehende `SentAt` ist semantisch für diesen Umfang nicht zu verwenden; kein Versand wird eingeführt. Altfeld nicht mehr als Statusindikator zurückgeben.

Vor Implementierung muss der Datenbank-Architekt ein konkretes Backfill-/Constraint-Design für bereits angelegte Briefe und leere `documents` mit dem Coordinator abstimmen. Irreversible Datenänderungen oder das Löschen alter Daten sind nicht Bestandteil dieses Vertrags.

**Risiken/Abhängigkeiten:** Der GET-Fallback muss alte Spalten eindeutig von neuen Snapshotfeldern unterscheiden; sonst könnten Legacy-Inhalte versehentlich als freigegebene Finaldaten erscheinen. Der Anzeige-Fallback ist daher strikt lesend und Plain Text. `LegacyReviewRequired` ist ein harter serverseitiger Schreibschutz, kein UI-Hinweis. Das Vorhandensein eines `Document`-Datensatzes oder `SizeBytes>0` alleine beweist kein historisches finales PDF; es sind nur bereits gespeicherte, nicht-leere und als PDF gekennzeichnete Bytes abrufbar. Migration 0032 und ihre Backfill-Wirkung müssen in Integrationsplanung übernommen werden; sie wird hier weder geändert noch ausgeführt.

## 9. Akzeptanzkriterien

1. Owner/Admin kann `letters.read` und `letters.manage` verwenden; eine benutzerdefinierte Rolle ohne explizite Grants erhält bei geschützten Routen `403`.
2. Deaktiviertes Modul verhindert Catalog, Liste, Draft-, Preview-, Finalize-, Cancel- und PDF-Aktionen mit definiertem `409`; Modulstatus/-konfiguration bleibt lesbar/änderbar.
3. Ein Brief kann ohne Kunden-/Fahrzeug-/Auftrags-ID begonnen und als Draft gespeichert werden.
3a. Ein Brief aus Migration `0032` liefert in `GET /{id}` `status=DRAFT`, `legacyStatus=UNKNOWN`, `legacyReviewRequired=true`; alte `Body`- und Empfängerfelder werden deterministisch lesbar ausgegeben, ohne den Datensatz oder das Dokument zu ändern.
3b. Legacy-Briefe können nicht aktualisiert, in Vorschau gerendert, finalisiert oder storniert werden; alle Schreibversuche liefern `409 legacy_review_required`. Kein Endpunkt kann `legacyReviewRequired` deaktivieren.
3c. PDF-Abruf eines Legacy-Briefs ohne nicht-leere nachweisbare PDF-Bytes liefert `409 legacy_pdf_unavailable`; leere `0027`-Dokumente werden weder als PDF ausgegeben noch verändert.
3d. Übernahme eines Legacy-Briefs ohne exakte `confirmation: "COPY_TO_NEW_DRAFT"` wird abgewiesen. Mit Bestätigung entsteht ein neuer regulärer Draft mit `parentLetterId`, kopierten lesbaren Legacy-Angaben, editierbarem Inhalt und `legacyReviewRequired=false`; Ursprung und Legacy-Dokument bleiben unverändert.
4. Beginnen aus Kunden-/Auftragskontext liefert passende Vorausfüllwerte; alle vorgesehenen Empfänger- und Absenderwerte bleiben bis zum Finalisieren editierbar.
5. Inkonsistente oder fremde Tenant-IDs können weder ausgelesen noch in Brief oder Dokument übernommen werden; Antworten offenbaren fremde Ressource nicht.
6. Nur die drei Layouts und vier Templates sind akzeptiert; Template-Kontextregeln und A4 werden durchgesetzt.
7. Rich-Text-Parser akzeptiert nur die definierte Grammatik. HTML/Scripts/Links/Remote-Assets werden abgewiesen; keine Nutzereingabe kann Renderer oder Server-seitige Ressourcenwahl steuern.
8. Platzhalter-Catalog ist whitelist-basiert; unbekannte und im Kontext leere Platzhalter blockieren Finalisierung nachvollziehbar.
9. Nebenläufige Draft-Updates mit derselben Version führen genau einen Erfolg und für die übrigen Requests `409 letter_version_conflict` herbei; keine verlorenen Änderungen.
10. Erfolgreiches Finalisieren rendert genau einmal und speichert Snapshot, exakte PDF-Bytes, deren SHA-256, Dokumentzuordnung und Audit-Eintrag atomar. Bei Rendering-/Persistenzfehler gibt es keinen finalen Teilzustand.
11. Jeder PDF-Download liefert bytegenau das einmal gespeicherte finale Artefakt mit übereinstimmendem SHA-256, auch wenn `LetterSettings` später geändert wird; der Download löst kein Rendering aus.
11a. Ein wiederholter Finalisierungsaufruf liefert `409 letter_already_finalized`, führt keinen Renderer-Lauf aus und verändert keinerlei finalen Artefaktbestand.
11b. Semantischer Inhalt und Layout des finalen Briefs sind durch Frozen Snapshot und Renderer-Version bestimmt. Der Vertrag verlangt keine byte-identische Neuerzeugung aus demselben Snapshot, da Renderer-Interna wie `DocumentId` oder PDF-Metadaten variieren können.
12. Finalisierte Briefe sind nicht editierbar oder löschbar. Stornierung bewahrt PDF/Snapshot und protokolliert Akteur, Zeitpunkt und Grund.
13. Korrektur/Neuausgabe entsteht als neuer Draft mit Parent-Bezug; der Parent bleibt unverändert.
14. PDF-Download liefert `application/pdf`, sicheren serverseitig erzeugten Dateinamen und ausschließlich tenant-validierte Dokumentbytes; Vorschau verändert keine persistenten Daten.
15. API/OpenAPI dokumentiert DTOs, Enums, Fehlercodes, Berechtigungen und Concurrency. Migration 0032 wird als verbindlicher vorhandener Altbestand berücksichtigt; keine Migration wird in diesem Vertragsschritt erstellt oder angewendet.
16. Legacy-Review-Flag und Status-/PDF-Fallbacks sind in Tests sowohl für leere `0027`-Dokumente als auch für reguläre neue Briefe abgedeckt; insbesondere wird nachgewiesen, dass GET und Übernahme den Ursprung nicht verändern.

## 10. Explizit nicht enthalten

E-Mail- oder Postversand, Versandstatus, Zustellnachweise, externe PDF-/Template-Dienste, externe Schrift-/Bildressourcen, zusätzliche Sprachen, Briefpapier-Editor, frei definierbare HTML-Templates, Währungs-/Betragslogik ohne fachlichen Bedarf, mobile Umsetzung und Produktionsdeployment.
