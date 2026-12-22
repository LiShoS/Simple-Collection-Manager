"""Rebuild the Windows and splash artwork from the supplied original. Requires Pillow."""

from pathlib import Path
from PIL import Image
from io import BytesIO
import struct

root = Path(__file__).resolve().parents[2]
master = Image.open(root / "assets/branding/Icon.webp").convert("RGBA")
assert master.size == (512, 512), "Expected the original 512x512 artwork"
web = root / "src/Scm.Desktop/Web"
# Preserve the complete artwork, original colors, and transparency for the splash.
master.save(web / "logo.png")
sizes = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
frames = []
for size in sizes:
    buf = BytesIO()
    master.resize((size, size), Image.Resampling.LANCZOS).save(buf, format="PNG")
    frames.append(buf.getvalue())
# All frames derive from the same unmodified square, not from each other.
offset = 6 + 16 * len(sizes)
directory = bytearray(struct.pack("<HHH", 0, 1, len(sizes)))
for size, frame in zip(sizes, frames):
    directory.extend(
        struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(frame), offset)
    )
    offset += len(frame)
(web / "library.ico").write_bytes(directory + b"".join(frames))
