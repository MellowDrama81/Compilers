"""Generate case mappings from the Unicode 17.0.0 Character Database."""

import argparse
import gzip
import json
from pathlib import Path


def fields(path):
    for line in path.read_text(encoding="utf-8").splitlines():
        data = line.split("#", 1)[0].strip()
        if data:
            yield [field.strip() for field in data.split(";")]


def mapping(text):
    return "".join(chr(int(value, 16)) for value in text.split())


def generate(ucd):
    upper, lower, classes, properties, conditional = {}, {}, {}, {}, {}
    for row in fields(ucd / "UnicodeData.txt"):
        code = int(row[0], 16)
        if row[3] != "0":
            classes[code] = int(row[3])
        if row[12]:
            upper[code] = mapping(row[12])
        if row[13]:
            lower[code] = mapping(row[13])

    for filename, flags in [
        ("DerivedCoreProperties.txt", {"Cased": 1, "Case_Ignorable": 2}),
        ("PropList.txt", {"Soft_Dotted": 4}),
    ]:
        for chars, name, *_ in fields(ucd / filename):
            if name in flags:
                start, separator, end = chars.partition("..")
                for code in range(int(start, 16), int(end if separator else start, 16) + 1):
                    properties[code] = properties.get(code, 0) | flags[name]

    for source, lo, _, up, condition, *_ in fields(ucd / "SpecialCasing.txt"):
        code = int(source, 16)
        if not condition:
            upper[code], lower[code] = mapping(up), mapping(lo)
            continue
        locale, context = "", ""
        for word in condition.split():
            if word in ("lt", "tr", "az"):
                locale = word
            else:
                context = word
        conditional.setdefault(code, []).append(
            dict(locale=locale, context=context, upper=mapping(up), lower=mapping(lo))
        )

    return dict(upper=upper, lower=lower, classes=classes, properties=properties, conditional=conditional)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ucd", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    contents = json.dumps(generate(args.ucd), sort_keys=True, separators=(",", ":"))
    args.output.write_bytes(gzip.compress(contents.encode("utf-8"), mtime=0))


if __name__ == "__main__":
    main()
