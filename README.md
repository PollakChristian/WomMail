# WomMail – E-Mail & Aufgaben

Ein bewusst einfaches E-Mail- und Aufgabenprogramm für Windows 10/11 im Design von Christian Pollak.

## Was es kann

**E-Mail**
- Mehrere Konten: IMAP (GMX, WEB.DE, T-Online, Gmail, iCloud, eigene Domain …) und Outlook (Outlook.com, Hotmail, Live, Microsoft 365)
- Ordner anzeigen, E-Mails lesen, suchen, als gelesen/ungelesen markieren, löschen (in den Papierkorb)
- Neue E-Mail, Antworten, Allen antworten, Weiterleiten – mit Dateianhängen und Signatur
- Anhänge speichern
- **E-Mail als PDF speichern** – Anhänge wahlweise in die PDF einbetten, separat in einen Ordner daneben ablegen oder weglassen
- Externe Bilder werden zum Schutz der Privatsphäre blockiert (Lesebestätigungen per Zählpixel), Skripte in E-Mails sind immer aus
- Automatische Prüfung auf neue E-Mails (einstellbar)

**Aufgaben**
- Ansichten: Heute, Geplant, Wichtig, Alle, Erledigt
- Fälligkeitsdatum, Stern für „wichtig“, Notizen
- **„Als Aufgabe“**: aus einer E-Mail mit einem Klick eine Aufgabe machen

**Tastenkürzel:** `Strg+N` neue E-Mail · `Strg+R` antworten · `F5` aktualisieren · `Entf` löschen · `Strg+Enter` senden · `Strg+T` neue Aufgabe · `Strg+P` als PDF speichern

## Installation

1. Unter **[Releases](../../releases/latest)** das passende Setup herunterladen:
   - `WomMail-Setup-x64.exe` – normale PCs (Intel/AMD)
   - `WomMail-Setup-arm64.exe` – ARM-Geräte (Snapdragon, Parallels auf dem Mac)
2. Setup starten und den Anweisungen folgen. Erscheint „Der Computer wurde durch Windows geschützt“, auf **Weitere Informationen → Trotzdem ausführen** klicken (das Programm ist noch nicht digital signiert).
3. Deinstallieren über *Einstellungen → Apps* oder `Deinstallieren.exe` im Programmordner.

Eine bebilderte Anleitung (`Anleitung.pdf`) liegt jedem Release bei. Es ist keine .NET-Installation nötig. Die Anzeige von HTML-E-Mails nutzt die in Windows 10/11 enthaltene „Microsoft Edge WebView2“-Laufzeit; fehlt sie, zeigt WomMail die E-Mails als reinen Text.

## IMAP-Konto einrichten

*Konten & Einstellungen → IMAP-Konto hinzufügen*, E-Mail-Adresse eingeben – die Servereinstellungen bekannter Anbieter werden automatisch eingetragen. Mit **Verbindung testen** prüfen, dann speichern.

Hinweise zu Anbietern:
- **GMX / WEB.DE:** In den Webmail-Einstellungen „POP3/IMAP-Abruf“ einschalten.
- **Gmail, iCloud, Yahoo:** Ein *App-Passwort* erzeugen und statt des normalen Passworts verwenden.
- **T-Online:** Das separate E-Mail-Passwort aus dem Kundencenter verwenden.

## Outlook-Konto einrichten (einmalige Vorbereitung)

Microsoft erlaubt bei Outlook.com und Microsoft 365 keine Anmeldung mit Passwort mehr, sondern nur die sichere Anmeldung im Browser (OAuth). Dafür braucht WomMail eine **kostenlose App-Registrierung** bei Microsoft. Das muss nur **einmal** gemacht werden – die erhaltene ID funktioniert für alle PCs und alle Outlook-Konten.

1. Unter <https://entra.microsoft.com> anmelden (mit einem Microsoft-365-Geschäftskonto oder einem kostenlosen Azure-Konto).
2. **Identität → Anwendungen → App-Registrierungen → Neue Registrierung**
   - Name: `WomMail`
   - Unterstützte Kontotypen: **„Konten in einem beliebigen Organisationsverzeichnis und persönliche Microsoft-Konten“**
   - Umleitungs-URI: Plattform **„Öffentlicher Client/nativ (mobil und Desktop)“**, Adresse `http://localhost`
   - **Registrieren** klicken.
3. Optional (empfohlen): **API-Berechtigungen → Berechtigung hinzufügen → Microsoft Graph → Delegierte Berechtigungen** → `IMAP.AccessAsUser.All` und `SMTP.Send` hinzufügen.
4. Auf der Übersichtsseite die **Anwendungs-ID (Client-ID)** kopieren.
5. In WomMail unter *Konten & Einstellungen → Outlook / Microsoft 365* einfügen, dann **Outlook-Konto hinzufügen → Bei Microsoft anmelden**.

**Für mehrere PCs vorbelegen:** Eine Textdatei `outlook-client-id.txt` mit der ID neben die `WomMail.exe` legen (oder vor dem Bauen ins Projektverzeichnis – `build.sh` packt sie dann automatisch mit ein). WomMail übernimmt sie beim ersten Start.

**Microsoft 365 (Firma):** Für das Postfach müssen im Exchange Admin Center *IMAP* und *Authentifiziertes SMTP* erlaubt sein.

## Wo liegen die Daten?

| Was | Ort |
|---|---|
| Einstellungen, Konten (Passwörter mit Windows-DPAPI verschlüsselt) | `%APPDATA%\WomMail\settings.json` |
| Aufgaben | `%APPDATA%\WomMail\tasks.json` |
| Microsoft-Anmeldung (verschlüsselt) | `%APPDATA%\WomMail\msal.cache` |
| Zwischenspeicher der E-Mail-Ansicht | `%LOCALAPPDATA%\WomMail` |

E-Mails selbst bleiben auf dem Server (IMAP) – WomMail speichert keine Kopien. Zum Sichern der Aufgaben genügt es, `tasks.json` zu kopieren.

## Selbst bauen

Benötigt das .NET 8 SDK (läuft auch auf dem Mac):

```bash
./build.sh
```

Ergebnis: `dist/WomMail-Setup-x64.exe`, `dist/WomMail-Setup-arm64.exe`, `dist/Anleitung.html/.pdf` und `dist/WomMail-Paket.zip` (eigenständig, keine .NET-Installation auf dem Ziel-PC nötig).

Projektaufbau:
- `src/` – WPF-Anwendung (.NET 8) mit MailKit (IMAP/SMTP), MSAL (Microsoft-Anmeldung) und WebView2
- `setup/` – Installations- und Deinstallationsprogramm
- `installer/` – Quelle der bebilderten Anleitung

## Lizenz

© 2026 Christian Pollak – alle Rechte vorbehalten. Details und verwendete Fremdbibliotheken siehe [LICENSE](LICENSE).
