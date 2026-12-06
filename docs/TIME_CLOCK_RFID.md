# RFID-Stempeluhr im lokalen Netzwerk

Die RFID-Stempeluhr verwendet einen eigenen Geräte-Schlüssel. Sie benötigt keinen Mitarbeiter-Login und darf nur aus dem vertrauenswürdigen lokalen Netzwerk erreichbar sein.

## Einrichtung

1. Im Web-Login als Administrator anmelden.
2. Ein Gerät anlegen:

```http
POST http://localhost:8080/api/v1/time-clock/devices
Authorization: Bearer <admin-token>
Content-Type: application/json

{
  "name": "Stempeluhr Werkstatt",
  "apiKey": "ein-langer-geheimer-geräteschlüssel",
  "locationId": null
}
```

Der Klartext-Geräteschlüssel wird nicht gespeichert. Die Stempeluhr muss ihn anschließend im HTTP-Header `X-Timeclock-Key` mitsenden.

3. Eine RFID-Karte einem aktiven Mitarbeiter zuordnen:

```http
POST http://localhost:8080/api/v1/time-clock/cards
Authorization: Bearer <admin-token>
Content-Type: application/json

{
  "employeeId": "<employee-uuid>",
  "cardKey": "<vom-lesegerät-gelesener-key>",
  "label": "Karte Dennis"
}
```

Auch der Karten-Key wird nur als SHA-256-Hash gespeichert.

## Öffentliche Geräte-Endpunkte

Erreichbar unter `http://<IP-des-API-Hosts>:8080/api/v1/public/time-clock`.

### Verbindung prüfen

```http
GET /ping
```

### RFID-Ereignis senden

```http
POST /events
X-Timeclock-Key: ein-langer-geheimer-geräteschlüssel
Content-Type: application/json

{
  "cardKey": "<vom-lesegerät-gelesener-key>",
  "action": "clock_in"
}
```

Erlaubte Aktionen:

- `clock_in` – einstempeln
- `break_start` – Pause starten
- `break_end` – Pause beenden
- `clock_out` – ausstempeln

### Live-Chip-Zuweisung

#### Gerätefreigabe und Provisionierung

Administratoren können unter **Einstellungen → Stempeluhren** eine Hardware-ID
für den aktuellen Tenant freigeben. Die Hardware-ID wird nicht vom Gerät frei
gewählt und kann tenantübergreifend nur einmal verwendet werden. Nach der
Freigabe provisioniert sich die Firmware einmalig über:

```http
POST /api/v1/public/time-clock/device/provision?hardwareId=AA%3ABB%3ACC%3ADD%3AEE%3AFF&firmwareVersion=1.2.3&deviceType=ESP32
X-Timeclock-Key: <globaler-bootstrap-schlüssel>
Content-Type: application/json

{"hardwareId":"AA:BB:CC:DD:EE:FF","firmwareVersion":"1.2.3","deviceType":"ESP32"}
```

Vor der Freigabe antwortet der Server mit `202`. Nach der Freigabe liefert er
einmalig `200 {"deviceId":"...","deviceToken":"..."}`. Die Firmware muss
beide Werte dauerhaft in NVS speichern. Der Token wird serverseitig nur als
Hash gespeichert und nicht in der Weboberfläche angezeigt.

Der Bootstrap-Key wird danach **nicht mehr bei normalen Geräteaufrufen
übertragen**. Er ist ausschließlich für `/device/provision` vorgesehen. Alle
geschützten Geräteaufrufe benötigen `X-Device-Token`; zusätzlich muss die
übermittelte `deviceId` exakt zum Token gehören und das Gerät aktiv sein.
Die bisherigen Demo-Geräteschlüssel sind damit nicht mehr ausreichend. Für
echten Betrieb muss `TIME_CLOCK_BOOTSTRAP_KEY` durch einen langen zufälligen
Wert ersetzt werden; HTTPS bleibt zwingend.

