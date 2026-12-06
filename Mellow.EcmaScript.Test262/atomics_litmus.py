"""Run the shared-memory litmus tests in atomics_litmus.js in the standards runtime.

    python Mellow.EcmaScript.Test262/atomics_litmus.py --suite artifacts/test262 \
        --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll --repeat 5
"""
import argparse
import json
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--suite", type=Path, required=True)
    parser.add_argument("--worker", type=Path, required=True)
    parser.add_argument("--repeat", type=int, default=5, help="Runs of the whole file, each in a fresh worker")
    options = parser.parse_args()
    request = json.dumps({"file": "test/atomics-litmus.js", "mode": "sloppy", "async": False, "fullDetail": True,
                          "includes": ["assert.js", "sta.js", "atomicsHelper.js"],
                          "source": (HERE / "atomics_litmus.js").read_text(encoding="utf-8")})
    failed = 0
    for run in range(1, options.repeat + 1):
        output = subprocess.run(["dotnet", str(options.worker), str(options.suite), "--standards-runtime"],
                                input=request + "\n", capture_output=True, text=True, encoding="utf-8").stdout
        final = [json.loads(line) for line in output.splitlines() if line.startswith("{")][-1]
        if final["stage"] == "complete":
            print(f"Run {run}: all litmus tests permitted")
        else:
            failed += 1
            print(f"Run {run}: {final['detail']}")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
