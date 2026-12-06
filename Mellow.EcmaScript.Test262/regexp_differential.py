"""Compare the standards runtime's RegExp results with V8 and SpiderMonkey.

Runs the hand-written cases in regexp_cases.js and seeded random patterns through node, the SpiderMonkey shell and the
Test262 worker. Each case records exec results, or every matchAll result for a global RegExp: captures, groups, d-flag
indices and lastIndex, or the error a pattern throws. A case counts only when V8 and SpiderMonkey agree; cases where
they disagree are listed for review against the specification.

    python Mellow.EcmaScript.Test262/regexp_differential.py --suite artifacts/test262 \
        --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll \
        --spidermonkey artifacts/jsshell-161.0/js.exe --seeds 1-6 --count 4000
"""
import argparse
import json
import random
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent

# Records each case as a JSON string in `out`.
HARNESS = r"""
var out = [];
function enc(v) { return v === undefined ? "<undef>" : v; }
function spans(indices) { return indices === undefined ? "<none>" : Array.from(indices, p => p === undefined ? "<undef>" : p); }
for (var c of cases) {
    var r;
    try {
        var re = new RegExp(c[0], c[1]);
        if (re.global) {
            r = { all: Array.from(c[2].matchAll(re), m => [m.index, Array.from(m, enc), spans(m.indices)]), last: re.lastIndex };
        } else {
            var m = re.exec(c[2]);
            r = m === null ? { none: true, last: re.lastIndex } : { index: m.index, m: Array.from(m, enc),
                groups: m.groups === undefined ? "<none>" : Object.entries(m.groups).map(e => [e[0], enc(e[1])]),
                indices: spans(m.indices),
                indexGroups: m.indices && m.indices.groups ?
                    Object.entries(m.indices.groups).map(e => [e[0], e[1] === undefined ? "<undef>" : e[1]]) : "<none>",
                last: re.lastIndex };
        }
    } catch (e) { r = "throws " + e.constructor.name; }
    out.push(JSON.stringify(r));
}
"""

ATOMS = ["a", "b", "A", ".", r"\d", r"\w", r"\W", r"\s", r"\b", r"\B", "[ab]", "[^a]", "[a-z]", "[A-Z]", r"\u{1F600}",
         r"\uD83D", r"\uDE00", r"ſ", r"K", "k", "s", "S", "^", "$", r"\n", r"[\s\S]", r"\p{Lu}", r"\p{L}"]
CHARS = ["a", "b", "A", "B", "k", "K", "s", "S", "1", " ", "\n", "_", "ſ", "K", "\U0001F600", "\uD83D",
         "\uDE00", "ß", "İ", "i"]


def random_cases(seed, count):
    """Patterns over references, groups, lookaround, modifiers, quantifiers and astral and case-folding atoms."""
    rng = random.Random(seed)

    def atom(depth):
        roll = rng.random()
        if depth > 2 or roll < 0.45:
            piece = rng.choice(ATOMS)
        elif roll < 0.55:
            piece = "(?:" + alternation(depth + 1) + ")"
        elif roll < 0.68:
            piece = "(" + alternation(depth + 1) + ")"
        elif roll < 0.74:
            piece = "(?<" + rng.choice("xy") + ">" + alternation(depth + 1) + ")"
        elif roll < 0.82:
            piece = rng.choice(["(?=", "(?!", "(?<=", "(?<!"]) + alternation(depth + 1) + ")"
        elif roll < 0.90:
            piece = "\\" + str(rng.randint(1, 3))
        elif roll < 0.94:
            piece = "\\k<" + rng.choice("xy") + ">"
        else:
            piece = rng.choice(["(?i:", "(?-i:", "(?m:", "(?s:", "(?i-m:"]) + alternation(depth + 1) + ")"
        if rng.random() < 0.3:
            piece += rng.choice(["*", "+", "?", "{0,2}", "{2}", "{1,}"]) + rng.choice(["", "", "?"])
        return piece

    def alternation(depth):
        parts = ["".join(atom(depth) for _ in range(rng.randint(1, 3)))]
        while rng.random() < 0.25:
            parts.append("".join(atom(depth) for _ in range(rng.randint(1, 3))))
        return "|".join(parts)

    def flags():
        chosen = [flag for flag in "dgimsy" if rng.random() < 0.25]
        unicode = rng.random()
        if unicode < 0.35:
            chosen.append("u")
        elif unicode < 0.5:
            chosen.append("v")
        return "".join(chosen)

    return "var cases = " + json.dumps([[alternation(0), flags(),
                                         "".join(rng.choice(CHARS) for _ in range(rng.randint(0, 8)))]
                                        for _ in range(count)]) + ";\n"


