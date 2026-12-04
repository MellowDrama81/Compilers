"""Build the embedded Intl locale data from CLDR 48.0.0 supplemental data.

Pass the cldr-core supplemental JSON files and the common/bcp47 directory
from the CLDR core archive. See Unicode-LICENSE.txt for the data license.
"""

import argparse
import gzip
import json
from pathlib import Path
from xml.etree import ElementTree


def build(directory):
    def supplemental(name):
        return json.loads((directory / (name + ".json")).read_text(encoding="utf-8"))["supplemental"]

    aliases = supplemental("aliases")["metadata"]["alias"]
    keys = {}
    types = {}
    values = {}
    zone_aliases = {}
    for file in sorted((directory / "common" / "bcp47").glob("*.xml")):
        for key in ElementTree.parse(file).findall(".//key"):
            name = key.attrib["name"]
            for alternative in key.get("alias", "").split():
                keys[alternative.lower()] = name
            key_types = types.setdefault(name, {})
            current_values = values.setdefault(name, [])
            for entry in key.findall("type"):
                code = entry.attrib["name"]
                preferred = entry.get("preferred", code).lower()
                alternative_names = entry.get("alias", "").split()
                if name == "tz" and alternative_names:
                    primary_zone = entry.get("iana", alternative_names[0])
                    for identifier in alternative_names:
                        zone_aliases[identifier] = primary_zone
                if code.islower():
                    if code != preferred:
                        key_types[code] = preferred
                    for alternative in alternative_names:
                        key_types[alternative.lower()] = preferred
                    if entry.get("deprecated") != "true":
                        current_values.append(code)
    time_zones, regional_time_zones = zones(directory / "tz2026b", zone_aliases)

    return {
        "languageAliases": {code.lower(): details["_replacement"] for code, details in aliases["languageAlias"].items()},
        "scriptAliases": {code.lower(): details["_replacement"] for code, details in aliases["scriptAlias"].items()},
        "regionAliases": {code.lower(): details["_replacement"].split() for code, details in aliases["territoryAlias"].items()},
        "variantAliases": {code.lower(): details["_replacement"] for code, details in aliases["variantAlias"].items()},
        "subdivisionAliases": {code.lower(): details["_replacement"].split()[0].lower()
                               for code, details in aliases["subdivisionAlias"].items()},
        "keyAliases": keys,
        "typeAliases": types,
        "values": {key: sorted(set(options)) for key, options in values.items()},
        "likelySubtags": {code.lower(): value for code, value in supplemental("likelySubtags")["likelySubtags"].items()},
        "weekData": {key: values for key, values in supplemental("weekData")["weekData"].items()
                     if key in ("firstDay", "weekendStart", "weekendEnd", "minDays")},
        "hourCycles": {region: list(dict.fromkeys([rules["_preferred"], *rules["_allowed"].split()]))
                       for region, rules in supplemental("timeData")["timeData"].items()},
        "numberingSystems": {key: details["_digits"] for key, details in supplemental("numberingSystems")["numberingSystems"].items()
                             if "_digits" in details},
        "currencyFractions": {code: int(details["_digits"])
                              for code, details in supplemental("currencyData")["currencyData"]["fractions"].items()},
        "timeZones": time_zones,
        "regionalTimeZones": regional_time_zones,
        "cardinals": supplemental("plurals")["plurals-type-cardinal"],
        "ordinals": supplemental("ordinals")["plurals-type-ordinal"],
        "pluralRanges": supplemental("pluralRanges")["plurals"],
    }


def zones(directory, aliases):
    available = {}
    for filename in ("africa", "antarctica", "asia", "australasia", "europe",
                     "northamerica", "southamerica", "etcetera", "backward"):
        for line in (directory / filename).read_text(encoding="utf-8").splitlines():
            fields = line.split("#", 1)[0].split()
            if fields[:1] == ["Zone"]:
                available[fields[1]] = fields[1]
            elif fields[:1] == ["Link"]:
                available[fields[2]] = fields[1]
    regions = {}
    for line in (directory / "zone.tab").read_text(encoding="utf-8").splitlines():
        fields = line.split()
        if fields and not fields[0].startswith("#"):
            region, _, zone, *_ = fields
            regions.setdefault(region, []).append(zone)
            available[zone] = zone
    resolved = {}
    for identifier, target in available.items():
        # CLDR supplies territory-aware aliases for Links that cross national boundaries.
        cldr_primary = aliases.get(identifier)
        if target != identifier and cldr_primary is not None and available.get(cldr_primary) == cldr_primary:
            target = cldr_primary
        while target in available and available[target] != target:
            target = available[target]
        resolved[identifier] = "UTC" if target in ("Etc/UTC", "Etc/GMT", "GMT") else target
    resolved["UTC"] = "UTC"
    return resolved, {key: sorted(set(value)) for key, value in regions.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cldr_directory", type=Path)
    parser.add_argument("output", type=Path, nargs="?", default=Path(__file__).with_name("intl-data.json.gz"))
    args = parser.parse_args()
    payload = json.dumps(build(args.cldr_directory), sort_keys=True, separators=(",", ":")).encode("ascii")
    with args.output.open("wb") as output:
        with gzip.GzipFile(fileobj=output, filename="", mode="wb", mtime=0) as compressed:
            compressed.write(payload)


if __name__ == "__main__":
    main()
