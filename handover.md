# Mellow.EcmaScript ECMAScript handover

## Where to resume

Continue **Phase 5 — release and verification**. The target is ECMAScript 2026, ECMA-262 17th edition, for Script and Module code, with the corresponding ECMA-402 13th edition requirements for `Intl`. Preserve the existing embedding API while adding standards-mode execution. Keep Mellow.EcmaScript free of third-party libraries. Mellow.Compilers owns generic tokenization and parsing, and Mellow.EcmaScript supplies ECMAScript grammar and language semantics. [Test262 scope and runner](Mellow.EcmaScript.Test262/README.md) · [Mellow.Compilers](Mellow.Compilers/README.md)

Commit `c22ed27` contains the project rename and the shared parser work. The runtime checkpoint builds on that parser and adds the standards execution path.

## Completed phases

| Phase | Evidence |
| --- | --- |
| **0 — Conformance baseline** | Test262 is pinned to `6eec1ac9ee144dafd8f344d73a21f36bfc9f6755`. The original baseline and audit rerun each classified 1,863 variants spanning 244 in-scope groups and 178 feature tags. The audit selected one different variant, and three shared variants timed out on rerun. Use the original report as the historical comparison and the audit report for the latest measurement. [Baseline](artifacts/test262-phase0/summary.json) · [Audit rerun](artifacts/test262-phase0-audit/summary.json) |
| **1 — Standards parser and early errors** | The full syntax gate classified 102,578 variants. All 83,946 in-scope variants passed, including 8,075 expected parse errors. The other 18,632 were staging or post-edition exclusions. The refactor passed 3,130 unit tests across Mellow.Compilers and Mellow.EcmaScript. A later audit reran the 233 native frontend tests successfully. [Syntax gate](artifacts/test262-shared-grammar/summary.json) · [Frontend tests](Mellow.EcmaScript.Tests/NativeSyntaxTests.cs) |
| **2 — Runtime foundations** | The standards Script evaluator and compatibility API passed the repository tests. The focused runtime reports below cover the exit gate and account for the remaining module, library and optional extension cases. |
| **3 — Execution protocols** | All targeted module, Promise, iterator, generator, async and Script host variants within Phase 3 scope passed. The focused runs also identified resizable ArrayBuffer cases for Phase 4. The full syntax gate passed. |
| **4 — Standard libraries** | All 39,558 applicable variants passed across 99 runtime groups. The inventory covers 996 clause annotations. The latest calendar and collation changes were verified against their full affected groups. [Runtime gate](artifacts/test262-phase4-revised-acceptance/summary.json) · [Clause inventory](artifacts/test262-phase4-revised-acceptance/inventory.json) |

Use `Parser.Parse<ScriptRoot>`, `Parser.Parse<ModuleRoot>`, or `Parser.Parse<EvalRoot>` for syntax trees and source spans. `EcmaScriptParser` also provides these goals and a dynamic-function API that parses parameter and body fragments separately. `EcmaScriptRuntime.Execute(ScriptRoot)` runs standards Script code in a persistent realm. The compatibility API continues through `Interpreter` and `ModuleLoader`. [Root grammars](Mellow.EcmaScript/EcmaRoots.cs) · [Parser API](Mellow.EcmaScript/EcmaScriptParser.cs) · [Standards runtime](Mellow.EcmaScript/EcmaScriptRuntime.cs)

## Phase 2 — Runtime foundations

1. **Connect the standards Script tree to an evaluator.** Choose the execution representation and implement a small end-to-end slice with declarations, identifier lookup, assignment, calls, and abrupt completion. Add an explicit standards-mode execution path that accepts a parsed Script and a persistent realm.
2. **Implement environments and declaration instantiation.** Model global, declarative, object, and function environments. Implement lexical initialization and the temporal dead zone, global `var` and function bindings, closure capture, and reference resolution. Carry strictness from the parsed goal into execution. Start with the existing realm and context implementations. [Realm](Mellow.EcmaScript/Values/Realm.cs) · [Context](Mellow.EcmaScript/Context.cs)
3. **Unify call, construct, and eval behavior.** Implement call-site `this`, strict and sloppy receiver rules, mapped and unmapped `arguments`, parameter initialization order, and direct versus indirect eval. Feed caller context into direct eval and use the dynamic-function parse goal for constructors that accept source text.
4. **Centralize values, references, completions, and object operations.** Share coercion, property keys, descriptors, prototype lookup, property ordering, sparse array behavior, and proxy invariants across the evaluator and built-ins. Reuse the existing operations where they match the specification. [Object operations](Mellow.EcmaScript/Values/ObjectOperations.cs)