def run_engine(command, script, folder, printer):
    path = Path(folder) / "engine.js"
    path.write_text(script + f"\n{printer}(JSON.stringify(out));\n", encoding="utf-8")
    result = subprocess.run(command + [str(path)], capture_output=True, text=True, encoding="utf-8", check=True)
    return json.loads(result.stdout.strip().splitlines()[-1])


def run_worker(options, script, expected):
    """Runs the cases in the standards runtime and returns how many differ from the expected results, and which."""
    source = script + "\nvar expected = " + json.dumps(expected) + ";\n" + r"""
// The worker keeps about 500 characters of an error, so report only the first indices that differ.
var bad = [];
for (var i = 0; i < out.length; i++)
    if (expected[i] !== null && out[i] !== expected[i]) bad.push(i);
if (bad.length) throw new Test262Error("MISMATCHES" + JSON.stringify([bad.length, bad.slice(0, 60)]));
"""
    request = {"file": "test/regexp-differential.js", "source": source, "mode": "sloppy",
               "includes": ["assert.js", "sta.js"], "async": False}
    result = subprocess.run(["dotnet", str(options.worker), str(options.suite), "--standards-runtime"],
                            input=json.dumps(request) + "\n", capture_output=True, text=True, encoding="utf-8")
    for line in result.stdout.splitlines():
        if not line.startswith("{"):
            continue
        response = json.loads(line)
        if response["stage"] == "complete":
            return 0, []
        if response["stage"] in ("runtime", "parse"):
            detail = response["detail"] or ""
            if "MISMATCHES" not in detail:
                raise RuntimeError(f"Worker failed: {detail[:2000]}")
            return json.loads(detail[detail.index("MISMATCHES") + len("MISMATCHES"):])
    raise RuntimeError(f"No worker result: {result.stdout[-2000:]} {result.stderr[-2000:]}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--suite", type=Path, required=True)
    parser.add_argument("--worker", type=Path, required=True)
    parser.add_argument("--node", default="node")
    parser.add_argument("--spidermonkey", type=Path, required=True)
    parser.add_argument("--seeds", default="1-6", help="Inclusive range of random seeds, for example 1-6")
    parser.add_argument("--count", type=int, default=4000, help="Random cases per seed")
    options = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="backslashreplace")
    first, last = (int(part) for part in options.seeds.split("-"))
    batches = [("hand-written", (HERE / "regexp_cases.js").read_text(encoding="utf-8"))]
    batches += [(f"seed {seed}", random_cases(seed, options.count)) for seed in range(first, last + 1)]
    compared = deviations = 0
    with tempfile.TemporaryDirectory() as folder:
        for name, cases in batches:
            script = cases + HARNESS
            v8 = run_engine([options.node], script, folder, "console.log")
            spidermonkey = run_engine([str(options.spidermonkey)], script, folder, "print")
            expected = [a if a == b else None for a, b in zip(v8, spidermonkey)]
            listed = json.loads(script[script.index("["):script.index("];") + 1]) if name != "hand-written" else None
            disagreements = [index for index, value in enumerate(expected) if value is None]
            count, mismatches = run_worker(options, script, expected)
            compared += len(expected) - len(disagreements)
            deviations += count
            print(f"{name}: {len(expected) - len(disagreements)} compared, {count} deviations, "
                  f"{len(disagreements)} reference disagreements")
            for index in mismatches:
                print(f"  deviation {index}: {listed[index] if listed else index} want {expected[index]}")
            # For each disagreement, say which reference engine the runtime follows.
            only = lambda results: [results[index] if value is None else None for index, value in enumerate(expected)]
            unlike_v8 = set(run_worker(options, script, only(v8))[1]) if disagreements else set()
            unlike_spidermonkey = set(run_worker(options, script, only(spidermonkey))[1]) if disagreements else set()
            for index in disagreements:
                side = ("follows V8" if index not in unlike_v8 else
                        "follows SpiderMonkey" if index not in unlike_spidermonkey else "follows neither")
                print(f"  reference disagreement {index}, {side}: {listed[index] if listed else index}"
                      f" V8 {v8[index][:80]} SpiderMonkey {spidermonkey[index][:80]}")
    print(f"{compared} cases compared, {deviations} deviations")
    sys.exit(1 if deviations else 0)


if __name__ == "__main__":
    main()
