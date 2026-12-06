# WerkstattOS Mobile

## iOS development

The iOS platform project is located in `ios/` and is generated for the Flutter application in `lib/`.

The app uses the production API by default: `https://werkstatt-api.kleverweb.de/api/v1`.

For local development, override it explicitly:

```bash
flutter pub get
flutter run -d ios --dart-define=API_BASE_URL=http://localhost:8080/api/v1
```

For a physical iPhone, use the Mac's LAN address instead of `localhost` and run the API so it is reachable from the device. Production builds must use an HTTPS API URL.

The iOS project requires CocoaPods and an Apple development team/signing setup for device deployment. `flutter build ios --no-codesign` is useful for compile verification.
