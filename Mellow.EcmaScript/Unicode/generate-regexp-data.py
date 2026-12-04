"""Generate the embedded RegExp property database from Unicode 17.0.0 data.

Pass an extracted UCD.zip directory containing emoji-sequences.txt and
emoji-zwj-sequences.txt from https://www.unicode.org/Public/17.0.0/emoji/.
The Unicode data is distributed under the terms in Unicode-LICENSE.txt.
"""

import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path


def read(directory, name):
    for line in (directory / name).read_text(encoding="utf-8").splitlines():
        content = line.split("#", 1)[0].strip()
        if content:
            yield tuple(part.strip() for part in content.split(";"))


def code_range(text):
    low, _, high = text.partition("..")
    return int(low, 16), int(high or low, 16)


def merge(ranges):
    result = []
    for low, high in sorted(ranges):
        if result and low <= result[-1][1] + 1:
            result[-1] = (result[-1][0], max(high, result[-1][1]))
        else:
            result.append((low, high))
    return result


def subtract(ranges, excluded):
    result = []
    first = 0
    for low, high in ranges:
        while first < len(excluded) and excluded[first][1] < low:
            first += 1
        index = first
        while index < len(excluded) and excluded[index][0] <= high:
            cut_low, cut_high = excluded[index]
            if cut_low > low:
                result.append((low, cut_low - 1))
            low = max(low, cut_high + 1)
            if low > high:
                break
            index += 1
        if low <= high:
            result.append((low, high))
    return result


def properties(directory, filename):
    data = defaultdict(list)
    for code, name, *_ in read(directory, filename):
        data[name].append(code_range(code))
    return {name: merge(ranges) for name, ranges in data.items()}


def build(directory):
    full_range = [(0, 0x10FFFF)]
    categories = properties(directory, "extracted/DerivedGeneralCategory.txt")
    for aggregate in "CLMNPSZ":
        categories[aggregate] = merge(r for name, ranges in categories.items()
                                      if name.startswith(aggregate) for r in ranges)
    categories["LC"] = merge(categories["Lu"] + categories["Ll"] + categories["Lt"])

    script_names = properties(directory, "Scripts.txt")
    script_names["Unknown"] = subtract(full_range, merge(r for ranges in script_names.values() for r in ranges))
    script_extensions = defaultdict(list)
    overridden = []
    for code, script_codes, *_ in read(directory, "ScriptExtensions.txt"):
        region = code_range(code)
        overridden.append(region)
        for script_code in script_codes.split():
            script_extensions[script_code].append(region)
    overridden = merge(overridden)

    binary = {"Any": full_range, "ASCII": [(0, 0x7F)], "Assigned": subtract(full_range, categories["Cn"])}
    for filename in ("PropList.txt", "DerivedCoreProperties.txt", "DerivedNormalizationProps.txt",
                     "extracted/DerivedBinaryProperties.txt", "emoji/emoji-data.txt"):
        binary.update(properties(directory, filename))

    sets = {}
    aliases = {}
    for short, long, *alternate in read(directory, "PropertyAliases.txt"):
        if long not in binary:
            continue
        key = "binary:" + long
        sets[key] = binary[long]
        for name in (short, long, *alternate):
            aliases[name] = key
    for name in ("Any", "ASCII", "Assigned"):
        key = "binary:" + name
        sets[key] = binary[name]
        aliases[name] = key

    for kind, short, long, *alternate in read(directory, "PropertyValueAliases.txt"):
        names = short, long, *alternate
        if kind == "gc" and short in categories:
            key = "gc:" + short
            sets[key] = categories[short]
            for name in names:
                aliases[name] = key
                aliases["gc=" + name] = key
        elif kind == "sc":
            script = script_names.get(long, [])
            key = "sc:" + short
            extended = "scx:" + short
            sets[key] = script
            sets[extended] = merge(subtract(script, overridden) + script_extensions[short])
            for name in names:
                aliases["sc=" + name] = key
                aliases["scx=" + name] = extended

    string_properties = defaultdict(list)
    for filename in ("emoji-sequences.txt", "emoji-zwj-sequences.txt"):
        for codes, name, *_ in read(directory, filename):
            if ".." in codes:
                low, high = code_range(codes)
                string_properties[name].extend(chr(code) for code in range(low, high + 1))
            else:
                string_properties[name].append("".join(chr(int(code, 16)) for code in codes.split()))
    string_properties["RGI_Emoji"] = [text for values in string_properties.values() for text in values]
    strings = {}
    for name, values in string_properties.items():
        sets[name] = merge((ord(value), ord(value)) for value in values if len(value) == 1)
        strings[name] = sorted({value for value in values if len(value) != 1})
        aliases[name] = name

    folds = {}
    for code, status, target, *_ in read(directory, "CaseFolding.txt"):
        if status in ("C", "S"):
            folds[int(code, 16)] = int(target, 16)

    return {"aliases": aliases, "sets": sets, "strings": strings, "folds": folds}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("unicode_directory", type=Path)
    parser.add_argument("output", type=Path, nargs="?", default=Path(__file__).with_name("regexp-data.json.gz"))
    args = parser.parse_args()
    serialized = json.dumps(build(args.unicode_directory), sort_keys=True, separators=(",", ":")).encode("ascii")
    with args.output.open("wb") as output:
        with gzip.GzipFile(fileobj=output, filename="", mode="wb", mtime=0) as compressed:
            compressed.write(serialized)


if __name__ == "__main__":
    main()
