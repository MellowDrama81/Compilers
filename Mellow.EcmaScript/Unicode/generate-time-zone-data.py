"""Extract IANA 2026b time-zone transitions from the compiled tzdata 2026.2 wheel."""

import argparse
import json
import struct
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


def transitions(tzif):
    def header(start):
        return struct.unpack_from(">6I", tzif, start + 20)

    def block_length(counts, width):
        utc, standard, leap, time, kind, names = counts
        return time * (width + 1) + kind * 6 + names + leap * (width + 4) + standard + utc

    start = 44 + block_length(header(0), 4)
    counts = header(start)
    _, _, _, count, kinds, _ = counts
    body = start + 44
    times = struct.unpack_from(f">{count}q", tzif, body)
    type_start = body + count * 8
    indices = tzif[type_start:type_start + count]
    offset_start = type_start + count
    offsets = [struct.unpack_from(">iB", tzif, offset_start + 6 * n) for n in range(kinds)]
    future = tzif[body + block_length(counts, 8):].strip(b"\n").decode("ascii")
    return [times, list(indices), offsets, future]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("wheel", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    prefix = "tzdata/zoneinfo/"
    with ZipFile(args.wheel) as source, ZipFile(args.output, "w") as output:
        if b'IANA_VERSION = "2026b"' not in source.read("tzdata/__init__.py"):
            raise ValueError("Incorrect IANA time-zone version")
        for path in sorted(source.namelist()):
            if not path.startswith(prefix):
                continue
            data = source.read(path)
            if not data.startswith(b"TZif"):
                continue
            payload = json.dumps(transitions(data), separators=(",", ":")).encode("ascii")
            output.writestr(ZipInfo(path[len(prefix):]), payload, ZIP_DEFLATED, compresslevel=9)


if __name__ == "__main__":
    main()
