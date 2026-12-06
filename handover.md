# Mellow.EcmaScript conformance handover

## Target and current status

Full conformance remains open. Phases 0–5 established the parser, runtime, built-ins, and release checks. The .NET 10 migration reproduced the full .NET 9 Test262 baseline. The confirmed RegExp backreference defects are fixed and locally verified with focused coverage. The [conformance audit](Mellow.EcmaScript.Test262/conformance.md) records the requirements reviewed so far and the work still open.

The target is ECMAScript 2026 for the standalone Script and Module host, including ECMA-262, 17th edition, and ECMA-402, 13th edition. The audit also covers eval and dynamically constructed functions. Browser and Node APIs belong to their respective hosts. Record how the standalone host implements the hooks required by the standards and which optional Annex B features it supports. [ECMA-262 conformance](https://tc39.es/ecma262/2026/multipage/conformance.html#sec-conformance) · [ECMA-402 conformance](https://tc39.es/ecma402/2026/#conformance)

Mellow.Compilers owns generic tokenization and parsing through its class-based grammar framework. Mellow.EcmaScript defines ECMAScript's grammar and language semantics and uses no third-party libraries. Use `EcmaScriptRuntime` and its module graph for standards execution. Preserve compatibility behavior for existing `Interpreter` and `ModuleLoader` callers. [Compiler architecture](Mellow.Compilers/README.md) · [Standards embedding](Mellow.EcmaScript/README.md#standards-execution)

## Verified .NET 10 baseline

| Check | Pass | Excluded | Evidence |
| --- | ---: | ---: | --- |
| Full Test262 runtime | 83,845 | 18,733 | [Runtime summary](artifacts/test262-net10-runtime/summary.json) |
| Full Test262 syntax | 83,938 | 18,640 | [Syntax summary](artifacts/test262-net10-syntax/summary.json) |
| Release solution tests | 3,252 | | Local .NET 10 run |

Both Test262 runs classified all 102,578 variants of revision `6eec1ac9ee144dafd8f344d73a21f36bfc9f6755`. The runtime excluded 15,859 post-edition, 2,781 staging, 70 browser `document.all`, and 23 optional sloppy function `caller` variants. Treat those classifications as the starting point for the exclusion audit. Test262 coverage is incomplete. The baseline is local, and hosted CI verification of the release commit remains pending. [Test262 coverage goals](https://github.com/tc39/test262#goals--state-of-the-test262) · [Release verification workflow](.github/workflows/ecmascript-verification.yml)

The current runtime embeds Unicode 17, CLDR 48, and IANA tzdb 2026b data. Existing approximations at extreme calendar dates are a starting point for the ECMA-402 audit.

## Open work

### 1. Inventory the requirements and review exclusions

- [x] Map each applicable normative requirement to its specification clause, implementation, evidence, and status. The [clause map](Mellow.EcmaScript.Test262/clause-map.md) covers all 2,645 published clauses. 1,214 are named by passing Test262 tests and 170 by passing [clause checks](Mellow.EcmaScript.Test262/clause_checks.js). 968 are reached from those through algorithm steps, 136 are containers whose subclauses all have evidence, and 26 are reviewed by reading because script cannot observe them. The remaining 131 are informative or answered by the host profile. None is failing or unreviewed. The checks found that AggregateError instances had an own `name` property, which is now fixed. [Mapper](Mellow.EcmaScript.Test262/map_clauses.py)
- [x] Review the runtime and syntax exclusions against the pinned editions. Restore any required cases, and link each retained exclusion to the applicable clause and reason. Track post-edition work separately from the 2026 release gate. Every draft feature tag is absent from the published 262-17.0 and 402-13.0 texts, and the 117 staging variants for explicit resource management, decorators, Temporal and source-phase imports are now classified as post-edition. The retained exclusions are optional host features (HTMLDDA under Annex B, sloppy `caller` under the forbidden-extensions clause), implementation-defined results, one reference-engine behavior, one superseded assertion and four no-Intl variants, each with its clause in the [exclusion table](Mellow.EcmaScript.Test262/conformance.md#exclusions).
- [x] Record the supported host profile, applicable optional features, host hooks, implementation-defined choices, and reference data versions. Verify the constraints that apply to each choice. The [host profile record](Mellow.EcmaScript.Test262/conformance.md#standalone-host-profile) covers every Annex D host hook and host-defined object and every implementation-defined or implementation-approximated facility in the 17th edition, with Unicode 17.0.0, CLDR 48.0.0 and IANA 2026b. [host_profile.py](Mellow.EcmaScript.Test262/host_profile.py) checks each observable choice in the standards runtime, including 400,985 Math results within 2 ulps of V8, and passes.

The staging review now restores all of `test/staging/sm/`, including the 118 variants in `extensions/`. The staging runtime gate passes 2,620 variants with 161 exclusions, and the syntax gate passes 2,657 with 124 exclusions, up from 802 and 810. A diagnostic run with the new `--probe-staging` option found 39 failing SpiderMonkey variants. Seven deviations were fixed, as described under item 3. The remaining reviewed exclusions are listed in `run.py` with their reasons:

- Optional sloppy `caller` and `arguments` access: 14 variants
- Implementation-defined results (Date.parse fallbacks, Math.expm1 precision, slash escaping): 8 variants
- A V8 and SpiderMonkey hoisting behavior that the published algorithm forbids: 1 variant
- No performance issues: T262-09, parser throughput, and T262-10, quadratic WeakMap chain collection, are fixed.

[Staging runtime](artifacts/test262-conformance-parser-runtime/summary.json) · [Staging syntax](artifacts/test262-conformance-parser-syntax/summary.json) · [Exclusion review](Mellow.EcmaScript.Test262/conformance.md#exclusions)

### 2. Fix Unicode case-insensitive RegExp backreferences

- [x] Fix the confirmed case-insensitive failures and prevent case-sensitive Unicode backreferences from matching half a surrogate pair. Standards patterns with Unicode or case-insensitive backreferences now compare input elements directly and keep captures in original UTF-16 coordinates. All 6,256 checks generated from Unicode 17 case folding data passed, and 7,656 generated execution cases agreed with V8 and SpiderMonkey. [Matcher](Mellow.EcmaScript/Unicode/RegExpMatcher.cs) · [Regressions](Mellow.EcmaScript.Tests/StandardsLibraryTests.cs) · [BackreferenceMatcher](https://tc39.es/ecma262/2026/multipage/text-processing.html#sec-backreference-matcher)
- [x] Coerce RegExp lastIndex through the standard numeric conversion. A Date object's overridden valueOf now determines the starting index and can throw, even for a non-global RegExp. All 46 targeted repository tests and 456 focused Test262 variants passed after this fix. [RegExp regressions](Mellow.EcmaScript.Tests/StandardsLibraryTests.cs) · [Test262 execution](artifacts/test262-conformance-regexp-index/summary.json)
- [x] Audit numeric and named references, unmatched and empty captures, capture rollback, lookaround, legacy and Unicode modes, scoped modifiers, astral characters, and UTF-16 result indices. Keep the original text in captures. Verify the fixes with focused regressions and the full RegExp Test262 groups. A differential run compared 24,135 cases with V8 and SpiderMonkey: 195 written for these areas and 24,000 random patterns over them in every flag combination, checking captures, groups, `d`-flag indices, lastIndex and errors. Where the two engines agree, the standards runtime matched every case. They disagreed on 60 cases, and in each the runtime follows SpiderMonkey and the specification. V8 accepts a duplicate group name nested in the first alternative of a group with the same name, applies a modifier's case-insensitivity after its group, finds an empty `u`-mode match inside a surrogate pair, and misses a case-insensitive match in two patterns. The full runtime and syntax gates pass every RegExp variant. [Differential runner](Mellow.EcmaScript.Test262/regexp_differential.py) · [Cases](Mellow.EcmaScript.Test262/regexp_cases.js) · [Regressions](Mellow.EcmaScript.Tests/StandardsLibraryTests.cs) · [Report](artifacts/regexp-differential.txt)

The following expressions now return `true` in the standards runtime.

```javascript
/(s)\1/iu.test("s\u017F")
/(\u03C3)\1/iu.test("\u03C3\u03C2")
/(\u{10400})\1/iu.test("\u{10400}\u{10428}")
/foo(.+)bar\1/u.exec("foo\uD834bar\uD834\uDC00") === null
```

The focused gate passed all 3,916 variants for RegExp, its string iterator prototype, Annex B RegExp and the restored Unicode backreference case. The differential audit above covers the areas this item listed. Matching limits, such as backtracking on very long inputs, were outside it. [RegExp Test262](artifacts/test262-conformance-regexp-lazy-focused/summary.json)

### 3. Audit the language and standard libraries

- [x] Check lexical goals, grammar, and early errors across Script, Module, eval, and dynamic function constructors.
- [x] Check evaluation order, coercion and numeric boundaries, property descriptors and proxy invariants, completion records, realms and error identity, and iterator closing.
- [x] Check Promise job ordering, module linking and cycles, top-level `await`, and the required host hooks for execution.
- [x] Check all built-ins, including binary data and shared memory. Exercise overlap, buffer growth, and Atomics with concurrency tests that check the permitted outcomes. Review observable weak-reference and finalization behavior under the standard's constraints.
- [x] Audit ECMA-402 separately for locale negotiation, option access and evaluation order, rounding, formatting parts, calendar and time-zone behavior, and permitted data-dependent results.

The evaluation-order audit fixed parent constructor lookup in super(), attribute collection and validation in dynamic import, the compilation policy check in dynamic function constructors, and endpoint conversion in both DateTimeFormat range methods. The numeric audit fixed Number exponentiation with a NaN exponent. The realm audit fixed borrowed array, primitive, generator and Error prototype methods, per-realm Math and Reflect objects, and the owning realms of Proxy and eval. A cross-agent regression exercises atomic updates to overlapping views during shared buffer growth. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md)

The generator and Error audit passed 2,307 Test262 variants. The host-hook audit passed 637 variants for import.meta, weak references, finalization and Atomics waiting and notification. The audit records the host choices and the remaining work on cross-realm jobs and module loading. [Generator and Error report](artifacts/test262-conformance-generator-realms/summary.json) · [Host-hook report](artifacts/test262-conformance-host-hooks/summary.json)

Finalization jobs now stop processing a registry when its callback throws and drain other ready jobs before the host reports the error. A later checkpoint can process the registry's remaining cells. The regression checks the original error identity, another registry's cleanup, and a Promise reaction queued by the failing callback. The updated worker passed all 603 WeakRef, FinalizationRegistry, WeakMap and WeakSet Test262 variants. [Host operation and regression evidence](Mellow.EcmaScript.Test262/conformance.md#standalone-host-profile) · [Focused Test262](artifacts/test262-conformance-finalization/summary.json)

Promise reaction and thenable jobs now select the handler's realm when queued. The regression verifies the error realm when a handler is revoked before or after queueing. Capability executors, thenable resolving functions and finally handlers also expose the prototype for their creating realm. The focused Promise and async run passed 3,845 variants, and both independent engines agreed with the new realm regressions. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md) · [Promise and async report](artifacts/test262-conformance-promise-jobs/summary.json)

Async generator results now finish their synchronous Promise resolution step before processing reentrant requests made by a `then` getter. The regression covers reentrant `next`, `throw` and `return` during yield and completion, and verifies immediate settlement once the generator queue is empty. All 1,944 focused Test262 variants passed. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#realm-ownership) · [Async generator Test262](artifacts/test262-conformance-async-generator-queue/summary.json)

Async generator requests now resolve or reject in the realm of the method that created the request's Promise. The cross-realm regression checks errors from a revoked result `then` and a revoked rejection handler. The published algorithms give both errors the Promise's realm. The tested V8 and SpiderMonkey builds produce errors in the generator's realm for these cases. The updated worker passed 3,845 Promise and async Test262 variants and classified the other 178 selected variants as post-edition. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#realm-ownership) · [Promise and async rerun](artifacts/test262-conformance-async-generator-realm/summary.json)

The runtime now tracks the active script or module separately from the realm. Indirect eval and Function use it for dynamic import resolution, including after async resumptions. Promise jobs restore the source that was active when the job was queued. The regression distinguishes module and script referrers, including a Promise registered by one script and settled by another. Test262 passed 6,226 variants across eval, functions, Promises, generators and modules, with 939 exclusions. [Source and job evidence](Mellow.EcmaScript.Test262/conformance.md#promise-jobs) · [Focused Test262](artifacts/test262-conformance-active-source/summary.json)

Static and dynamic imports now reuse successful module records for the same referrer, specifier and attribute set. The regressions cover reversed attribute order, distinct attribute values, a distinct script record with the same name, and retry after a failed load. The focused Test262 run passed 1,760 variants and recorded 745 exclusions. [Host operation and evidence](Mellow.EcmaScript.Test262/conformance.md#standalone-host-profile) · [Module Test262](artifacts/test262-conformance-module-requests/summary.json)

Dynamic import now settles its Promise in the Promise's own realm. The cross-realm regression uses a namespace with a revoked `then` export to verify the error realm. The focused module rerun passed all 1,760 in-scope variants. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#promise-jobs) · [Module rerun](artifacts/test262-conformance-import-realm/summary.json)

Proxy ownKeys now rejects an invalid element type before reading a later getter. Duplicate detection still follows collection of the complete list. The regression matches V8 and SpiderMonkey, and all 913 Proxy and Reflect Test262 variants in the focused run passed. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#proxy-operations) · [Proxy and Reflect Test262](artifacts/test262-conformance-proxy-keys/summary.json)

Own-key enumeration now reads the shared property stores on collection, weak-reference and binary-data objects. Object and Reflect enumeration, JSON serialization and property copying see those keys, and a Proxy trap cannot hide a non-configurable key from those targets. The regression agrees with V8 and SpiderMonkey. The focused run passed 11,548 variants with 84 exclusions. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#proxy-operations) · [Built-in Test262](artifacts/test262-conformance-builtin-keys/summary.json)

Iterator helpers now mark unstarted helpers complete before calling the underlying iterator's return method. Borrowed methods also run the helper body in its creating realm, which determines yielded results and errors raised while the body runs. The focused Iterator run passed 852 variants. The audit records reference-engine differences for reentry and cross-realm results. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#iterator-helpers) · [Iterator Test262](artifacts/test262-conformance-iterator-helpers/summary.json)

DataView and TypedArray now retain wide JavaScript indices through coercion, alignment and detached-buffer checks. The regression verifies exception precedence when the index exceeds .NET's integer range and when it exceeds JavaScript's allowed range. All 126 additional probes agreed with V8 and SpiderMonkey across attached, detached and resized buffers. The focused binary-data run passed 5,994 Test262 variants with 100 post-edition exclusions. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#numbers-and-shared-memory) · [Binary-data Test262](artifacts/test262-conformance-buffer-wide-indices/summary.json)

The SpiderMonkey staging review fixed seven deviations, and V8 and SpiderMonkey agree with each fix:

- **Error constructors** now read `newTarget.prototype` before converting the message.
- **For-in initializers:** the Annex B `for (var x = function () {} in o)` form now names the function after `x`.
- **Block functions named `arguments`** now replace the arguments binding, as FunctionDeclarationInstantiation step 32 requires.
- **Function-level `"use strict"`** now applies the strict early errors that the parser checked only for strict scripts and class bodies: function declarations as if or labelled bodies, duplicate block functions, for-in initializers, and duplicate parameters or restricted names in nested functions.
- **Catchable stack exhaustion:** a `try` statement could not catch it, because the .NET catch block ran at the exhausted depth. The handler and for-of iterator closing now run after the .NET handler.
- **Var-name collection and the RegExp matcher** now report stack exhaustion as a RangeError instead of a .NET exception.
- **Oversized replacement results** throw a RangeError instead of escaping as a .NET exception.

Twenty new regression cases cover these fixes. [Language requirement evidence](Mellow.EcmaScript.Test262/conformance.md#language-semantics-and-early-errors)

The follow-ups from this review are done:

- **Catch blocks that call script** now capture the error and close the iterator or reject the Promise after the .NET handler. This covers Array.from, the groupBy methods, collection constructors, iterator helpers, async-from-sync iterators, `await`, Promise.try, the Promise combinators, and thenable and reaction jobs. After stack exhaustion each behaves as V8 does in every probed case. [Regressions](Mellow.EcmaScript.Tests/StandardsRuntimeTests.cs)
- **String length checks** now cover `+`, concat, padding, template literals, String.raw, join and JSON.stringify. They throw a RangeError above 2**30 - 33 code units, the longest .NET string, instead of letting an OutOfMemoryException reach the host. [Regressions](Mellow.EcmaScript.Tests/StandardsLibraryTests.cs)
- **T262-10:** WeakMap and WeakSet entries now live on their keys instead of in .NET dependent handles, whose collection was quadratic in a chain's length. The deep WeakMap test passes. [WeakEntries](Mellow.EcmaScript/Values/WeakEntries.cs)
- **T262-09:** the chart parser now skips items that cannot match the next token, predicts each symbol once per offset, compacts finished offsets and reuses their working collections. Symbol starts and terminal reads are kept in arrays indexed by interned contexts, and the tokenizer no longer allocates an enumerator per token. The 3 MB case-mapping table parses in about 16 seconds instead of 143, with a 2.6 GB working set instead of 23.6 GB. A million empty blocks parse in about 13 seconds instead of over 20. Both files are back in the gates: `regress-610026.js` evaluates about 10 million blocks and passed both variants in 162 seconds running in parallel. [Chart parser](Mellow.Compilers/TokenGrammarParser.cs) · [Parser regressions](Mellow.Compilers.Tests/TokenGrammarParserTests.cs)
- **`extensions/`:** the 118 SpiderMonkey extension variants are reviewed and in both gates. Four files that read the optional `caller` or `arguments` property of sloppy functions are excluded from the runtime gate with the other caller tests.

After these follow-ups both full gates classified all 102,578 variants with no failures. Runtime passed 86,464 with 16,114 exclusions, 120 more than before: 114 extension variants, the case-mapping table, the deep WeakMap chain and the 2**21 blocks. Syntax passed 86,595 with 15,983 exclusions, 120 more: the 118 extension variants and the case-mapping table. Release checks passed all 3,344 repository tests: 3,178 ECMAScript tests and 166 compiler tests. [Runtime gate](artifacts/test262-conformance-parser-runtime/summary.json) · [Syntax gate](artifacts/test262-conformance-parser-syntax/summary.json)

Recursion depth for the documented probe rose from about 290 to 1,822 frames on the 1.5 MB main thread stack of the `dotnet` host. The earlier notes called this a 1 MB stack. V8 reaches 10,436 and SpiderMonkey 5,918. A deep recursion runs before tiered compilation optimizes anything, and unoptimized frames used about 4.8 KB per script call. The interpreter methods every call passes through are now compiled optimized from the start. Completion records no longer carry a tail call by value, which had made each one about 64 bytes. Rare cases moved out of the statement and expression dispatchers, and function setup returns before the body runs. On a 1 MB thread, cold recursion went from 188 to 1,161 calls, and from 89 to 585 through an `if` block. Benchmark speed did not change. A regression checks the depth on a 1 MB thread in Release builds. The full runtime gate classified all 102,578 variants with no failures: 86,344 passed and 16,234 were excluded, unchanged from the staging review. The parser did not change, so the syntax gate was not rerun. [Stack exhaustion evidence](Mellow.EcmaScript.Test262/conformance.md#language-semantics-and-early-errors) · [Runtime gate](artifacts/test262-conformance-recursion-runtime/summary.json)

Array-like lengths, splice delete counts, and custom comparator results now use the standard numeric conversion. The regression verifies Date overrides and propagation of a throwing length conversion. V8 and SpiderMonkey agree. [Requirement evidence](Mellow.EcmaScript.Test262/conformance.md#numbers-and-shared-memory)

The Intl audit corrected string overflow and signed underflow without losing exact finite precision. It also corrected exponent grammar and plural range comparison of rounded, unsigned digits. The audit records where available reference engines disagree with the published 2026 algorithms. [Intl requirement evidence](Mellow.EcmaScript.Test262/conformance.md#internationalization)

### 4. Add evidence for uncovered behavior

- [x] Add a regression for each confirmed deviation. Generate boundary cases for Unicode folding, numeric conversions, and observable evaluation order.
- [x] Compare deterministic cases with two independent engines during development. Minimize differences and resolve them against the specification. Verify host- and data-dependent behavior against the applicable constraints.

The final audit pass compared 43,866 generated cases with V8 and SpiderMonkey and found no deviations. The cases cover numeric conversions, the case mapping of every code point, evaluation order traced through Proxy logs on every built-in method, and Intl across fifteen locales. The report classifies 189 permitted differences: 14 approximated `**` results, one case where both references depart from the specification, and 174 Intl choices that ECMA-402 leaves to the implementation. The Intl comparison found eight deviations that are now fixed with regressions: currency and calendar display names, CLDR root aliases for month names and generic calendar patterns, numeric months in Chinese patterns and their resolved options, the Japanese hour width, alternative CLDR patterns, and currency spacing beside NaN. Memory-model litmus tests check atomic totals, message passing, store buffering, tear-free 64-bit reads and notify order; all ten repeated runs gave only permitted outcomes. The full runtime gate classified all 102,578 variants with no failures: 86,464 passed and 16,114 were excluded. All 2,462 in-scope intl402 variants and 3,198 ECMAScript repository tests passed. The clause map links every clause in these areas to its evidence. [Differential comparison and litmus tests](Mellow.EcmaScript.Test262/conformance.md#differential-comparison) · [Runtime gate](artifacts/test262-conformance-audits-runtime/summary.json)

### 5. Verify on the release commit

- [ ] Close all required deviations, attach verification evidence to every applicable normative requirement, and account for every exclusion.
- [ ] Run both full pinned Test262 gates, the Release solution tests, and the targeted regressions on the supported .NET 10 platforms. The existing hosted workflow runs on Windows. Record hosted results for the exact release commit.
- [ ] Publish the target editions, supported host profile, pinned revisions and data versions, and verification results with the release.

The evaluation-order checkpoint passed 83,975 syntax variants. Its runtime run passed 83,879 variants with three timeouts on exhaustive RegExp literal cases. The generator checkpoint passed 83,981 syntax variants. Its runtime run passed 83,884 variants and exposed four Array intrinsic alias failures. The current worker preserves the original per-realm Array methods for arguments objects and typed arrays. All four failures passed in a targeted rerun that passed 460 variants overall. [Evaluation-order runtime](artifacts/test262-conformance-order-runtime/summary.json) · [Generator runtime](artifacts/test262-conformance-generator-candidate-runtime/summary.json) · [Alias rerun](artifacts/test262-conformance-array-aliases/summary.json)

Standards-mode RegExp still validates flags and syntax at construction. It now prepares its execution engine on first use so source-only cases avoid matching setup. Both the control and the deferred-setup runs passed all four exhaustive RegExp literal variants using the original timeout. The earlier Promise and RegExp checkpoint classified all 102,578 pinned variants in both full gates. Syntax passed 84,007 with 18,571 exclusions. Runtime passed 83,914 with 18,664 exclusions. Reports record the worker and runtime assembly hashes. [Focused control](artifacts/test262-conformance-regexp-timeout-control/summary.json) · [Deferred-setup run](artifacts/test262-conformance-regexp-timeout-optimized/summary.json) · [Full runtime](artifacts/test262-conformance-promise-candidate-runtime/summary.json) · [Full syntax](artifacts/test262-conformance-promise-candidate-syntax/summary.json)

The newer Intl checkpoint passed 2,472 Test262 variants covering ECMA-402 and the Number and BigInt locale-formatting methods. The run classified the other 4,220 selected variants as post-edition. The full syntax gate on the subsequent source-tracking checkpoint passed 84,007 variants with 18,571 exclusions. The full runtime gate on the module request caching checkpoint classified all 102,578 variants. It passed 83,914 with 18,664 exclusions and no failures. [ECMA-402 report](artifacts/test262-conformance-intl-numeric/summary.json) · [Source-tracking syntax](artifacts/test262-conformance-active-source-syntax/summary.json) · [Module request runtime](artifacts/test262-conformance-module-requests-runtime/summary.json)

After the staging review, both full gates classified all 102,578 variants with no failures. Runtime passed 86,344 with 16,234 exclusions. Syntax passed 86,475 with 16,103 exclusions. The first runtime run failed one case. `annexB/language/function-code/block-decl-func-skip-arguments.js` asserts the pre-2026 text for block functions named `arguments`, which contradicts the 17th edition and a staging test. It is now excluded as `scope-superseded`. A rerun of both cases confirmed the exclusion. The full runtime report predates it and still shows the one failure. [Staging runtime](artifacts/test262-conformance-sm-staging-runtime/summary.json) · [Staging syntax](artifacts/test262-conformance-sm-staging-syntax/summary.json)

Before the follow-ups, the Release checks passed all 3,323 repository tests on .NET 10, with 3,164 ECMAScript tests and 159 compiler tests. The compiler project and tests were rebuilt with output and intermediate files under `artifacts/` because the local sandbox denied writes to the default compiler test directories. The ECMAScript expression test helper now uses the host entry point, which clears script call frames after exceptions and prevents order-dependent stack trace failures in the test suite. The finalization regression now roots its targets until the checkpoint where it explicitly triggers collection.

## Reproduce verification

Use the [runner setup](Mellow.EcmaScript.Test262/README.md#reproduce) for the pinned checkout and Python dependencies. If Git reports dubious ownership of `artifacts/test262`, set `GIT_CONFIG_COUNT=1`, `GIT_CONFIG_KEY_0=safe.directory` and `GIT_CONFIG_VALUE_0` to the checkout path for the session rather than changing the global configuration. The commands below mirror the release gates. Use a fresh report directory for each run. For focused diagnostics, add `--select`, for example `--select '^test/built-ins/RegExp/'`.

```powershell
dotnet test Mellow.Compilers.sln -c Release
dotnet build Mellow.EcmaScript.Test262 -c Release
$worker = 'Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll'
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-conformance-syntax --jobs 4 --timeout 90 --constructor-syntax
python Mellow.EcmaScript.Test262/run.py --suite artifacts/test262 --worker $worker --output artifacts/test262-conformance-runtime --jobs 4 --timeout 250 --standards-runtime
```

## Keep this handover current

Update this file in the same change as each conformance milestone. Check off an item after verification and link the relevant clauses, regression tests, and reports or CI run. Record new deviations, changed exclusions, and blocked checks with their current evidence and next action. Keep the baseline for comparison and add newer results alongside it until they become the release baseline. Reports under `artifacts/` are local and ignored by Git, so link to hosted evidence when available.
