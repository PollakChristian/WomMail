#!/usr/bin/env bash
# Holt den aktuellen Stand der Anbieter-Datenbank (Thunderbird ISPDB, MPL-2.0) nach src/AutoConfig/ispdb/.
# Danach neu bauen – die Daten werden in WomMail eingebettet.
#   ./tools/update-ispdb.sh
set -euo pipefail
cd "$(dirname "$0")/.."
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
curl -sSL -o "$TMP/repo.tar.gz" https://codeload.github.com/thunderbird/autoconfig/tar.gz/refs/heads/master
mkdir "$TMP/x" && tar -xzf "$TMP/repo.tar.gz" -C "$TMP/x"
SRC="$(ls -d "$TMP"/x/autoconfig-*)"
# nur gültige XML-Dateien übernehmen
python3 -I - "$SRC/ispdb" <<'PY'
import glob, sys, xml.etree.ElementTree as E
bad = [f for f in glob.glob(sys.argv[1] + "/*.xml") if E.parse(f).getroot().tag != "clientConfig"]
if bad: sys.exit("Ungültige Dateien: " + ", ".join(bad))
PY
rm -rf src/AutoConfig/ispdb && mkdir -p src/AutoConfig/ispdb
cp "$SRC"/ispdb/*.xml src/AutoConfig/ispdb/
cp "$SRC/LICENSE" src/AutoConfig/ISPDB-LICENSE.txt
echo "Anbieter-Datenbank aktualisiert: $(ls src/AutoConfig/ispdb | wc -l | tr -d ' ') Anbieter-Dateien. Stand: $(date +%Y-%m-%d)"
