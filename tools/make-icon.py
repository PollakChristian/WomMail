#!/usr/bin/env python3
"""
Erzeugt das WomMail-Programmsymbol im Stil der anderen Wom-Programme:
Wombat-Schild + weißes Kärtchen unten rechts (wie WomERP / WomText / WomCalc).
WomMail: oranger Kopfstreifen, Briefumschlag und dunkler Haken-Kreis (Aufgaben).

Ergebnis:  src/Assets/app.ico      (16–256 px, für Programm, Verknüpfungen, Setup)
           src/Assets/mail-256.png (für Anleitung/README)

Benötigt Microsoft Edge oder Google Chrome (zeichnet das SVG), sonst nur Python.
Aufruf:  python3 tools/make-icon.py
"""
import base64, os, struct, subprocess, sys, tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "src", "Assets")
SIZES = [16, 24, 32, 48, 64, 128, 256]

HEADER = "#EF8A2B"   # Kopfstreifen (WomERP: Türkis, WomText: Blau, WomCalc: Grün)
INK = "#44546A"      # Linien wie bei den anderen Kärtchen
NAVY = "#0E2546"     # Kreis wie das €-Zeichen bei WomERP

BROWSERS = [
    "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
]


def svg(shield_b64: str, size: int) -> str:
    small = size <= 32  # bei kleinen Größen kräftigere Linien, damit man etwas erkennt
    sw = 11 if small else 7
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 256 256">
  <defs>
    <filter id="sh" x="-20%" y="-20%" width="150%" height="150%">
      <feDropShadow dx="0" dy="3" stdDeviation="4" flood-color="#000" flood-opacity="0.45"/>
    </filter>
    <clipPath id="card"><rect x="120" y="102" width="132" height="150" rx="18"/></clipPath>
  </defs>
  <image href="data:image/png;base64,{shield_b64}" x="0" y="0" width="256" height="256"/>
  <rect x="120" y="102" width="132" height="150" rx="18" fill="#fff" filter="url(#sh)"/>
  <g clip-path="url(#card)">
    <rect x="120" y="102" width="132" height="38" fill="{HEADER}"/>
    <rect x="120" y="102" width="132" height="150" fill="none" stroke="#D7DEE7" stroke-width="2" rx="18"/>
  </g>
  <!-- Briefumschlag -->
  <rect x="137" y="155" width="84" height="58" rx="8" fill="#fff" stroke="{INK}" stroke-width="{sw}" stroke-linejoin="round"/>
  <path d="M141 160 L179 189 L217 160" fill="none" stroke="{INK}" stroke-width="{sw}" stroke-linecap="round" stroke-linejoin="round"/>
  <!-- Haken für Aufgaben -->
  <circle cx="226" cy="226" r="{24 if small else 22}" fill="{NAVY}" stroke="#fff" stroke-width="3"/>
  <path d="M214 226 L222 234 L238 217" fill="none" stroke="#fff" stroke-width="{8 if small else 6}" stroke-linecap="round" stroke-linejoin="round"/>
</svg>"""


def render(browser: str, html_path: str, png_path: str, size: int) -> None:
    subprocess.run([browser, "--headless=new", "--disable-gpu", "--hide-scrollbars",
                    "--default-background-color=00000000", f"--window-size={size},{size}",
                    f"--screenshot={png_path}", "file://" + html_path],
                   check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def write_ico(pngs: list, path: str) -> None:
    """ICO-Datei mit PNG-Einträgen (Windows Vista und neuer)."""
    head = struct.pack("<HHH", 0, 1, len(pngs))
    offset = 6 + 16 * len(pngs)
    entries, data = b"", b""
    for size, blob in pngs:
        s = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", s, s, 0, 0, 1, 32, len(blob), offset + len(data))
        data += blob
    with open(path, "wb") as f:
        f.write(head + entries + data)


def main() -> None:
    browser = next((b for b in BROWSERS if os.path.exists(b)), None)
    if not browser:
        sys.exit("Microsoft Edge oder Google Chrome wird zum Zeichnen benötigt.")
    with open(os.path.join(ASSETS, "logo-shield.png"), "rb") as f:
        shield = base64.b64encode(f.read()).decode()

    pngs = []
    with tempfile.TemporaryDirectory() as tmp:
        for size in SIZES:
            html = os.path.join(tmp, f"i{size}.html")
            with open(html, "w") as f:
                f.write("<!doctype html><html><body style='margin:0;background:transparent'>"
                        + svg(shield, size) + "</body></html>")
            out = os.path.join(tmp, f"i{size}.png")
            render(browser, html, out, size)
            with open(out, "rb") as f:
                pngs.append((size, f.read()))
    write_ico(pngs, os.path.join(ASSETS, "app.ico"))
    with open(os.path.join(ASSETS, "mail-256.png"), "wb") as f:
        f.write(pngs[-1][1])
    print("Fertig: src/Assets/app.ico und src/Assets/mail-256.png")


if __name__ == "__main__":
    main()
