"""Run the pinned Test262 checkout through the Mellow.EcmaScript interpreter."""

import argparse
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from functools import lru_cache
from hashlib import sha256
import json
from math import isfinite
from pathlib import Path
from queue import Empty, SimpleQueue
import re
import subprocess
from threading import Thread

import yaml


REVISION = "6eec1ac9ee144dafd8f344d73a21f36bfc9f6755"
FRONTMATTER = re.compile(r"/\*---\s*(.*?)---\*/", re.DOTALL)
HOST_HOOK = re.compile(
    r"""\$262\s*(?:\.\s*|\[\s*['"])(agent|createRealm|detachArrayBuffer|evalScript|IsHTMLDDA|AbstractModuleSource)\b"""
)
HOST_ISSUES = {
    "agent": "T262-01",
    "createRealm": "T262-02",
    "detachArrayBuffer": "T262-03",
    "evalScript": "T262-04",
    "IsHTMLDDA": "T262-05",
    "AbstractModuleSource": "T262-06",
}
# These feature tags describe draft behavior beyond the target published editions.
AFTER_EDITION = frozenset("""
    Intl.Era-monthcode canonical-tz ShadowRealm Temporal decorators explicit-resource-management
    source-phase-imports source-phase-imports-module-source import-defer export-defer
    import-text import-bytes immutable-arraybuffer nonextensible-applies-to-private
    joint-iteration await-dictionary error-stack-accessor Atomics.pause
""".split())
# These pinned staging groups exercise published clauses and work with the standard harness.
STAGING_IN_EDITION = (
    "test/staging/built-ins/",
    "test/staging/sm/",
    "test/staging/set-methods/",
    "test/staging/set-is-subset-",
    "test/staging/top-level-await/",
    "test/staging/Uint8Array/",
)
# Staging groups for proposals outside the target editions, by the feature tag their non-staging tests use.
STAGING_POST_EDITION = {
    "test/staging/decorators/": "decorators",
    "test/staging/explicit-resource-management/": "explicit-resource-management",
    "test/staging/source-phase-imports/": "source-phase-imports",
    "test/staging/Temporal/": "Temporal",
}
CALLER_EXTENSION = ("scope-optional-caller", "Asserts the optional legacy caller or arguments property of sloppy functions")
# Reviewed files that stay excluded: (issue, reason, applies only to the standards runtime gate).
REVIEWED_EXCEPTIONS = {
    "test/staging/sm/Array/toLocaleString-nointl.js":
        ("scope-staging", "The assertions require an implementation without Intl", False),
    "test/staging/sm/TypedArray/toLocaleString-nointl.js":
        ("scope-staging", "The assertions require an implementation without Intl", False),
    **{file: (*CALLER_EXTENSION, True) for file in (
        "test/staging/sm/Function/function-caller-restrictions.js",
        "test/staging/sm/regress/regress-577648-1.js",
        "test/staging/sm/regress/regress-577648-2.js",
        "test/staging/sm/regress/regress-584355.js",
        *(f"test/staging/sm/regress/regress-586482-{index}.js" for index in range(1, 6)),
        "test/staging/sm/extensions/arguments-property-access-in-function.js",
        "test/staging/sm/extensions/censor-strict-caller.js",
        "test/staging/sm/extensions/function-caller-skips-eval-frames.js",
        "test/staging/sm/extensions/function-properties.js",
    )},
    "test/staging/sm/Date/non-iso.js":
        ("scope-implementation-defined", "Date.parse fallback formats are implementation-specific", True),
    "test/staging/sm/Date/two-digit-years.js":
        ("scope-implementation-defined", "Date.parse fallback formats are implementation-specific", True),
    "test/staging/sm/Math/expm1-approx.js":
        ("scope-implementation-defined", "Math.expm1 is implementation-approximated", True),
    "test/staging/sm/RegExp/escape.js":
        ("scope-implementation-defined", "EscapeRegExpPattern may escape / inside a character class", True),
    "test/staging/sm/lexical-environment/block-scoped-functions-deprecated-redecl.js":
        ("scope-engine-behavior", "Expects duplicate block functions to be copied to the var scope, which "
         "FunctionDeclarationInstantiation step 32.a.i.2 forbids", True),
    "test/annexB/language/function-code/block-decl-func-skip-arguments.js":
        ("scope-superseded", "Asserts the pre-2026 FunctionDeclarationInstantiation text, where \"arguments\" "
         "was in parameterNames; ECMA-262 17th edition step 32 copies the block function, as staging/sm "
         "lexical-environment/block-scoped-functions-annex-b-arguments.js expects", True),
}
# Open issues that also block parse-only measurement. None is open.
SYNTAX_ISSUES = frozenset()
# Set by --probe-staging to run unreviewed staging groups for diagnosis. Never use it for a gate.
PROBE_STAGING = False
KNOWN_FLAGS = frozenset("""
    onlyStrict noStrict module raw async generated CanBlockIsTrue CanBlockIsFalse
    non-deterministic
""".split())


