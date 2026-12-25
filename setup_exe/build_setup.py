import hashlib, pathlib, subprocess

ROOT = pathlib.Path(__file__).resolve().parent.parent
SETUP_DIR = ROOT / "setup_exe"
ASSETS = SETUP_DIR / "assets"
ZIP_PAYLOAD = ROOT / "dist" / "FlansBN-TR-Portable-v1.0.zip"
OUT_EXE = ROOT / "dist" / "FlansBN-TR-Kurulum.exe"
CSC = pathlib.Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe")

assert CSC.exists(), "csc.exe not found"
assert ZIP_PAYLOAD.exists(), "payload zip missing (build FlansBN-TR-Portable-v1.0.zip first)"
assert ASSETS.exists(), (
    "setup_exe/assets/ is intentionally excluded from GitHub because it contains "
    "assets extracted from Flan's BN. Supply your own assets locally to rebuild the GUI installer."
)

cmd = [
    str(CSC),
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/utf8output",
    f"/out:{OUT_EXE}",
    f"/win32icon:{ASSETS / 'app.ico'}",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.IO.Compression.dll",
    "/r:System.IO.Compression.FileSystem.dll",
    f"/res:{ASSETS / 'book_closed_oled.png'},book_closed_oled.png",
    f"/res:{ASSETS / 'book_open_oled.png'},book_open_oled.png",
    f"/res:{ASSETS / 'flan_menu_art.png'},flan_menu_art.png",
    f"/res:{ASSETS / 'flan_menu_eyes.png'},flan_menu_eyes.png",
    f"/res:{ASSETS / 'energy_rim_oled.png'},energy_rim_oled.png",
    f"/res:{ASSETS / 'lanapixel.deflate'},lanapixel.deflate",
    f"/res:{ASSETS / 'sfx_book.deflate'},sfx_book.deflate",
    f"/res:{ASSETS / 'sfx_done.deflate'},sfx_done.deflate",
    f"/res:{ASSETS / 'sfx_flip.deflate'},sfx_flip.deflate",
    f"/res:{ASSETS / 'sfx_hover.deflate'},sfx_hover.deflate",
    f"/res:{ASSETS / 'app.ico'},app.ico",
    f"/res:{ZIP_PAYLOAD},payload.zip",
    str(SETUP_DIR / "Program.cs"),
]
res = subprocess.run(cmd, capture_output=True, text=True)
if res.stdout:
    print(res.stdout)
if res.stderr:
    print(res.stderr)
assert res.returncode == 0, f"csc failed rc={res.returncode}"

h = hashlib.sha256(OUT_EXE.read_bytes()).hexdigest().upper()
print(f"Built {OUT_EXE.name} ({OUT_EXE.stat().st_size:,} B, SHA-256={h})")