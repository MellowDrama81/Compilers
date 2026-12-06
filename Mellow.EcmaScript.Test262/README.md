# Mellow.EcmaScript Test262 baseline

This runner measures the existing Mellow interpreter against [ECMA-262, 17th edition](https://262.ecma-international.org/17.0/) and [ECMA-402, 13th edition](https://402.ecma-international.org/13.0/). It pins [Test262 revision 6eec1ac](https://github.com/tc39/test262/commit/6eec1ac9ee144dafd8f344d73a21f36bfc9f6755), the last upstream main commit before July 2026 UTC. Test262 tracks the evolving draft, so the baseline records staging tests and tagged post-edition proposals as scope exclusions. It measures Annex B separately and includes the released Intl tests. The suite and generated reports live under the ignored `artifacts` directory.

## Reproduce

From the repository root, with Git, the .NET 10 SDK or later, and Python 3.10 or later:

```powershell
git clone --no-checkout --filter=blob:none https://github.com/tc39/test262.git artifacts/test262
git -C artifacts/test262 config core.longpaths true
git -C artifacts/test262 -c core.autocrlf=false checkout --detach 6eec1ac9ee144dafd8f344d73a21f36bfc9f6755
python -m pip install -r Mellow.EcmaScript.Test262/requirements.txt
dotnet build Mellow.EcmaScript.Test262 -c Release
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll --output artifacts/test262-phase0 --jobs 12 --timeout 5 --sample-per-group 4
dotnet test Mellow.EcmaScript.Tests
```

The Phase 0 command samples up to four cases per directory group, mode, and test kind, then adds cases to cover each in-profile feature tag and keeps strict/sloppy pairs together. The inventory still covers the entire pinned suite. Omit `--sample-per-group` for an exhaustive measurement and choose a separate output directory. Use `--select '^test/language/module-code/'` for a focused run.

The runner checks the suite revision and rejects modifications to its test or harness directories. It emits three reports. A completed measurement can contain failures.

- `inventory.json` maps Test262 clause annotations and feature tags to directory groups and source-file counts. It also counts files without a clause annotation.
- `results.jsonl` records each variant, its observed phase and outcome, and any expected error metadata.
- `summary.json` counts outcomes by feature tag, directory group, execution mode, and exclusion.

## How the baseline runs

- The worker starts a fresh Mellow realm and job loop per variant. It evaluates the upstream `assert.js`, `sta.js`, and declared includes as JavaScript, with `doneprintHandle.js` for async cases. Raw cases receive no source prefix or harness scripts. Standard strict variants receive the Test262 directive prefix. The current interpreter still decides the meaning of that directive.
- Standalone cases use `Interpreter.Parse` and `Block.Run`. Modules use `ModuleLoader.Import` with fixture paths resolved relative to the importing file. The parser and loader still have the same Script/Module and linking limitations as the engine. Those are measured gaps.
- The lexer recognizes `$` in identifiers and keyword boundaries so the upstream helpers and bindings such as `$262` and `$DONE` can run as written.
- Negative tests pass only when the observable error type and phase match metadata. Root parse failures are observed before running harness code. A C# exception without a corresponding interpreter error type does not satisfy an expected JavaScript error. An async test passes when the upstream `$DONE` helper signals successful completion and evaluation finishes without throwing.
- The runner parses shared harness files in a preflight before running the variants. If a helper cannot be parsed within the preflight deadline, cases that need it still go through root parsing and are marked `harness-blocked` if they reach setup. Workers allow at least 30 seconds per helper. The test's deadline applies separately to entry parsing and evaluation, so loading a large helper for the first time does not consume the test's budget.
- A worker that crashes or exceeds the per-variant deadline is replaced before the next variant. Reports distinguish engine parse/runtime failures, helper failures, wrong or missing negative errors, async completion failures, and worker failures. These counts are a diagnostic baseline, since the current Script/Module evaluator also limits how faithfully some helpers and phase boundaries can be modeled. [Test262 interpretation rules](https://github.com/tc39/test262/blob/6eec1ac9ee144dafd8f344d73a21f36bfc9f6755/INTERPRETING.md)

## Native parser check

Use the same pinned checkout and worker build to check syntax without evaluating the tests:

```powershell
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll --output artifacts/test262-native-syntax --jobs 6 --syntax-only --sample-per-group 4
```

The worker passes Script and Module inputs through the shared `Interpreter.Parse` entry point. A parse-negative case must produce its expected error type. Every other in-profile case is expected to parse, including cases whose expected failure occurs during linking or evaluation. Strict variants receive the Test262 directive prefix and raw inputs reach the parser without a runner-added prefix. The report measures gaps in the native grammar and early-error handling. The command exits unsuccessfully on any syntax mismatch or worker failure.

The `--constructor-syntax` option runs the ECMAScript syntax gate through `EcmaScriptParser.ParseScript` and `EcmaScriptParser.ParseModule`. The gate checks parse errors and skips evaluation and harness setup. Save its reports separately from the interpreter baseline.

```powershell
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll --output artifacts/test262-constructor-syntax --constructor-syntax --jobs 6 --timeout 35
```

## Standards execution

Use `--standards-runtime` to execute Script and Module variants through `EcmaScriptRuntime`. Each variant has a fresh realm. Test262 harness scripts and the parsed test run in that realm, with additional realms and agents available to tests that request them. The runner records the observed phase and error type. It returns a nonzero exit code if an in-scope variant fails, times out, or cannot run because a harness helper failed.

## Release verification

The [ECMAScript verification workflow](../.github/workflows/ecmascript-verification.yml) runs the repository tests and both unsampled Test262 gates. Its `Release verification` check requires all three to pass. The full runtime includes asynchronous, cross-realm, module and shared-memory agent tests. Keep the Test262 pin in the workflow in sync with the runner. GitHub Actions uploads each Test262 report even when a gate fails.

Each new report records SHA-256 hashes for the worker and the Mellow assemblies next to it. Use a separate worker output directory for each candidate so a running gate continues to use the binaries identified in its report.

With the pinned checkout from [Reproduce](#reproduce), run the same gates locally in PowerShell:

```powershell
dotnet test Mellow.Compilers.sln -c Release
dotnet build Mellow.EcmaScript.Test262 -c Release
$worker = 'Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll'
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-release-syntax --jobs 4 --timeout 90 --constructor-syntax
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-release-runtime --jobs 4 --timeout 250 --standards-runtime
```

The release gates use the pinned scope described below. Staging, tracked post-edition features, the browser's `document.all` host behavior, and the optional sloppy function `caller` extension are reported by reason. Use `--select` to diagnose an individual group between full runs.

## Recorded Phase 0 baseline

The pinned inventory contains **53,404 source files** and **102,578 variants** before profile exclusions. The in-profile inventory maps **1,310 clause annotations** and **178 feature tags** across **244 directory groups**. The recorded sample represents all 244 groups and all 178 tags, including cases that require unavailable host hooks.

| Outcome | Variants |
| --- | ---: |
| Passed | 627 |
| Failed or timed out during test parsing or evaluation | 863 |
| Blocked during harness setup | 102 |
| Excluded by tracked host or phase limitations | 271 |
| **Sample total** | **1,863** |

- Of the 863 failures, 679 were runtime errors, 68 were unexpected parse errors, 66 had the wrong error phase, 36 failed async completion, eight had the wrong error type, four failed to raise an expected error, and two timed out.
- All 68 preflight blocks came from `testIntl.js`, which reaches a trailing argument comma the parser rejects. The other 34 setup failures came from `testTypedArray.js` trying to read `resize` from an undefined prototype.
- Fifty of the wrong-phase cases reached `$DONOTEVALUATE` despite requiring an earlier error. Also, 42 runtime failures originated in `asyncHelpers.js` checking for `$DONE` as an own global property. The host supplies the binding, but Mellow's own-property check does not see it on the global object.
- All 2,738 Mellow.EcmaScript xUnit tests passed, including the added regression for a keyword immediately followed by `$` in an identifier.

## Spec coverage map

Use the following directory families and the per-feature counts in `summary.json` to find tests for each implementation area. Some clauses, such as abstract operations, are exercised across several families.

| Specification area | Test262 groups |
| --- | --- |
| ECMA-262 §§5–6 and §12, grammar, source text, and value types | `language/identifiers`, `language/literals`, `language/white-space`, `language/line-terminators`, `language/asi`, `language/comments` |
| ECMA-262 §§7–10, conversions, environments, execution, and internal object operations | `language/types`, `language/expressions`, `language/global-code`, and `built-ins/Object`, `Array`, `Reflect`, `Proxy`, `Function` |
| ECMA-262 §§13–17, expressions, statements, functions, scripts, modules, and early errors | `language/expressions`, `language/statements`, `language/function-code`, `language/global-code`, `language/module-code`, and metadata-tagged negative tests |
| ECMA-262 §§18–28, standard objects and memory | `built-ins/*` including RegExp, JSON, the numeric and text families, Promise, iterators, collections, typed arrays, and Atomics |
| ECMA-262 Annex B and ECMA-402 | `annexB/*` and `intl402/*` |
| Test host validation | `harness/*` |

## Open runner issues

Every temporary exclusion has a local issue ID in the individual and aggregate reports. Remove each exclusion when its dependency lands. The host recognizes direct references to unsupported hooks in tests and included helpers. An indirect hook lookup can still surface as a runtime failure.

| Issue | Excluded tests | Work to re-enable |
| --- | --- | --- |
| T262-01 | `$262.agent` and the `CanBlock` flags in compatibility mode | The standards runner starts concurrent agents with distinct realms, shared memory broadcasts, and the requested blocking policy. |
| T262-02 | `$262.createRealm` in compatibility mode | The standards runner creates a separate realm and exposes its global. Test262 now measures the remaining intrinsic identity and cross-realm job gaps. |
| T262-03 | `$262.detachArrayBuffer` in compatibility mode | The standards runner detaches the buffer and invalidates or updates its views. |
| T262-04 | `$262.evalScript` in compatibility mode | The standards runner evaluates Script code in the realm associated with the hook and returns the script completion. |
| T262-05 | `IsHTMLDDA` | Revisit if a web-compatibility profile includes the browser's `document.all` behavior. |
| T262-06 | `$262.AbstractModuleSource` if encountered independently of proposal tags | Add the source-phase host binding when that proposal enters the target edition. |
| T262-07 | Negative cases that expect a resolution error in compatibility mode | The standards runner links before executing a module body and checks both the resolution phase and the reported error type. |
| T262-09 | Two SpiderMonkey staging files whose source exceeds the parse timeout: 2**21 empty blocks evaluated at runtime, and a 3 MB case-mapping table. The table is also excluded from the syntax gate. | Improve parser throughput for long statement lists and large array literals. |
| T262-10 | `staging/sm/regress/regress-1507322-deep-weakmap.js` in the standards runtime | Replace chained .NET dependent handles in WeakMap with a structure whose collection cost is not quadratic in the chain length. |

`scope-staging` identifies staging cases still outside the measured profile, including the unreviewed SpiderMonkey `extensions/` directory. `scope-implementation-defined` marks reviewed cases that assert one permitted implementation-defined result. `scope-engine-behavior` marks a case that follows V8 and SpiderMonkey where they depart from the published algorithm. `scope-superseded` marks a case that asserts wording an earlier edition replaced, where the current text and another Test262 case agree on the new behavior. `run.py` lists each reviewed file with its reason. Pass `--probe-staging` to execute unreviewed staging files for diagnosis. Its summary records `probeStaging`, and it is not a release gate. Both gates include reviewed cases for published built-ins, set methods, top-level `await`, Uint8Array decoding, cross-realm arrays, and Promise and async function requirements. Review this list when changing the Test262 pin. An unobserved Promise rejection does not establish that asynchronous assertions ran successfully. `scope-post-edition` identifies tagged cases for behavior outside the target editions.

The `canonical-tz` feature tag expects `Intl.DateTimeFormat.resolvedOptions().timeZone` to preserve an input alias. ECMA-402 13th edition specifies the primary identifier, including `UTC` for the UTC aliases. [CreateDateTimeFormat](https://tc39.es/ecma402/2026/#sec-createdatetimeformat)

`scope-optional-caller` identifies the positive, sloppy-mode cases tagged `caller`. The standards runtime uses the required inherited restricted accessors and omits the optional legacy property on individual sloppy functions. The syntax gate still parses these cases, and the runtime still checks the required restrictions. [Restrictions on the caller extension](https://tc39.es/ecma262/2026/multipage/error-handling-and-language-extensions.html#sec-forbidden-extensions)

T262-08 tracks shared helper parse failures or timeouts. These are reported as blocked measurements, with the helper name in each affected row and the preflight details in the summary. Fixing the parser or its performance should allow the runner to evaluate those cases through the upstream helper.