@dataclass(frozen=True)
class Case:
    file: str
    source: str
    group: str
    mode: str
    features: tuple[str, ...]
    clause: str | None
    includes: tuple[str, ...]
    async_test: bool
    can_block: bool
    negative: dict | None
    exclusion: tuple[str, str] | None

    def request(self):
        return {
            "file": self.file, "source": self.source, "mode": self.mode,
            "includes": self.includes, "async": self.async_test, "canBlock": self.can_block,
        }


@lru_cache(maxsize=None)
def read_include(suite, name):
    return (suite / "harness" / name).read_bytes().decode("utf-8")


def exclusions(suite, file, source, flags, features, includes, negative, standards_runtime):
    if file in REVIEWED_EXCEPTIONS:
        issue, reason, runtime_only = REVIEWED_EXCEPTIONS[file]
        if standards_runtime or not runtime_only:
            return issue, reason
    elif file.startswith("test/staging/") and not PROBE_STAGING and not file.startswith(STAGING_IN_EDITION):
        for folder, proposal in STAGING_POST_EDITION.items():
            if file.startswith(folder):
                return "scope-post-edition", f"{proposal} staging tests"
        return "scope-staging", "Upstream staging tests"
    proposals = sorted(AFTER_EDITION.intersection(features))
    if proposals:
        return "scope-post-edition", ", ".join(proposals)
    if standards_runtime and "caller" in features and "noStrict" in flags and negative is None:
        return "scope-optional-caller", "The profile does not provide the optional sloppy function caller extension"
    if not standards_runtime and negative and negative["phase"] == "resolution":
        return "T262-07", "Module resolution is currently interleaved with evaluation"
    if not standards_runtime and {"CanBlockIsTrue", "CanBlockIsFalse"}.intersection(flags):
        return "T262-01", "The Test262 agent blocking profile is unavailable"
    if "IsHTMLDDA" in features:
        return "T262-05", "The standalone host has no document.all analogue"
    for text in (source, *(read_include(suite, name) for name in includes)):
        for match in HOST_HOOK.finditer(text):
            if standards_runtime and match[1] in {"agent", "createRealm", "evalScript", "detachArrayBuffer"}:
                continue
            return HOST_ISSUES[match[1]], "$262." + match[1]
    return None


def sources(suite, select, maximum):
    git = ["git", "-C", str(suite)]
    listing = subprocess.check_output(git + ["ls-tree", "-rz", REVISION, "--", "test"])
    selected = []
    for entry in listing.split(b"\0"):
        if entry:
            header, path = entry.split(b"\t", 1)
            file = path.decode("utf-8")
            if file.endswith(".js") and "_FIXTURE" not in Path(file).name and select.search(file):
                selected.append((file, header.split()[2]))
                if maximum and len(selected) >= maximum:
                    break
    # Read blobs in one stream. Git preserves the source bytes and avoids opening tens of thousands of files.
    with subprocess.Popen(git + ["cat-file", "--batch"], stdin=subprocess.PIPE, stdout=subprocess.PIPE) as process:
        def send():
            try:
                with process.stdin as writer:
                    writer.writelines(oid + b"\n" for _, oid in selected)
            except BrokenPipeError:
                pass

        writer = Thread(target=send)
        writer.start()
        try:
            for file, oid in selected:
                fields = process.stdout.readline().split()
                if len(fields) != 3 or fields[:2] != [oid, b"blob"]:
                    raise ValueError(f"Git could not read the pinned blob for {file}: {fields}")
                size = int(fields[2])
                data = process.stdout.read(size)
                if len(data) != size or process.stdout.read(1) != b"\n":
                    raise ValueError(f"Incomplete Git blob for {file}")
                yield file, data.decode("utf-8")
        finally:
            if process.poll() is None:
                process.terminate()
            writer.join()


