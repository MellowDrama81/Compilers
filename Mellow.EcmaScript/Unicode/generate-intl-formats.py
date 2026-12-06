"""Build locale formatting data from the CLDR 48.0.0 core archive.

The generated resource contains data under Unicode-LICENSE.txt.
"""

import argparse
import json
from pathlib import Path
from xml.etree import ElementTree
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


def web_patterns(elements, identity=()):
    """The patterns to use: alt="ascii" where CLDR has one, as V8 and SpiderMonkey do for web compatibility (a plain
    space before AM rather than U+202F), otherwise the main pattern; other alternatives such as alt="variant" are
    skipped."""
    chosen = {}
    for element in elements:
        alt = element.get("alt")
        key = tuple(element.get(name) for name in identity)
        if alt == "ascii" or alt is None and key not in chosen:
            chosen[key] = element
    return list(chosen.values())


def read_locale(root):
    values = {}

    def add(key, element):
        if element.text and element.text != "↑↑↑":
            values[key] = element.text

    for pattern in root.findall("./listPatterns/listPattern"):
        style = pattern.get("type", "standard")
        for part in pattern.findall("listPatternPart"):
            add("list/" + style + "/" + part.attrib["type"], part)

    for field in root.findall("./dates/fields/field"):
        label = field.attrib["type"]
        for relative in field.findall("relative"):
            add("relative/" + label + "/" + relative.attrib["type"], relative)
        for direction in field.findall("relativeTime"):
            for pattern in direction.findall("relativeTimePattern"):
                add("relative/" + label + "/" + direction.attrib["type"] + "/" + pattern.attrib["count"], pattern)
        for display in field.findall("displayName"):
            add("display/dateTimeField/" + label, display)
    for names in root.findall("./dates/timeZoneNames"):
        for node in names:
            if node.tag in ("zone", "metazone"):
                for width in node:
                    for form in width:
                        add("zone/" + node.tag + "/" + node.attrib["type"] + "/" + width.tag + "/" + form.tag, form)
            elif node.tag in ("gmtFormat", "gmtZeroFormat", "hourFormat"):
                add("zone/pattern/" + node.tag, node)

    for display in root.findall("./localeDisplayNames/localeDisplayPattern/*"):
        add("display/pattern/" + display.tag, display)
    for collection in ("languages", "scripts", "territories", "variants", "types"):
        for value in root.findall("./localeDisplayNames/" + collection + "/*"):
            # scope="core" entries are short forms for menus; Intl.DisplayNames uses the full names.
            if "type" not in value.attrib or "scope" in value.attrib:
                continue
            key = "display/" + value.tag + "/" + value.get("key", "") + "/" + value.attrib["type"]
            add(key + "/" + value.get("alt", "long"), value)

    for length in root.findall("./units/unitLength"):
        width = length.attrib["type"]
        for unit in length.findall("unit"):
            _, _, name = unit.attrib["type"].partition("-")
            for pattern in unit.findall("unitPattern"):
                add("unit/" + width + "/" + name + "/" + pattern.attrib["count"], pattern)
            for pattern in unit.findall("perUnitPattern"):
                add("perUnit/" + width + "/" + name, pattern)
        for compound in length.findall("compoundUnit"):
            if compound.get("type") != "per":
                continue
            for pattern in compound.findall("compoundUnitPattern"):
                add("unit/" + width + "/per", pattern)
    for unit in root.findall("./units/durationUnit"):
        for pattern in unit.findall("durationUnitPattern"):
            add("duration/" + unit.attrib["type"], pattern)

    for numbering_systems in root.findall("./numbers/defaultNumberingSystem"):
        if numbering_systems.get("alt") is None:
            add("numberingSystem", numbering_systems)
    for groups in root.findall("./numbers/minimumGroupingDigits"):
        add("number/minimumGroupingDigits", groups)
    for group in root.findall("./numbers/miscPatterns"):
        for pattern in group.findall("pattern"):
            add("number/misc/" + group.get("numberSystem", "latn") + "/" + pattern.attrib["type"], pattern)
    for symbols in root.findall("./numbers/symbols"):
        for symbol in symbols:
            add("number/symbol/" + symbols.get("numberSystem", "latn") + "/" + symbol.tag, symbol)
    for collection in ("decimal", "currency", "percent", "scientific"):
        for group in root.findall("./numbers/" + collection + "Formats"):
            system = group.get("numberSystem", "latn")
            for length in group:
                if not length.tag.endswith("FormatLength"):
                    continue
                width = length.get("type", "standard")
                for style in length:
                    style_type = style.get("type", "standard")
                    for pattern in style.findall("pattern"):
                        if pattern.get("alt") is not None:
                            continue
                        key = "number/pattern/" + system + "/" + collection + "/" + width + "/" + style_type
                        add(key + "/" + pattern.get("type", "standard") + "/" + pattern.get("count", "other"), pattern)
            if collection == "currency":
                for entry in group.findall("unitPattern"):
                    add("number/currencyName/" + system + "/" + entry.get("count", "other"), entry)
    for currency in root.findall("./numbers/currencies/currency"):
        for name in currency:
            if name.tag in ("displayName", "symbol"):
                # A displayName without a count is the standalone name ("Euro"), distinct from the plural form
                # count="other" ("euros").
                default = "standard" if name.tag == "displayName" else "other"
                add("currency/" + currency.attrib["type"] + "/" + name.tag + "/" +
                    name.get("alt", name.get("count", default)), name)

    for calendar in root.findall("./dates/calendars/calendar"):
        name = calendar.attrib["type"]
        for length in ("date", "time"):
            for style in calendar.findall(f"./{length}Formats/{length}FormatLength"):
                for pattern in web_patterns(style.findall(f"./{length}Format/pattern")):
                    add("date/style/" + name + "/" + length + "/" + style.attrib["type"], pattern)
        for length in calendar.findall("./dateTimeFormats/dateTimeFormatLength"):
            for entry in length.findall("./dateTimeFormat"):
                for pattern in web_patterns(entry.findall("./pattern")):
                    add("date/style/" + name + "/dateTime/" + length.attrib["type"] + "/" + entry.get("type", "standard"), pattern)
        for entry in web_patterns(calendar.findall("./dateTimeFormats/availableFormats/dateFormatItem"), ("id", "count")):
            add("date/skeleton/" + name + "/" + entry.attrib["id"] + "/" + entry.get("count", "other"), entry)
        for entry in calendar.findall("./dateTimeFormats/intervalFormats/intervalFormatFallback"):
            add("date/interval/" + name, entry)
        for interval in calendar.findall("./dateTimeFormats/intervalFormats/intervalFormatItem"):
            for entry in web_patterns(interval.findall("greatestDifference"), ("id",)):
                add("date/range/" + name + "/" + interval.attrib["id"] + "/" + entry.attrib["id"], entry)
        for width in calendar.findall("./cyclicNameSets/cyclicNameSet[@type='years']/cyclicNameContext/cyclicNameWidth"):
            for entry in width.findall("cyclicName"):
                add("date/yearName/" + name + "/" + width.attrib["type"] + "/" + entry.attrib["type"], entry)
        for element in ("months", "days", "dayPeriods", "quarters"):
            for context in calendar.findall(element + "/*"):
                if "type" not in context.attrib:
                    continue
                for width in context:
                    if "type" not in width.attrib:
                        continue
                    for value in width:
                        if "type" not in value.attrib:
                            continue
                        key = "date/names/" + name + "/" + element + "/" + context.attrib["type"] + "/" + width.attrib["type"]
                        variant = value.get("alt", value.get("yeartype", "standard"))
                        add(key + "/" + value.attrib["type"] + "/" + variant, value)
        for context in calendar.findall("./monthPatterns/monthPatternContext"):
            for width in context.findall("monthPatternWidth"):
                key = f"date/monthPattern/{name}/{context.attrib['type']}/{width.attrib['type']}"
                for pattern in width.findall("monthPattern"):
                    add(key + "/" + pattern.attrib["type"], pattern)
        for width in calendar.findall("./eras/*"):
            for era in width.findall("era"):
                add("date/era/" + name + "/" + width.tag + "/" + era.attrib["type"] + "/" + era.get("alt", "standard"), era)
    return values


