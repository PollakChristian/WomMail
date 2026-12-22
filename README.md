# WomMail – E-Mail & Aufgaben

Ein bewusst einfaches E-Mail- und Aufgabenprogramm für Windows 10/11 im Design von Christian Pollak.

**[⬇ Neueste Version herunterladen](../../releases/latest)** · aktuell **1.5.2**

## Neu in Version 1.5.2

- Sicherheitsverbesserungen bei der Anzeige von E-Mails und beim Umgang mit Anhängen, Bibliotheken aktualisiert
- Ist die Aufgaben- oder Einstellungsdatei beschädigt, wird sie als Kopie (`.defekt`) aufgehoben

## Neu in Version 1.5.1

- Anleitung aktualisiert: neues Programmsymbol in den Abbildungen und neue Übersicht „Mit wem verbindet sich WomMail?“ (alle Verbindungen und was dabei gesendet wird). An der Bedienung ändert sich nichts

## Neu in Version 1.5.0

- **Server werden automatisch erkannt** – wie bei Thunderbird: E-Mail-Adresse eingeben, WomMail trägt IMAP- und SMTP-Server, Ports, Verschlüsselung und den richtigen Benutzernamen selbst ein
- Eingebaute Anbieter-Datenbank mit rund 960 Domains (Thunderbird-ISPDB), funktioniert auch offline
- Auch eigene Domains werden erkannt (z. B. bei Strato, IONOS, Google oder Microsoft 365) – über die Selbstauskunft des Anbieters, den MX-Eintrag oder durch Ausprobieren
- Neuer Knopf **„Server automatisch suchen“** im Konto-Fenster

## Neu in Version 1.4.2

- Neues Programmsymbol im Stil der anderen Wom-Programme: Wombat-Schild mit orangem Kärtchen (Briefumschlag und Haken für Aufgaben) – auf dem Desktop, im Startmenü, in der Taskleiste und unter „Apps“

## Neu in Version 1.4.1

- Bibliotheken aktualisiert: MailKit 5.1 (E-Mail-Abruf und -Versand), Microsoft-Anmeldung (MSAL 4.93) und WebView2. An der Bedienung ändert sich nichts

## Neu in Version 1.4.0

- Läuft jetzt auf **.NET 10** (Langzeit-Support bis November 2028). Der Support für .NET 8 endete im November 2026
- Microsoft-Pakete auf den aktuellen Stand gebracht. Kommt automatisch per Update, an der Bedienung ändert sich nichts

## Neu in Version 1.3.0

- **Automatische Updates:** WomMail sucht beim Start (höchstens einmal am Tag) nach einer neuen Version und installiert sie nach Rückfrage. Von Hand: **Konten & Einstellungen** → links unter der Versionsnummer „Nach Updates suchen“
- Updates sind digital signiert und werden vor der Installation geprüft. Konten, Einstellungen und Aufgaben bleiben erhalten
- Wer 1.2.1 oder älter hat, installiert 1.3.0 einmal von Hand. Danach kommen alle Versionen automatisch

## Neu in Version 1.2.1

- **Stille Installation** für IT-Betreuer und automatische Einrichtung: `WomMail-Setup-x64.exe /quiet` (optional `/nodesktop`), Entfernen mit `Deinstallieren.exe /quiet` (optional `/removedata`)
- Exit-Code 0 = erfolgreich, 1 = Fehler; Protokoll in `%TEMP%\WomMail-Setup.log`
- Ohne `/quiet` bleibt alles wie gewohnt mit Setup-Fenster

## Neu in Version 1.2.0

- **Anhänge werden vor dem Öffnen auf Viren geprüft** – mit Microsoft Defender direkt auf dem PC und optional mit VirusTotal (rund 70 Virenscanner)
- An VirusTotal wird nur ein **Fingerabdruck** (SHA-256) gesendet, nicht der Inhalt; Hochladen nur nach ausdrücklicher Nachfrage
- Gefährliche Anhänge und Programmdateien (.exe, .js, Makro-Dokumente …) lassen sich nicht direkt öffnen
- Geöffnete Anhänge werden als „aus dem Internet“ markiert – Office öffnet sie in der geschützten Ansicht