def discover(suite, select, maximum, standards_runtime=False):
    for file, source in sources(suite, select, maximum):
        match = FRONTMATTER.search(source)
        if not match:
            raise ValueError(f"No Test262 frontmatter in {file}")
        metadata = yaml.load(match[1], Loader=getattr(yaml, "CSafeLoader", yaml.SafeLoader))
        flags = set(metadata.get("flags", ()))
        if unknown := flags - KNOWN_FLAGS:
            raise ValueError(f"Unsupported Test262 flags in {file}: {sorted(unknown)}")
        if metadata.get("locale") and not isinstance(metadata["locale"], list):
            raise ValueError(f"Invalid locale metadata in {file}")
        features = tuple(metadata.get("features", ()))
        negative = metadata.get("negative")
        if negative and (negative["phase"] not in {"parse", "runtime", "resolution"} or not negative.get("type")):
            raise ValueError(f"Invalid negative metadata in {file}: {negative}")
        if "raw" in flags:
            modes, includes = (("module" if "module" in flags else "raw"),), ()
        else:
            modes = ("sloppy", "strict")
            for flag, mode in (("module", "module"), ("onlyStrict", "strict"), ("noStrict", "sloppy")):
                if flag in flags:
                    modes = (mode,)
                    break
            includes = ("assert.js", "sta.js")
            if "async" in flags:
                includes += ("doneprintHandle.js",)
            includes = tuple(dict.fromkeys(includes + tuple(metadata.get("includes", ()))))
        # Inspect code and included helpers for unsupported test-host hooks.
        exclusion = exclusions(suite, file, source[match.end():], flags, features, includes, negative, standards_runtime)
        group = "/".join(file.split("/")[1:3])
        for mode in modes:
            yield Case(file, source, group, mode, features, metadata.get("esid"), includes,
                       "async" in flags, "CanBlockIsFalse" not in flags, negative, exclusion)


def write_inventory(cases, path):
    files = {case.file: case for case in cases}
    clauses, features = defaultdict(Counter), defaultdict(Counter)
    unannotated, outside_profile = Counter(), Counter()
    for case in files.values():
        if case.exclusion and case.exclusion[0].startswith("scope-"):
            outside_profile[case.exclusion[0]] += 1
            continue
        if case.clause:
            clauses[case.clause][case.group] += 1
        else:
            unannotated[case.group] += 1
        for feature in case.features:
            features[feature][case.group] += 1
    inventory = dict(revision=REVISION, files=len(files), clauses=clauses, features=features,
                     unannotatedGroups=unannotated, outsideProfile=outside_profile)
    path.write_text(json.dumps(inventory, indent=2, sort_keys=True) + "\n", encoding="utf-8")


def sample_baseline(cases, per_group):
    """Select a stable sample across directories, execution forms, and feature tags."""
    eligible = [case for case in cases if not case.exclusion or not case.exclusion[0].startswith("scope-")]
    ranked = sorted(eligible, key=lambda case: sha256(case.file.encode()).digest())
    buckets = Counter()
    featured = set()
    selected = set()
    for case in ranked:
        if case.exclusion:
            kind = case.exclusion[0]
        elif case.negative:
            kind = case.negative["phase"] + "-negative"
        else:
            kind = "async" if case.async_test else "positive"
        bucket = (case.group, case.mode, kind)
        if buckets[bucket] < per_group:
            selected.add(case.file)
            buckets[bucket] += 1
        if not case.exclusion and set(case.features) - featured:
            selected.add(case.file)
            featured.update(case.features)
    for case in ranked:
        if set(case.features) - featured:
            selected.add(case.file)
            featured.update(case.features)
    # Keep both variants when a file usually runs in strict and sloppy mode.
    return [case for case in cases if case.file in selected]


class Worker:
    """One synchronous JSON-lines worker with a deadline per test variant."""

    def __init__(self, command, timeout, harness_timeout):
        self.command = command
        self.timeout = timeout
        self.harness_timeout = harness_timeout
        self.process = None
        self.reader = None

    def start(self):
        self.process = subprocess.Popen(
            self.command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            encoding="utf-8", errors="strict",
        )
        self.lines = SimpleQueue()
        output = self.process.stdout
        lines = self.lines

        def read():
            try:
                for line in output:
                    lines.put(line)
            finally:
                lines.put(None)

        self.reader = Thread(target=read, daemon=True)
        self.reader.start()

    def close(self):
        if self.process is None:
            return
        if self.process.poll() is None:
            self.process.kill()
        self.process.wait()
        self.reader.join()
        self.process.stdin.close()
        self.process.stdout.close()
        self.process = None

    def observe(self, request):
        if self.process is None:
            self.start()
        include = None
        limit = self.timeout
        try:
            self.process.stdin.write(json.dumps(request) + "\n")
            self.process.stdin.flush()
            while (line := self.lines.get(timeout=limit)) is not None:
                observation = json.loads(line)
                if observation["stage"] == "start-include":
                    include = observation["detail"]
                    limit = self.harness_timeout
                elif observation["stage"] == "start-runtime":
                    include = None
                    limit = self.timeout
                else:
                    return observation
        except Empty:
            self.close()
            if include:
                return dict(stage="harness-blocked", detail=f"{include} | Worker exceeded {limit:g} seconds")
            return dict(stage="timeout", detail=f"Worker exceeded {limit:g} seconds")
        except json.JSONDecodeError:
            self.close()
            return dict(stage="protocol", detail=line[:250])
        except OSError:
            pass
        self.close()
        if include:
            return dict(stage="harness-blocked", detail=include + " | Interpreter worker exited during setup")
        return dict(stage="crash", detail="Interpreter worker exited without a result")


