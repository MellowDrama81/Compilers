"""Generate Unicode 17.0.0 grapheme, word and sentence break properties."""

import argparse
import gzip
import json
from pathlib import Path


def ranges(path, accept):
    result = []
    for line in path.read_text(encoding="utf-8").splitlines():
        fields = [field.strip() for field in line.split("#", 1)[0].split(";")]
        property_name = accept(fields)
        if property_name is None:
            continue
        start, _, end = fields[0].partition("..")
        result.append((int(start, 16), int(end or start, 16), property_name))
    return sorted(result)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ucd_directory", type=Path)
    parser.add_argument("output", type=Path, nargs="?", default=Path(__file__).with_name("boundary-data.json.gz"))
    args = parser.parse_args()
    root = args.ucd_directory
    tables = {}
    for kind in ("Grapheme", "Word", "Sentence"):
        tables[kind] = ranges(root / "auxiliary" / (kind + "BreakProperty.txt"),
                              lambda fields: fields[1] if len(fields) > 1 else None)
    tables["Indic"] = ranges(root / "DerivedCoreProperties.txt",
                            lambda fields: fields[2] if len(fields) == 3 and fields[1] == "InCB" else None)
    tables["Pictographic"] = ranges(root / "emoji" / "emoji-data.txt",
                                    lambda fields: fields[1] if len(fields) > 1 and fields[1] == "Extended_Pictographic" else None)
    payload = json.dumps(tables, sort_keys=True, separators=(",", ":")).encode("ascii")
    with args.output.open("wb") as output:
        with gzip.GzipFile(fileobj=output, filename="", mode="wb", mtime=0) as compressed:
            compressed.write(payload)


if __name__ == "__main__":
    main()
