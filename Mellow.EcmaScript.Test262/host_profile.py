"""Check the standalone host profile's choices in the standards runtime.

Runs host_profile.js through the Test262 worker. The Math cases compare every implementation-approximated function
with V8 at seeded inputs, so node must be on the path.

    python Mellow.EcmaScript.Test262/host_profile.py --suite artifacts/test262 \
        --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll
"""
import argparse
import json
import random
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
UNARY = ["acos", "acosh", "asin", "asinh", "atan", "atanh", "cbrt", "cos", "cosh", "exp", "expm1", "log", "log1p",
         "log10", "log2", "sin", "sinh", "tan", "tanh"]
BINARY = ["atan2", "pow", "hypot"]


def math_cases(seed=7, count=2000):
    rng = random.Random(seed)
    values = [(rng.random() - 0.5) * 10.0 ** rng.randint(-6, 5) for _ in range(count)]
    values += [0.0, -0.0, 1.0, -1.0, 0.5, 2.0, 10.0, 100.0, 700.0, -700.0, 1e-300, 5e-324, 1e300, 3.141592653589793,
               2.718281828459045]
    cases = [[name, x] for name in UNARY for x in values]
    cases += [[name, x, y] for x in values for y in values[:60] for name in BINARY]
    return cases


def v8_results(node, cases):
    script = ("const cases = JSON.parse(require('fs').readFileSync(0, 'utf8'));"
              "const out = new Float64Array(cases.map(c => Math[c[0]](c[1], c[2])));"
              "console.log(JSON.stringify(Array.from(new BigUint64Array(out.buffer), b => b.toString(16))));")
    result = subprocess.run([node, "-e", script], input=json.dumps(cases), capture_output=True, text=True, check=True)
    return json.loads(result.stdout)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--suite", type=Path, required=True)
    parser.add_argument("--worker", type=Path, required=True)
    parser.add_argument("--node", default="node")
    options = parser.parse_args()
    cases = math_cases()
    source = ("var mathCases = " + json.dumps(cases) + ";\nvar mathExpected = " +
              json.dumps(v8_results(options.node, cases)) + ";\n" +
              (HERE / "host_profile.js").read_text(encoding="utf-8"))
    request = {"file": "test/host-profile.js", "source": source, "mode": "sloppy",
               "includes": ["assert.js", "sta.js", "doneprintHandle.js"], "async": True}
    result = subprocess.run(["dotnet", str(options.worker), str(options.suite), "--standards-runtime"],
                            input=json.dumps(request) + "\n", capture_output=True, text=True, encoding="utf-8")
    for line in result.stdout.splitlines():
        if line.startswith("{"):
            response = json.loads(line)
            if response["stage"] == "complete":
                print(f"Host profile checks passed, including {len(cases)} Math cases")
                return
            if response["stage"] not in ("start-include", "start-runtime"):
                print(f"Host profile checks failed: {response['detail']}")
                sys.exit(1)
    print(f"No worker result: {result.stdout[-2000:]} {result.stderr[-2000:]}")
    sys.exit(1)


if __name__ == "__main__":
    main()