def verdict(case, observation, syntax_only=False):
    stage, error = observation["stage"], observation.get("error")
    if stage == "harness":
        return "harness-error"
    if stage in {"read", "protocol", "crash", "timeout", "async", "harness-blocked"}:
        return stage
    if case.negative and (not syntax_only or case.negative["phase"] == "parse"):
        if stage == "complete":
            return "missing-error"
        if stage != case.negative["phase"]:
            return "wrong-phase"
        if error != case.negative["type"]:
            return "wrong-error"
        return "pass"
    return {"complete": "pass", "parse": "parse-error", "resolution": "resolution-error", "runtime": "runtime-error"}[stage]


def preflight_harness(cases, suite, command, timeout, jobs):
    includes = sorted({name for case in cases if not case.exclusion for name in case.includes})

    def probe(name):
        worker = Worker(command, timeout, timeout)
        try:
            result = worker.observe({
                "file": "harness/" + name, "source": read_include(suite, name),
                "mode": "harness-parse", "includes": [], "async": False,
            })
            return name, result
        finally:
            worker.close()

    with ThreadPoolExecutor(max_workers=jobs) as pool:
        return dict(pool.map(probe, includes))


def execute(cases, command, timeout, harness_timeout, harness_blockers, syntax_only, constructor_syntax):
    worker = Worker(command, timeout, harness_timeout)
    try:
        for case in cases:
            result = dict(file=case.file, group=case.group, mode=case.mode, features=case.features)
            if case.negative:
                result["expected"] = case.negative
            if case.exclusion and (not syntax_only or case.exclusion[0].startswith("scope-") or case.exclusion[0] in SYNTAX_ISSUES):
                issue, reason = case.exclusion
                yield result | dict(status="excluded", issue=issue, reason=reason)
                continue
            request = case.request()
            if syntax_only:
                request["syntaxOnly"] = True
            if constructor_syntax:
                request["constructorSyntax"] = True
            blocked = [name + " | " + harness_blockers[name] for name in case.includes if name in harness_blockers]
            if blocked:
                request["harnessBlocker"] = blocked[0]
            observation = worker.observe(request)
            if observation["stage"] == "harness-blocked":
                result["issue"] = "T262-08"
            yield result | observation | dict(status=verdict(case, observation, syntax_only))
    finally:
        worker.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--suite", type=Path, required=True)
    parser.add_argument("--worker", type=Path, required=True, help="Path to Mellow.EcmaScript.Test262.dll")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--select", default="", help="Regular expression over Test262 file paths")
    parser.add_argument("--max-files", type=int, default=0)
    parser.add_argument("--sample-per-group", type=int, default=0,
                        help="Take a deterministic sample by directory, mode and test kind, with feature-tag coverage")
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--timeout", type=float, default=10)
    parser.add_argument("--syntax-only", action="store_true",
                        help="Check Mellow's native parser against positive syntax and parse-time negative Test262 cases")
    parser.add_argument("--constructor-syntax", action="store_true",
                        help="Check the ECMAScript constructor grammar without evaluation")
    parser.add_argument("--standards-runtime", action="store_true",
                        help="Execute ECMAScript Script and Module variants in a fresh realm")
    parser.add_argument("--probe-staging", action="store_true",
                        help="Diagnose unreviewed staging tests instead of excluding them; not for release gates")
    options = parser.parse_args()
    global PROBE_STAGING
    PROBE_STAGING = options.probe_staging
    syntax_only = options.syntax_only or options.constructor_syntax
    if options.standards_runtime and syntax_only:
        parser.error("--standards-runtime runs execution cases and cannot be combined with syntax-only checks")
    if (options.jobs < 1 or not isfinite(options.timeout) or options.timeout <= 0
            or min(options.max_files, options.sample_per_group) < 0):
        parser.error("jobs and timeout must be positive, and sample and file limits cannot be negative")
    suite = options.suite.resolve()
    worker = options.worker.resolve()
    if not worker.is_file():
        parser.error(f"Worker DLL not found: {worker}")
    worker_assemblies = {
        assembly.name: sha256(assembly.read_bytes()).hexdigest()
        for assembly in sorted({worker, worker.with_name("Mellow.Compilers.dll"), worker.with_name("Mellow.EcmaScript.dll")})
        if assembly.is_file()
    }
    actual = subprocess.check_output(["git", "-C", str(suite), "rev-parse", "HEAD"], text=True).strip()
    if actual != REVISION:
        parser.error(f"Expected Test262 revision {REVISION}, found {actual}")
    changes = subprocess.check_output(
        ["git", "-C", str(suite), "status", "--porcelain", "--", "test", "harness"], text=True
    )
    if changes:
        parser.error("The pinned Test262 test and harness directories must be clean")
    cases = list(discover(suite, re.compile(options.select), options.max_files, options.standards_runtime))
    if not cases:
        parser.error("No Test262 cases matched")

    output = options.output
    output.mkdir(parents=True, exist_ok=True)
    inventory_path = output / "inventory.json.partial"
    results_path = output / "results.jsonl.partial"
    summary_path = output / "summary.json.partial"
    write_inventory(cases, inventory_path)
    population = len(cases)
    if options.sample_per_group:
        cases = sample_baseline(cases, options.sample_per_group)
    if not cases:
        parser.error("No in-profile Test262 cases matched the sample")
    batches = [cases[index::options.jobs] for index in range(options.jobs)]
    command = ["dotnet", str(worker), str(suite)]
    if options.standards_runtime:
        command.append("--standards-runtime")
    print(f"{population} variants discovered, {len(cases)} selected", flush=True)
    harness_timeout = max(30, options.timeout)
    preflight = {} if syntax_only else preflight_harness(cases, suite, command, harness_timeout, min(4, options.jobs))
    harness_blockers = {
        name: (result.get("detail") or result["stage"])
        for name, result in preflight.items() if result["stage"] != "complete"
    }
    print(f"{len(preflight)} harness files checked, {len(harness_blockers)} blocked", flush=True)
    for name, detail in sorted(harness_blockers.items()):
        print(f"  {name} | {detail}", flush=True)
    totals, issues = Counter(), Counter()
    groups, features, modes = defaultdict(Counter), defaultdict(Counter), defaultdict(Counter)
    processed = 0
    completed = SimpleQueue()

    def run_batch(batch):
        try:
            for result in execute(batch, command, options.timeout, harness_timeout, harness_blockers, syntax_only,
                                  options.constructor_syntax):
                completed.put(result)
        except Exception as exception:
            completed.put(exception)

    with ThreadPoolExecutor(max_workers=options.jobs) as pool, results_path.open("w", encoding="utf-8") as report:
        for batch in batches:
            pool.submit(run_batch, batch)
        for _ in cases:
            result = completed.get()
            if isinstance(result, Exception):
                raise result
            report.write(json.dumps(result, ensure_ascii=True, sort_keys=True) + "\n")
            status = result["status"]
            totals[status] += 1
            groups[result["group"]][status] += 1
            modes[result["mode"]][status] += 1
            for feature in result["features"]:
                features[feature][status] += 1
            if status == "excluded":
                issues[result["issue"]] += 1
            processed += 1
            if processed % 5000 == 0 or processed == len(cases):
                print(f"{processed}/{len(cases)} variants classified", flush=True)
    summary = dict(revision=REVISION, select=options.select, maxFiles=options.max_files, timeoutSeconds=options.timeout,
                   variants=processed, totals=totals, groups=groups, features=features, modes=modes, exclusions=issues,
                   harnessPreflightTimeoutSeconds=harness_timeout, harnessBlockers=harness_blockers,
                   population=population, samplePerGroup=options.sample_per_group, syntaxOnly=syntax_only,
                   workerAssemblySha256=worker_assemblies, probeStaging=PROBE_STAGING)
    if syntax_only:
        summary["parser"] = "Mellow.EcmaScript.EcmaScriptParser" if options.constructor_syntax else "Mellow.EcmaScript.Interpreter.Parse"
    if options.standards_runtime:
        summary["runtime"] = "Mellow.EcmaScript.EcmaScriptRuntime"
    summary_path.write_text(json.dumps(summary, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    inventory_path.replace(output / "inventory.json")
    results_path.replace(output / "results.jsonl")
    summary_path.replace(output / "summary.json")
    print(json.dumps(totals, sort_keys=True))
    return int((syntax_only or options.standards_runtime) and processed != totals["pass"] + totals["excluded"])


if __name__ == "__main__":
    raise SystemExit(main())