**Exit gate.** Run focused execution suites for global code, declarations, scope, functions, coercion, objects, arrays, reflection, and proxies. Check observable values, error types, and error phases. Keep the full syntax gate and the existing embedding tests green.

The standards path evaluates functions, control flow, destructuring, classes and private members, direct and indirect eval, and dynamic function constructors. Its global environment persists across Script roots. Annex B block functions create and update outer bindings in sloppy Script, function and eval code. Generator and async function declarations share the ordinary declaration and parameter initialization machinery. Sparse arrays support indexes across the full array-length range. Reflection, array mutators and proxy traps share property operations, including descriptors for fixed-length typed arrays and errors. Module evaluation and the full resumable execution protocols have separate Phase 3 gates. [ECMAScript Annex B](https://tc39.es/ecma262/2026/multipage/additional-ecmascript-features-for-web-browsers.html#sec-web-legacy-compatibility-semantics-for-block-level-function-declarations)

- The declaration and scope run passed all 3,350 attempted variants and excluded 27. It covers `var`, `let`, `const`, function declarations, `with`, `for...in`, blocks, reference types and Annex B block functions. [Declarations, scope and Annex B](artifacts/test262-phase2-final-scope/summary.json)
- The global code, calls, arguments, eval, tagged template and tail-position run passed 1,925 of 1,954 attempted variants and excluded 48. Of the 29 failures, 23 exercise the optional sloppy function `caller` extension, four require module execution, and two require resizable ArrayBuffers. The standards profile uses the inherited restricted accessors. Strict tail calls reuse the evaluator's call loop, including forwarding through `call`, `apply`, bound functions and proxies. [Global code and calls](artifacts/test262-phase2-final-calls/summary.json) · [Restrictions on the `caller` extension](https://tc39.es/ecma262/2026/multipage/error-handling-and-language-extensions.html#sec-forbidden-extensions)
- The coercion and array run passed 1,646 of 1,656 attempted variants and excluded six. All 1,119 arithmetic, comparison and update-operator variants passed. The ten array failures require resizable ArrayBuffers. [Operator coercion and arrays](artifacts/test262-phase2-final-array-coercion/summary.json)
- The Object, Reflect and Proxy run passed 5,797 of 5,808 attempted variants and excluded 73. The remaining failures are six resizable ArrayBuffer cases and four locale-sensitive String method descriptor cases for Phase 4, plus one module execution case for Phase 3. The evaluator enumerates strings, sparse arrays and prototype properties through the same object operations as reflection. [Object, Reflect and Proxy](artifacts/test262-phase2-final-reflection/summary.json)
- The full constructor syntax rerun passed all 83,946 in-scope variants and excluded 18,632. [Full syntax run](artifacts/test262-phase2-enumeration-syntax/summary.json)
- The .NET suites passed 3,063 ECMAScript tests and 159 compiler tests, including the compatibility API tests.

## Phase 3 — Execution protocols

- Share evaluation semantics between ordinary and resumable execution. Verify iterator closing on abrupt completion, async iteration, async-generator delegation, and promise job ordering with the correct realm.
- Separate module loading, linking, and evaluation. Implement live bindings, export resolution, namespace objects, cycle handling, cached failures, and top-level `await`. Surface resolution failures to Test262 as their own phase.
- Revisit the runtime harness exclusions as their dependencies land. In particular, wire explicit realm creation, same-realm Script evaluation, and module resolution before reopening the corresponding tests.

**Exit gate.** Run iterator, generator, async, Promise, and module execution tests, including cycles and abrupt completion. [Standards module graph](Mellow.EcmaScript/Runtime/Modules.cs) · [Test262 runner issues](Mellow.EcmaScript.Test262/README.md#open-runner-issues)

The standards module graph separates loading, linking and evaluation. Imports and namespace properties read live bindings. Evaluation caches completion across each cycle and uses the shared async driver for top-level await. The standards runner now checks resolution errors and runs the tests that use `$262.createRealm` and `$262.evalScript`. [Standards modules](Mellow.EcmaScript/Runtime/Modules.cs) · [Module regression tests](Mellow.EcmaScript.Tests/StandardsModuleTests.cs)

- Module execution passed 1,791 variants and excluded 740 post-edition variants. The run covers resolution failures, namespace objects, cycles, top-level `await` and dynamic import. The graph also provides `ExecuteScript` for Script roots that use dynamic import. [Module execution](artifacts/test262-phase3-acceptance-modules/summary.json) · [Execution protocol regression tests](Mellow.EcmaScript.Tests/StandardsExecutionProtocolTests.cs)
- The generator, async and iteration run passed 7,704 variants and excluded 38. All eight failures require resizable ArrayBuffers, which Phase 4 covers. [Generators, async and iteration](artifacts/test262-phase3-acceptance-coroutines/summary.json)
- Promise and iterator intrinsics passed 2,228 variants and excluded 356. The reopened Script host run passed all 682 variants. [Promise and iterator intrinsics](artifacts/test262-phase3-acceptance-intrinsics/summary.json) · [Script host](artifacts/test262-phase3-acceptance-script-host/summary.json)
- The Object, Reflect and Proxy regression run passed 3,993 variants, and the Array regression run passed 723. Their 38 remaining failures require resizable ArrayBuffers. The full constructor syntax run passed all 83,946 in-scope variants and excluded 18,632. [Object, Reflect and Proxy](artifacts/test262-phase3-acceptance-object-regression/summary.json) · [Arrays](artifacts/test262-phase3-acceptance-array-regression/summary.json) · [Full syntax run](artifacts/test262-phase3-final-syntax/summary.json)
- The .NET suites passed 3,077 ECMAScript tests and 159 compiler tests, including the compatibility API tests.

## Phase 4 — Standard libraries

- Use `inventory.json` to audit intrinsics, constructors, methods, and property descriptors against the pinned edition. The current baseline provides clause and feature mappings for this work.
- Treat RegExp execution, binary data and shared memory, and ECMA-402 as separate workstreams. Verify Unicode matching and flags, ArrayBuffer and typed array semantics, SharedArrayBuffer and Atomics, and locale negotiation and formatting behavior.
- Track host facilities separately. Node APIs, the DOM, timers, and `structuredClone` are host integrations. Document which optional Annex B behaviors the execution profile supports.

The standards runtime includes the standard collection, JSON, numeric, string, date, RegExp, binary-data, and Intl families. Internationalization data comes from CLDR 48, Unicode 17, and IANA tzdb 2026b. The runtime embeds those data sets and uses .NET functionality where appropriate. Shared buffers use stable pages and overlapping atomic integer accesses operate on the same storage words across growth. The C# `ArrayBufferValue.Data` property exposes a byte snapshot for shared buffers.

The legacy profile includes HTML-style Script comments, sloppy block functions, legacy numeric and string escapes, global `escape` and `unescape`, Object's legacy accessor methods, String HTML wrapper and `substr` methods, Date's legacy year methods and `toGMTString`, and RegExp's legacy syntax, `compile`, and static accessors. Sloppy functions use the required inherited restrictions on `caller` and `arguments`. The standalone host has no `document.all`, and the Test262 agent, realm, GC, and detachment hooks live in the runner. [Annex B](https://tc39.es/ecma262/2026/multipage/additional-ecmascript-features-for-web-browsers.html)

The repository exposes timers, `queueMicrotask`, and `structuredClone` as host helpers. Node and browser APIs are outside the library acceptance scope. Mellow.EcmaScript has a project reference to Mellow.Compilers and no package references.

| Check | Evidence |
| --- | --- |
| Built-ins, Intl and Annex B built-ins | All 39,558 applicable variants passed, with no harness blocks. The other 14,637 cases cover 14,598 post-edition variants, 21 optional sloppy `caller` variants, and 18 browser `document.all` variants. The linked calendar and collation reruns cover the subsequent changes and reproduce the gate's outcomes for each affected case. [Runtime gate](artifacts/test262-phase4-revised-acceptance/summary.json) |
| Binary data and shared memory | 5,598 passed and 128 were outside the profile. This run includes resizable buffers, DataView, typed arrays, Uint8Array encoding, and the focused Function source changes. [Binary data and Atomics](artifacts/test262-phase4-shared-block/summary.json) |
| RegExp Unicode sets | All 304 variants passed after fixing case folding for strings inside `v` character classes. [Unicode-set rerun](artifacts/test262-phase4-v-sets/summary.json) |
| Date and DateTimeFormat | 1,536 passed and 164 were outside the profile after the calendar changes. Repository tests cover historic and future dates, local era transitions, Adar and Adar II, leap-month labels, and the Date range limits. [Calendar rerun](artifacts/test262-phase4-calendar-edges/summary.json) |
| Intl collation and String | All 194 variants passed after the numeric collation fix, including the core `String.prototype.localeCompare` group. A repository regression covers supplementary decimal digits and case ordering when numeric runs compare equal. [Intl collation rerun](artifacts/test262-phase4-collation/summary.json) · [Core localeCompare rerun](artifacts/test262-phase4-localecompare/summary.json) |
| Full syntax | 83,938 passed and 18,640 were outside the profile. [Syntax gate](artifacts/test262-phase4-syntax-gate/summary.json) |
| Repository tests | 3,090 interpreter and 159 compiler tests passed. |

A direct audit confirmed all 42 global constructor properties from ECMA-262 §19.3, the other specified global properties, and the constructor and function properties of `Intl`. It checked namespace methods, constants, and tags on `Math`, `JSON`, `Atomics`, `Reflect`, and `Intl`, including their types and descriptor flags. [Global object](https://tc39.es/ecma262/2026/multipage/global-object.html) · [Intl object](https://tc39.es/ecma402/2026/#intl-object)

DateTimeFormat uses Gregorian-derived year arithmetic for Buddhist and ROC dates, calendar arithmetic for Hebrew and the Islamic tabular variants, and CLDR era boundaries for Japanese dates. Chinese and Dangi have an astronomical approximation outside the .NET tables, and the Persian calendar uses a 33-year cycle from the nearest supported boundary. Named zones use the embedded IANA rules. Extreme calendar dates outside modern reference data are approximate. [ECMA-402 calendar conversion](https://tc39.es/ecma402/2026/#sec-tolocaltime)

The Phase 4 exit gate passed. The full runtime run includes 3,790 RegExp and RegExp string iterator variants, the binary-data and Atomics families, and all applicable ECMA-402 groups. Phase 5 owns the full-language runtime gate and CI integration.

## Phase 5 — Release and verification

- Expose and document standards-mode Script and Module execution alongside the compatibility API. Verify migration and embedding behavior for current callers.
- Add the full pinned Test262 run to CI, including async, cross-realm, and agent coverage. Close required host and phase gaps, and document any remaining scope exclusions with their rationale.
- Require the full applicable runtime suite, the Phase 1 syntax gate, and the repository tests for the release.

## Reproduce the checks

Use the pinned checkout and Python dependencies described in the [runner setup](Mellow.EcmaScript.Test262/README.md#reproduce). Generated reports live under the ignored `artifacts/` directory. Choose a fresh report directory for each measurement so earlier evidence remains available.

```powershell
dotnet test Mellow.Compilers.Tests
dotnet test Mellow.EcmaScript.Tests
dotnet build Mellow.EcmaScript.Test262 -c Release
$worker = 'Mellow.EcmaScript.Test262/bin/Release/net9.0/Mellow.EcmaScript.Test262.dll'
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-handover-runtime --jobs 12 --timeout 5 --sample-per-group 4
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-handover-syntax --constructor-syntax --jobs 12 --timeout 70
```

For Phase 2 execution checks, run the standards evaluator with `--standards-runtime` and use `--select` for the affected groups. The runner checks both the expected error type and the phase. The sample below is diagnostic. Omit the sample limit for a complete run of the selected groups.

```powershell
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-phase2-runtime --standards-runtime --select '^test/(language/(global-code|block-scope|identifier-resolution|function-code|arguments-object|eval-code|statements/(let|const|variable|function)|types)|built-ins/(Object|Reflect|Array|Proxy|Function)/)' --sample-per-group 3 --jobs 4
```

The Phase 4 runtime gate covers the standard-library groups, Annex B built-ins, and ECMA-402. Its timeout accommodates the exhaustive RegExp escape and Unicode cases.

```powershell
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-phase4-runtime --standards-runtime --select '^test/(built-ins|annexB/built-ins|intl402)/' --jobs 12 --timeout 250
```