## Neu in Version 1.1.0

- **E-Mails als PDF speichern** – über den Knopf **„Als PDF“** oder `Strg+P`
- **Anhänge nach Wahl:** in die PDF einbetten (alles in einer Datei), separat in einem Ordner neben der PDF ablegen oder weglassen – WomMail merkt sich die Wahl
- PDF im A4-Format mit Kopfbereich (Betreff, Von, An, Cc, Datum, Liste der Anhänge)
- Bebilderte Anleitung um den PDF-Export ergänzt

Ältere Versionen und Änderungen: siehe [Releases](../../releases).

## Was es kann

**E-Mail**
- Mehrere Konten: IMAP (GMX, WEB.DE, T-Online, Gmail, iCloud, eigene Domain …) und Outlook (Outlook.com, Hotmail, Live, Microsoft 365)
- **Server werden automatisch erkannt** – E-Mail-Adresse eingeben, IMAP/SMTP, Ports, Verschlüsselung und Benutzername werden eingetragen (auch bei eigenen Domains)
- Ordner anzeigen, E-Mails lesen, suchen, als gelesen/ungelesen markieren, löschen (in den Papierkorb)
- Neue E-Mail, Antworten, Allen antworten, Weiterleiten – mit Dateianhängen und Signatur
- Anhänge **vor dem Öffnen auf Viren prüfen** (Microsoft Defender + optional VirusTotal), dann öffnen oder speichern
- **E-Mail als PDF speichern** – Anhänge wahlweise in die PDF einbetten, separat in einen Ordner daneben ablegen oder weglassen
- Externe Bilder werden zum Schutz der Privatsphäre blockiert (Lesebestätigungen per Zählpixel), Skripte in E-Mails sind immer aus
- Automatische Prüfung auf neue E-Mails (einstellbar)

**Aufgaben**
- Ansichten: Heute, Geplant, Wichtig, Alle, Erledigt
- Fälligkeitsdatum, Stern für „wichtig“, Notizen
- **„Als Aufgabe“**: aus einer E-Mail mit einem Klick eine Aufgabe machen

**Allgemein**
- **Automatische Updates** – digital signiert, nach Rückfrage; Konten und Aufgaben bleiben erhalten
- Stille Installation für IT-Betreuer (`/quiet`)

**Tastenkürzel:** `Strg+N` neue E-Mail · `Strg+R` antworten · `F5` aktualisieren · `Entf` löschen · `Strg+Enter` senden · `Strg+T` neue Aufgabe · `Strg+P` als PDF speichern

## Installation