Die Webverwaltung startet eine serverseitige 60-Sekunden-Session. Das Gerät muss
vor jedem Online-Attendance-Status zuerst den Scan-Endpunkt aufrufen:

```http
POST /card-scan
X-Timeclock-Key: <globaler-bootstrap-schlüssel>
X-Device-Token: <provisionierter-device-token>
Content-Type: application/json

{"deviceId":"clock-terminal-01","cardKey":"04A37F91","scanId":"A1B2C3D4-11223344-55667788"}
```

Antworten sind `200` mit genau einem `result`:

- `{"result":"assigned","employeeName":"Max Mustermann","sessionId":"..."}`
- `{"result":"normal"}` – normale Status-/Attendance-Verarbeitung fortsetzen
- `{"result":"unassigned"}` – unbekannter Chip, kein Attendance-Event erzeugen
- `{"result":"disabled"}` – deaktivierter Chip, Attendance verweigern
- `409 {"result":"conflict","reason":"already_assigned"}` – fremdem Mitarbeiter zugeordnet; die Session bleibt offen

`scanId` ist idempotent: Wiederholungen liefern dasselbe Ergebnis. Die API
authentifiziert das Gerät über `X-Timeclock-Key` und prüft zusätzlich die
registrierte Gerätebindung. Assignment-Scans werden in einer PostgreSQL-
Transaktion mit Advisory-Lock pro Gerät verarbeitet; ein erfolgreicher Scan
erzeugt keinen Attendance-Eintrag. Offline- bzw. nachträglich synchronisierte
Scans können keine Assignment-Session bedienen.

Die mitgelieferte ESP32-Firmware muss `POST /card-scan` online vor dem normalen
Statusabruf ausführen und bei `assigned`, `unassigned`, `disabled` oder `conflict`
sofort stoppen. Bei Timeout/Netzfehler darf sie nur den bestehenden Offline-
Attendance-Cache verwenden; ein unbekannter Offline-Chip bleibt nicht zugewiesen.

`clock-in`, `in`, `pause`, `clock-out` und `out` werden ebenfalls akzeptiert.

Für ein einfaches Lesegerät, das bei jedem Scan immer `clock_in` sendet, arbeitet
`clock_in` als Umschalter: Beim ersten Scan wird eingestempelt, beim nächsten
Scan wird ausgestempelt. Eine aktive Pause muss vor dem Umschalten beendet werden.

Beispielantwort:

```json
{
  "employeeId": "...",
  "employeeName": "Max Mustermann",
  "employeeNumber": "MA-001",
  "deviceName": "Stempeluhr Werkstatt",
  "action": "clock_in",
  "state": "working",
  "serverTimestamp": "2026-10-13T08:00:00Z",
  "clockInAt": "2026-10-13T08:00:00Z",
  "clockOutAt": null,
  "activeBreakAt": null,
  "grossSeconds": 0,
  "breakSeconds": 0,
  "netSeconds": 0
}
```

Die API-Zeit ist maßgeblich und wird in UTC gespeichert. `clock_out` während einer offenen Pause wird mit `break_must_be_ended_first` abgelehnt. Ein RFID-Key, der keiner aktiven Karte zugeordnet ist, erhält `404 rfid_card_not_registered`; ein ungültiger Geräte-Key erhält `401`.

## LAN-Betrieb

Docker veröffentlicht die API weiterhin auf Port `8080` (`0.0.0.0:8080->8080`). Das Lesegerät verwendet nicht `localhost`, sondern die lokale IP-Adresse des Rechners, auf dem Docker läuft, zum Beispiel:

```text
http://192.168.178.25:8080/api/v1/public/time-clock/events
```

Die lokale IP kann auf macOS mit `ipconfig getifaddr en0` bzw. `ipconfig getifaddr en1` ermittelt werden. Die macOS-Firewall und das WLAN müssen Zugriffe auf TCP 8080 erlauben. Der Port sollte nicht am Router ins Internet weitergeleitet werden.
