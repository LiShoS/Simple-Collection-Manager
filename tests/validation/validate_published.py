"""Cross-platform check of the actual published PE. Requires pefile."""

from pathlib import Path
import struct
import sys
import pefile

folder = Path(sys.argv[1])
exe = folder / "SimpleCollectionManager.exe"
assert list(folder.iterdir()) == [exe] and exe.is_file(), "Expected one published EXE"
ico = (Path(__file__).resolve().parents[2] / "src/Scm.Desktop/Web/library.ico").read_bytes()
count = struct.unpack_from("<H", ico, 4)[0]
original = {}
for i in range(count):
    w, h, _, _, planes, bits, n, pos = struct.unpack_from("<BBBBHHII", ico, 6 + i * 16)
    original[(w, h)] = ico[pos : pos + n]
pe = pefile.PE(str(exe), fast_load=True)
pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY["IMAGE_DIRECTORY_ENTRY_RESOURCE"]])
assert pe.FILE_HEADER.Machine == 0x8664
print("PASS: win-x64 publish contains a single executable")


def read(type_id):
    root = next(t for t in pe.DIRECTORY_ENTRY_RESOURCE.entries if t.id == type_id)
    for entry in root.directory.entries:
        for language in entry.directory.entries:
            data = language.data.struct
            yield entry.id, pe.get_data(data.OffsetToData, data.Size)


icons = dict(read(3))
groups = list(read(14))
assert len(groups) == 1 and len(icons) == len(original) == count
group = groups[0][1]
assert struct.unpack_from("<HHH", group, 0) == (0, 1, count)
for i in range(count):
    w, h, _, _, planes, bits, n, key = struct.unpack_from("<BBBBHHIH", group, 6 + 14 * i)
    assert len(icons[key]) == n and icons[key] == original.pop((w, h))
    print("PASS: embedded %d px image matches the source ICO bytes" % (w or 256))
assert not original
pe.close()
