#!/usr/bin/env bash
# Baut alles für die Weitergabe (funktioniert auf macOS, Linux und Windows/Git-Bash):
#   dist/WomMail-Setup-x64.exe    Installationsprogramm für normale Intel/AMD-PCs
#   dist/WomMail-Setup-arm64.exe  Installationsprogramm für ARM-PCs (Snapdragon, Parallels auf Apple Silicon)
#   dist/Anleitung.html / .pdf    bebilderte Anleitung (PDF nur, wenn Edge oder Chrome vorhanden ist)
#   dist/WomMail-Paket.zip        alles zusammen (z. B. zum Verschicken – .exe-Dateien werden oft blockiert)
# Benötigt das .NET 10 SDK. Eigener Pfad zu dotnet:  DOTNET=/pfad/zu/dotnet ./build.sh
# Nur eine Architektur:  ARCHS=arm64 ./build.sh
# Outlook-App-ID für alle Nutzer vorbelegen:  echo "<Client-ID>" > outlook-client-id.txt
set -euo pipefail
cd "$(dirname "$0")"
DOTNET="${DOTNET:-dotnet}"
ARCHS="${ARCHS:-x64 arm64}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
WORK="$PWD/obj/pack"
# Versionsnummer steht nur in src/WomMail.csproj – das Setup übernimmt sie (wichtig für die Update-Prüfung)
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/WomMail.csproj | head -1)"

rm -rf dist "$WORK"
mkdir -p dist "$WORK"

# 1) Anleitung: Logos als Base64 einbetten -> eine einzige, offline lesbare Datei
perl -MMIME::Base64 -pe '
  BEGIN {
    local $/;
    open my $f, "<:raw", "src/Assets/logo-shield.png" or die; $L = encode_base64(<$f>, "");
    open my $g, "<:raw", "src/Assets/logo-full.jpg" or die;   $F = encode_base64(<$g>, "");
    open my $m, "<:raw", "src/Assets/mail-256.png" or die;    $M = encode_base64(<$m>, "");
  }
  s{\.\./src/Assets/logo-shield\.png}{data:image/png;base64,$L}g;
  s{\.\./src/Assets/logo-full\.jpg}{data:image/jpeg;base64,$F}g;
  s{\.\./src/Assets/mail-256\.png}{data:image/png;base64,$M}g;
' installer/Anleitung.src.html > dist/Anleitung.html

for B in "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge" \
         "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" \
         "/c/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"; do
  if [ -x "$B" ]; then
    "$B" --headless=new --disable-gpu --no-pdf-header-footer \
         --print-to-pdf="$PWD/dist/Anleitung.pdf" "file://$PWD/dist/Anleitung.html" >/dev/null 2>&1 || true
    break
  fi
done

# 2) Deinstallationsprogramm (.NET Framework 4.8, für alle Architekturen gleich)
"$DOTNET" build setup/WomMail.Setup.csproj -c Release -p:SetupMode=Uninstall -p:Version="$VERSION" \
  -p:IntermediateOutputPath="$WORK/obj-uninstall/" -o "$WORK/uninstall" -v quiet -nologo

# 3) Pro Architektur: WomMail veröffentlichen und ins Setup einbetten
for ARCH in $ARCHS; do
  PAYLOAD="$WORK/payload-$ARCH"
  "$DOTNET" publish src/WomMail.csproj -c Release -r "win-$ARCH" -o "$PAYLOAD" -p:DebugType=none -v quiet -nologo
  rm -f "$PAYLOAD"/*.xml
  cp "$WORK/uninstall/Deinstallieren.exe" dist/Anleitung.html "$PAYLOAD/"
  # Lizenzhinweise (u. a. MPL-2.0 der mitgelieferten Anbieter-Datenbank)
  cp LICENSE "$PAYLOAD/Lizenz.txt"
  cp src/AutoConfig/ISPDB-LICENSE.txt "$PAYLOAD/Lizenz-Anbieterdatenbank-MPL-2.0.txt"
  [ -f outlook-client-id.txt ] && cp outlook-client-id.txt "$PAYLOAD/"

  "$DOTNET" build setup/WomMail.Setup.csproj -c Release -p:SetupMode=Install -p:Version="$VERSION" -p:PayloadDir="$PAYLOAD" \
    -p:IntermediateOutputPath="$WORK/obj-setup-$ARCH/" -o "$WORK/setup-$ARCH" -v quiet -nologo
  cp "$WORK/setup-$ARCH/WomMail-Setup.exe" "dist/WomMail-Setup-$ARCH.exe"
  echo "Fertig: dist/WomMail-Setup-$ARCH.exe"
done

(cd dist && zip -qr WomMail-Paket.zip WomMail-Setup-*.exe Anleitung.*)
ls -lh dist
