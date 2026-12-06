"""Index the published specifications independently of Test262 coverage."""

import argparse
import hashlib
from html.parser import HTMLParser
import json
from pathlib import Path
from urllib.request import urlopen


EDITIONS = {
    "ECMA-262": (
        "17.0",
        "https://262.ecma-international.org/17.0/",
        "5df49e088c2b5c7a3dfd4a330414b92897fb4535cb62fc5936cad101a6c2304a",
    ),
    "ECMA-402": (
        "13.0",
        "https://402.ecma-international.org/13.0/",
        "9607614caef710e78a2dba9e157198c0da1deb69251d33f1d06274bd3408d703",
    ),
}


class ClauseIndex(HTMLParser):
    def __init__(self):
        super().__init__()
        self.parents = []
        self.clauses = {}
        self.heading = None

    def handle_starttag(self, tag, attributes):
        if tag in {"emu-clause", "emu-annex"}:
            anchor = dict(attributes).get("id")
            if not anchor or anchor in self.clauses:
                raise ValueError(f"Missing or duplicate clause anchor: {anchor}")
            self.clauses[anchor] = {
                "parent": self.parents[-1] if self.parents else None,
                "kind": "annex" if tag == "emu-annex" else "clause",
                "review": "unreviewed",
            }
            self.parents.append(anchor)
        elif tag == "h1" and self.parents and "heading" not in self.clauses[self.parents[-1]]:
            self.heading = []

    def handle_data(self, text):
        if self.heading is not None:
            self.heading.append(text)

    def handle_endtag(self, tag):
        if tag == "h1" and self.heading is not None:
            self.clauses[self.parents[-1]]["heading"] = " ".join("".join(self.heading).split())
            self.heading = None
        elif tag in {"emu-clause", "emu-annex"}:
            self.parents.pop()


def index_edition(standard, version, url, expected_hash, output, annotations):
    snapshot = output / f"{standard.removeprefix('ECMA-')}-{version}.html"
    if snapshot.is_file():
        body = snapshot.read_bytes()
    else:
        with urlopen(url, timeout=90) as response:
            body = response.read()
    if hashlib.sha256(body).hexdigest() != expected_hash:
        raise ValueError(f"{standard} {version} HTML differs from the pinned snapshot")
    if not snapshot.is_file():
        snapshot.write_bytes(body)
    parser = ClauseIndex()
    parser.feed(body.decode("utf-8"))
    parser.close()
    if parser.parents or any(not clause.get("heading") for clause in parser.clauses.values()):
        raise ValueError(f"Could not index the complete {standard} {version} clause structure")
    for anchor, clause in parser.clauses.items():
        clause["url"] = url + "#" + anchor
        if anchor in annotations:
            clause["test262Annotations"] = annotations[anchor]
    return {"version": version, "url": url, "sha256": expected_hash, "clauses": parser.clauses}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--test262-inventory", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    options = parser.parse_args()
    test262 = json.loads(options.test262_inventory.read_text(encoding="utf-8"))
    annotations = test262["clauses"]
    options.output.mkdir(parents=True, exist_ok=True)
    editions = {
        standard: index_edition(standard, *edition, options.output, annotations)
        for standard, edition in EDITIONS.items()
    }
    anchors = {anchor for edition in editions.values() for anchor in edition["clauses"]}
    result = {
        "editions": editions,
        "test262Revision": test262["revision"],
        "unmatchedAnnotations": {anchor: groups for anchor, groups in annotations.items() if anchor not in anchors},
        "unannotatedTest262Groups": test262["unannotatedGroups"],
    }
    report = options.output / "clause-index.json"
    report.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for standard, edition in editions.items():
        count = len(edition["clauses"])
        annotated = sum("test262Annotations" in clause for clause in edition["clauses"].values())
        print(f"{standard} {edition['version']}: {count} entries, {annotated} with direct Test262 annotations")
    print(f"Unmatched Test262 annotations: {len(result['unmatchedAnnotations'])}")


if __name__ == "__main__":
    main()