1. Das passende Setup herunterladen (unter **[Releases](../../releases/latest)** oder direkt von der Website):
   - `WomMail-Setup-x64.exe` – normale PCs (Intel/AMD) · [neueste Version](https://www.it-pollak.com/updates/neueste.php?p=wommail)
   - `WomMail-Setup-arm64.exe` – ARM-Geräte (Snapdragon, Parallels auf dem Mac) · [neueste Version](https://www.it-pollak.com/updates/neueste.php?p=wommail&a=arm64)
2. Setup starten und den Anweisungen folgen. Erscheint „Der Computer wurde durch Windows geschützt“, auf **Weitere Informationen → Trotzdem ausführen** klicken (das Programm ist noch nicht digital signiert).
3. Fertig – WomMail steht im Startmenü (und auf Wunsch auf dem Desktop), die Anleitung unter „WomMail – Anleitung“.

Das Setup installiert ohne Administratorrechte nur für den angemeldeten Benutzer nach `%LOCALAPPDATA%\Programs\WomMail` und trägt WomMail unter *Einstellungen → Apps* ein.

**Aktualisieren:** geschieht ab Version 1.3.0 automatisch. Beim Start wird höchstens einmal am Tag nach einer neuen Version gesucht; gibt es eine, fragt WomMail nach, lädt sie herunter, installiert sie und startet neu. Von Hand: **Konten & Einstellungen** → „Nach Updates suchen“ – dort lässt sich die automatische Suche auch abschalten. Konten, Einstellungen und Aufgaben bleiben erhalten. Alternativ einfach das Setup der neuen Version starten.

**Stille Installation (für IT-Betreuer):** `WomMail-Setup-x64.exe /quiet` installiert ohne Fenster für den angemeldeten Benutzer, `/nodesktop` lässt die Desktop-Verknüpfung weg. `Deinstallieren.exe /quiet` entfernt WomMail ohne Rückfrage, `/removedata` löscht zusätzlich die persönlichen Daten. Ein geöffnetes WomMail wird dabei geschlossen.

**Deinstallieren:** *Einstellungen → Apps → WomMail → Deinstallieren* (oder `Deinstallieren.exe` im Programmordner). Persönliche Daten werden nur gelöscht, wenn man das Häkchen „Auch meine persönlichen Daten löschen“ setzt.

Eine bebilderte Anleitung (`Anleitung.pdf`) liegt jedem Release bei. Es ist keine .NET-Installation nötig. Die Anzeige von HTML-E-Mails nutzt die in Windows 10/11 enthaltene „Microsoft Edge WebView2“-Laufzeit; fehlt sie, zeigt WomMail die E-Mails als reinen Text.

## E-Mail als PDF speichern

E-Mail öffnen → **Als PDF** (oder `Strg+P`) → Ordner und Dateinamen wählen. Vorgeschlagen wird `Datum Betreff.pdf`, z. B. `2026-11-29 Ihre Jahresabrechnung.pdf`.

Hat die E-Mail Anhänge, fragt WomMail vorher, was damit passieren soll:

| Auswahl | Ergebnis |
|---|---|
| **In der E-Mail belassen** | Eine PDF-Datei, in die die Anhänge eingebettet sind. Im PDF-Programm (Edge, Adobe Reader …) über die Büroklammer bzw. „Anlagen“ öffnen – ideal zum Archivieren. |
| **Separat ablegen** | PDF plus Ordner `… – Anhänge` daneben mit den Anhängen als normale Dateien. |
| **Nicht speichern** | Nur die E-Mail als PDF; die Namen der Anhänge stehen darin. |

Gut zu wissen:
- Die PDF enthält oben Betreff, Absender, Empfänger, Datum und die Liste der Anhänge, darunter den vollständigen Text (A4).
- In der E-Mail enthaltene Bilder kommen mit. Blockierte Bilder aus dem Internet fehlen auch in der PDF – vorher auf **Bilder laden** klicken, wenn sie mit sollen.
- Lässt sich ein Anhang einmal nicht einbetten, speichert WomMail die PDF trotzdem und legt die Anhänge in den Ordner daneben.
- Benötigt die Windows-Komponente „Microsoft Edge WebView2“ (in Windows 10/11 enthalten).

## Anhänge prüfen (Microsoft Defender + VirusTotal)

Ein Klick auf einen Anhang öffnet zuerst die Prüfung. Erst danach lässt er sich öffnen oder speichern.

| Prüfung | Was passiert | Daten |
|---|---|---|
| **Microsoft Defender** | Der in Windows eingebaute Virenschutz prüft die Datei | bleibt auf dem PC |
| **VirusTotal** (optional) | Abfrage, ob die Datei bei rund 70 Virenscannern als gefährlich bekannt ist | nur der SHA-256-Fingerabdruck |

Ergebnis:
- **Keine Gefahr gefunden** – „Öffnen“ ist freigegeben.
- **Unbekannt** – VirusTotal kennt die Datei nicht (bei persönlichen Dokumenten normal); hat Defender nichts gefunden, kann sie geöffnet werden. Auf Wunsch lässt sie sich zu VirusTotal hochladen – erst nach einer deutlichen Warnung, weil hochgeladene Dateien für Sicherheitsfirmen einsehbar werden.
- **Gefährlich** – „Öffnen“ ist gesperrt, Speichern nur nach Rückfrage.
- **Programmdateien** (.exe, .js, .vbs, .bat, Makro-Dokumente wie .docm/.xlsm …) werden grundsätzlich nicht direkt geöffnet.

**VirusTotal einrichten:** Kostenloses Konto unter <https://www.virustotal.com/gui/join-us> anlegen, im Profil den **API key** kopieren und in WomMail unter *Konten & Einstellungen → Anhänge prüfen* einfügen, **Testen**, speichern. Der Schlüssel wird mit Windows-DPAPI verschlüsselt gespeichert. Die kostenlose API erlaubt 4 Abfragen pro Minute und 500 pro Tag und ist laut VirusTotal nur für nicht-kommerzielle Nutzung gedacht.

## IMAP-Konto einrichten

*Konten & Einstellungen → IMAP-Konto hinzufügen*, E-Mail-Adresse eingeben – WomMail **sucht die Servereinstellungen automatisch** und trägt IMAP- und SMTP-Server, Ports, Verschlüsselung und Benutzernamen ein. Passwort eingeben, mit **Verbindung testen** prüfen, speichern.

### So findet WomMail die Server

Die Suche läuft in dieser Reihenfolge (wie bei Thunderbird) und hört beim ersten Treffer auf:

| Schritt | Quelle | Was dabei gesendet wird |
|---|---|---|
| 1 | Eingebaute Anbieter-Datenbank (Thunderbird-ISPDB, ~960 Domains) und WomMails eigene Liste (z. B. IONOS, Vodafone) | nichts – offline |
| 2 | Selbstauskunft des Anbieters (`autoconfig.<domain>` bzw. `<domain>/.well-known/autoconfig`) | E-Mail-Adresse an den eigenen Anbieter |
| 3 | Aktuelle Online-Fassung der Datenbank (`autoconfig.thunderbird.net`) | nur die Domain |
| 4 | MX-Eintrag der Domain – erkennt eigene Domains bei Strato, IONOS, Google, Microsoft 365 … | DNS-Abfrage |
| 5 | Ausprobieren üblicher Namen (`imap.`, `mail.`, `smtp.` …) mit echter, verschlüsselter Verbindung | Verbindungsaufbau, keine Anmeldung |

Unverschlüsselte Server werden nie automatisch eingetragen. Microsoft-Adressen und Domains bei Microsoft 365 werden erkannt – WomMail weist dann auf das *Outlook-Konto* hin. Die Suche lässt sich jederzeit mit **Server automatisch suchen** neu starten; von Hand eingetragene Server werden nicht überschrieben.

Die Datenbank aktualisieren (vor einem neuen Release): `./tools/update-ispdb.sh`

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
| Programm | `%LOCALAPPDATA%\Programs\WomMail` |
| Einstellungen, Konten (Passwörter mit Windows-DPAPI verschlüsselt), PDF-Voreinstellungen, VirusTotal-Schlüssel | `%APPDATA%\WomMail\settings.json` |
| Aufgaben | `%APPDATA%\WomMail\tasks.json` |
| Microsoft-Anmeldung (verschlüsselt) | `%APPDATA%\WomMail\msal.cache` |
| Zwischenspeicher der E-Mail-Ansicht, zuletzt geöffnete Anhänge (nach 2 Tagen gelöscht) | `%LOCALAPPDATA%\WomMail` |
| Update-Einstellung und Zeitpunkt der letzten Suche | `%APPDATA%\WomMail\update.json` |

E-Mails selbst bleiben auf dem Server (IMAP) – WomMail speichert keine Kopien. Zum Sichern der Aufgaben genügt es, `tasks.json` zu kopieren.

**Welche Verbindungen WomMail aufbaut:**

| Wohin | Wann | Was wird gesendet |
|---|---|---|
| Ihre E-Mail-Server (IMAP/SMTP) bzw. Microsoft | beim Abrufen und Senden | Ihre Anmeldung und E-Mails – wie bei jedem E-Mail-Programm |
| Server Ihres E-Mail-Anbieters (`autoconfig.<domain>`) | nur beim Einrichten eines Kontos, wenn die Domain nicht in der eingebauten Datenbank steht | die E-Mail-Adresse |
| `autoconfig.thunderbird.net` (Mozilla) | ebenso, falls der Anbieter keine Selbstauskunft hat | nur die Domain (z. B. `ihre-firma.de`) |
| Ihr DNS-Server und mögliche Mailserver der Domain | ebenso, als letzte Schritte (MX-Abfrage, Ausprobieren) | DNS-Abfrage bzw. Verbindungsaufbau ohne Anmeldung |
| VirusTotal | nur wenn eingerichtet, beim Prüfen eines Anhangs | nur der SHA-256-Fingerabdruck; die Datei selbst nur nach ausdrücklicher Bestätigung |
| `https://www.it-pollak.com/updates/wommail/` | höchstens einmal am Tag | nichts außer der üblichen IP-Adresse; ggf. Download des neuen Setups |

Für die bekannten Anbieter (GMX, WEB.DE, T-Online, Gmail, Strato … – rund 960 Domains) findet die Servererkennung alles offline in der eingebauten Datenbank; dann wird nichts gesendet. Externe Bilder in E-Mails werden standardmäßig nicht geladen.

## Selbst bauen

Benötigt das .NET 10 SDK (läuft auch auf dem Mac):

```bash
./build.sh
```

Ergebnis: `dist/WomMail-Setup-x64.exe`, `dist/WomMail-Setup-arm64.exe`, `dist/Anleitung.html/.pdf` und `dist/WomMail-Paket.zip` (eigenständig, keine .NET-Installation auf dem Ziel-PC nötig).

Projektaufbau:
- `src/` – WPF-Anwendung (.NET 10) mit MailKit (IMAP/SMTP), MSAL (Microsoft-Anmeldung), WebView2 (Anzeige und PDF-Druck), PDFsharp (Anhänge in PDF einbetten) und DnsClient (MX-Abfrage bei der Servererkennung)
- `src/AutoConfig/ispdb/` – Anbieter-Datenbank für die Servererkennung (Thunderbird ISPDB, MPL-2.0)
- `setup/` – Installations- und Deinstallationsprogramm (.NET Framework 4.8, in Windows enthalten)
- `installer/` – Quelle der bebilderten Anleitung
- `tools/update-ispdb.sh` – Anbieter-Datenbank auf den neuesten Stand bringen (vor einem Release)
- `tools/make-icon.py` – Programmsymbol im Wom-Stil neu erzeugen (`src/Assets/app.ico`)

## Neue Version veröffentlichen (automatische Updates)

1. Optional `./tools/update-ispdb.sh` (neueste Anbieter-Datenbank). Dann `<Version>` in `src/WomMail.csproj` erhöhen und oben einen Abschnitt „Neu in Version …“ ergänzen.
2. `DOTNET=/pfad/zu/dotnet ./veroeffentlichen.sh "Was ist neu"` – baut, signiert `version.json` mit `~/.wom-update/privat.pem`
   und lädt Setups und `version.json` per SFTP nach `it-pollak.com/updates/wommail/` (`--probe` = nur vorbereiten).
3. Release auf GitHub anlegen (Setups + Anleitung.pdf).

Ablauf beim Benutzer (`src/Services/Aktualisierung.cs`): Signatur prüfen (ECDSA P-256, öffentlicher Schlüssel im Code) → neuere Version?
→ Rückfrage → passendes Setup (x64/arm64) laden → SHA-256 prüfen → `WomMail-Setup-<Version>-<arch>.exe /update /pid <PID> /start WomMail.exe`.
Das Setup wartet, bis WomMail geschlossen ist (beendet nichts ohne Rückfrage), installiert still und startet WomMail neu.

## Lizenz

© 2026 Christian Pollak – alle Rechte vorbehalten. Details und verwendete Fremdbibliotheken siehe [LICENSE](LICENSE).

Die mitgelieferte Anbieter-Datenbank stammt unverändert aus [Mozilla Thunderbird ISPDB](https://github.com/thunderbird/autoconfig) und steht unter der Mozilla Public License 2.0 ([Lizenztext](src/AutoConfig/ISPDB-LICENSE.txt)); sie liegt auch jeder Installation als `Lizenz-Anbieterdatenbank-MPL-2.0.txt` bei.