def build(archive):
    entries = {}
    parents = {}
    metazones = {}
    japanese_eras = {}
    with ZipFile(archive) as core:
        supplemental = ElementTree.fromstring(core.read("common/supplemental/supplementalData.xml"))
        for era in supplemental.findall("./calendarData/calendar[@type='japanese']/eras/era"):
            japanese_eras["date/japaneseEra/" + era.attrib["type"]] = era.attrib["start"]
        for element in supplemental.findall("./parentLocales/parentLocale"):
            if element.get("component") is None:
                for locale in element.attrib["locales"].split():
                    parents[locale.replace("_", "-")] = element.attrib["parent"].replace("_", "-")
        meta = ElementTree.fromstring(core.read("common/supplemental/metaZones.xml"))
        for zone in meta.findall("./metaZones/metazoneInfo/timezone"):
            entries_for_zone = zone.findall("usesMetazone")
            if entries_for_zone:
                metazones[zone.attrib["type"]] = entries_for_zone[-1].attrib["mzone"]
        for name in core.namelist():
            if name.startswith("common/main/") and name.endswith(".xml"):
                locale = Path(name).stem.replace("_", "-")
                values = read_locale(ElementTree.fromstring(core.read(name)))
                if values:
                    entries[locale] = values
        periods = ElementTree.fromstring(core.read("common/supplemental/dayPeriods.xml"))
        default_periods = next(rules for rules in periods.findall("dayPeriodRuleSet") if rules.get("type") is None)
        for rules in default_periods.findall("dayPeriodRules"):
            values = {}
            for rule in rules.findall("dayPeriodRule"):
                period = rule.attrib["type"]
                if "at" in rule.attrib:
                    values["date/period/at/" + period] = rule.attrib["at"]
                else:
                    values["date/period/range/" + period] = rule.attrib["from"] + "-" + rule.attrib["before"]
            for locale in rules.attrib["locales"].split():
                entries.setdefault(locale.replace("_", "-"), {}).update(values)
    entries.setdefault("root", {}).update(japanese_eras)
    return {"locales": entries, "parents": parents, "metazones": metazones}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cldr_core_archive", type=Path)
    parser.add_argument("output", type=Path, nargs="?", default=Path(__file__).with_name("intl-formats.zip"))
    args = parser.parse_args()
    data = build(args.cldr_core_archive)
    with ZipFile(args.output, "w") as output:
        def write(name, payload):
            content = json.dumps(payload, sort_keys=True, separators=(",", ":")).encode("ascii")
            output.writestr(ZipInfo(name), content, compress_type=ZIP_DEFLATED, compresslevel=9)

        write("parents.json", data["parents"])
        write("metazones.json", data["metazones"])
        for locale, values in sorted(data["locales"].items()):
            write(locale + ".json", values)


if __name__ == "__main__":
    main()
