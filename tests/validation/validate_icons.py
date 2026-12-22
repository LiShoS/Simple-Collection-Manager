"""Validate the exact source artwork and every icon frame. Requires Pillow."""

from pathlib import Path
from PIL import Image
from io import BytesIO
import struct, hashlib

root = Path(__file__).resolve().parents[2]
source = root / "assets/branding/Icon.webp"
assert (
    hashlib.sha256(source.read_bytes()).hexdigest()
    == "26555164f6ee5e145f9baa775e7d8dde69a1c14c807c4ac6618f5db4ba8ba017"
), "Original supplied artwork changed"
master = Image.open(source).convert("RGBA")
web = root / "src/Scm.Desktop/Web"
splash = Image.open(web / "logo.png").convert("RGBA")
assert (
    splash.size == master.size and splash.tobytes() == master.tobytes()
), "Splash differs from original"
print("PASS: splash artwork matches the supplied original pixel-for-pixel")
ico = (web / "library.ico").read_bytes()
assert struct.unpack_from("<HHH", ico) == (0, 1, 10)
expected = {16, 20, 24, 32, 40, 48, 64, 96, 128, 256}
for i in range(10):
    w, h, _, _, planes, bits, length, offset = struct.unpack_from("<BBBBHHII", ico, 6 + i * 16)
    w, h = w or 256, h or 256
    assert w == h and w in expected and planes == 1 and bits == 32
    expected.remove(w)
    frame = Image.open(BytesIO(ico[offset : offset + length])).convert("RGBA")
    assert frame.size == (w, h)
    assert (
        frame.tobytes() == master.resize((w, h), Image.Resampling.LANCZOS).tobytes()
    ), f"{w}px icon differs from uncropped original"
    print(f"PASS: {w}x{h} icon matches direct downscale of source")
assert not expected
