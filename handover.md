# Mellow.EcmaScript ECMAScript handover

## Where to resume

Start **Phase 2 — runtime foundations**. The target is ECMAScript 2026, ECMA-262 17th edition, for Script and Module code, with the corresponding ECMA-402 13th edition requirements for `Intl`. Preserve the existing embedding API while adding standards-mode execution. Keep Mellow.EcmaScript free of third-party libraries. Mellow.Compilers owns generic tokenization and parsing, and Mellow.EcmaScript supplies ECMAScript grammar and language semantics. [Test262 scope and runner](Mellow.EcmaScript.Test262/README.md) · [Mellow.Compilers](Mellow.Compilers/README.md)

The latest verified work includes the uncommitted root-based parser and grammar refactors. The checkpoint on `main` is `9ba840d` (`Checkpoint ECMAScript parser and interpreter source`). Carry the current worktree changes forward when resuming.

## Completed phases

| Phase | Evidence |
| --- | --- |
| **0 — Conformance baseline** | Test262 is pinned to `6eec1ac9ee144dafd8f344d73a21f36bfc9f6755`. The original baseline and audit rerun each classified 1,863 variants spanning 244 in-scope groups and 178 feature tags. The audit selected one different variant, and three shared variants timed out on rerun. Use the original report as the historical comparison and the audit report for the latest measurement. [Baseline](artifacts/test262-phase0/summary.json) · [Audit rerun](artifacts/test262-phase0-audit/summary.json) |
| **1 — Standards parser and early errors** | The full syntax gate classified 102,578 variants. All 83,946 in-scope variants passed, including 8,075 expected parse errors. The other 18,632 were staging or post-edition exclusions. The refactor passed 3,130 unit tests across Mellow.Compilers and Mellow.EcmaScript. A later audit reran the 233 native frontend tests successfully. [Syntax gate](artifacts/test262-shared-grammar/summary.json) · [Frontend tests](Mellow.EcmaScript.Tests/NativeSyntaxTests.cs) |

Use `Parser.Parse<ScriptRoot>`, `Parser.Parse<ModuleRoot>`, or `Parser.Parse<EvalRoot>` for syntax trees and source spans. `EcmaScriptParser` also provides these goals and a dynamic-function API that parses parameter and body fragments separately. Current execution enters through the existing interpreter and module loader. Phase 2 connects the standards syntax trees to execution. [Root grammars](Mellow.EcmaScript/EcmaRoots.cs) · [Parser API](Mellow.EcmaScript/EcmaScriptParser.cs) · [Interpreter](Mellow.EcmaScript/Interpreter.cs) · [Module loader](Mellow.EcmaScript/Modules.cs)

## Phase 2 — Runtime foundations

1. **Connect the standards Script tree to an evaluator.** Choose the execution representation and implement a small end-to-end slice with declarations, identifier lookup, assignment, calls, and abrupt completion. Add an explicit standards-mode execution path that accepts a parsed Script and a persistent realm.
2. **Implement environments and declaration instantiation.** Model global, declarative, object, and function environments. Implement lexical initialization and the temporal dead zone, global `var` and function bindings, closure capture, and reference resolution. Carry strictness from the parsed goal into execution. Start with the existing realm and context implementations. [Realm](Mellow.EcmaScript/Values/Realm.cs) · [Context](Mellow.EcmaScript/Context.cs)
3. **Unify call, construct, and eval behavior.** Implement call-site `this`, strict and sloppy receiver rules, mapped and unmapped `arguments`, parameter initialization order, and direct versus indirect eval. Feed caller context into direct eval and use the dynamic-function parse goal for constructors that accept source text.
4. **Centralize values, references, completions, and object operations.** Share coercion, property keys, descriptors, prototype lookup, property ordering, sparse array behavior, and proxy invariants across the evaluator and built-ins. Reuse the existing operations where they match the specification. [Object operations](Mellow.EcmaScript/Values/ObjectOperations.cs)

**Exit gate.** Run focused execution suites for global code, declarations, scope, functions, coercion, objects, arrays, reflection, and proxies. Check observable values, error types, and error phases. Keep the full syntax gate and the existing embedding tests green.

## Phase 3 — Execution protocols

- Share evaluation semantics between ordinary and resumable execution. Verify iterator closing on abrupt completion, async iteration, async-generator delegation, and promise job ordering with the correct realm.
- Separate module loading, linking, and evaluation. Implement live bindings, export resolution, namespace objects, cycle handling, cached failures, and top-level `await`. Surface resolution failures to Test262 as their own phase.
- Revisit the runtime harness exclusions as their dependencies land. In particular, wire explicit realm creation, same-realm Script evaluation, and module resolution before reopening the corresponding tests.

**Exit gate.** Run iterator, generator, async, Promise, and module execution tests, including cycles and abrupt completion. [Module loader](Mellow.EcmaScript/Modules.cs) · [Test262 runner issues](Mellow.EcmaScript.Test262/README.md#open-runner-issues)

## Phase 4 — Standard libraries

- Use `inventory.json` to audit intrinsics, constructors, methods, and property descriptors against the pinned edition. The current baseline provides clause and feature mappings for this work.
- Treat RegExp execution, binary data and shared memory, and ECMA-402 as separate workstreams. Verify Unicode matching and flags, ArrayBuffer and typed array semantics, SharedArrayBuffer and Atomics, and locale negotiation and formatting behavior.
- Track host facilities separately. Node APIs, the DOM, timers, and `structuredClone` are host integrations. Document which optional Annex B behaviors the execution profile supports.

**Exit gate.** Complete the required ECMA-262 and ECMA-402 runtime groups and resolve required-clause gaps. Validate intrinsic behavior, descriptors, defaults, and boundary cases.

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

For Phase 2 execution checks, use `--select` to target the affected Test262 groups and route them through the standards evaluator as it lands. The existing runtime baseline continues to measure the compatibility interpreter. Keep the runner's expected error-type and error-phase checks when adding the standards path.
