# Mellow.EcmaScript.Tests

xUnit tests for [Mellow.EcmaScript](../Mellow.EcmaScript/README.md). Because the script grammar is built with [Mellow.Compilers](../Mellow.Compilers/README.md), these tests also cover the parser library end to end.

| File | Covers |
|---|---|
| `ExpressionTests.cs` | Operators and precedence, number conversion and formatting (division by zero, overflow, a non-English host culture), `==` and `===`, compound and logical assignment |
| `NullishTests.cs` | `??`, `??=` and optional chaining (`?.`): short-circuiting, `this` in optional calls, brackets ending a chain, mixing with `&&`/`||`, and the errors for reading properties of `null` and `undefined` |
| `StatementTests.cs` | Blocks, variables, `if`/`else` (including dangling `else`), loops, function declarations, keyword-like names (`variable`, `returnValue`), syntax errors, a long program |
| `ControlFlowTests.cs` | `break`/`continue` (including labels), `switch` (fall-through, `default` placement, strict matching) and `do`/`while` |
| `FunctionTests.cs` | The recursion limit (including on a small-stack thread), hoisting, closures in loops, `this`, rest parameters and `args` (destructured and default parameters are in `DestructuringTests.cs`) |
| `LiteralTests.cs` | Array and object literals, and string and character escapes |
| `TemplateTests.cs` | Template literals: substitutions, multi-line text and line endings, escapes, `$` and braces, nesting, line continuations, syntax errors; tagged templates (arguments, `raw`, evaluation order, `this`), `String.raw` and `String` |
| `SpreadTests.cs` | Spread in lists, calls and object literals: what can be spread, shallow copies, evaluation order, the `TypeError` for non-iterables, and literals in error messages |
| `OperatorTests.cs` | `**` and `**=` (associativity, `-2 ** 2` rejected), `>>>` and `>>>=`, `++` and `--` (prefix, postfix, conversions, targets evaluated once, `a+++b`), `typeof`, `void`, `delete` (including through optional chains), `in`, the comma operator, and keywords as property names |
| `DeclarationTests.cs` | `var` with several declarators (names and patterns), and `for` loops with any part left out |
| `ScopeTests.cs` | `let` and `const`: block scope, the temporal dead zone, assigning to a constant by every operator, redeclaration, a fresh binding per iteration of `for (let ...)` (closures, labels, `continue`), and scope in `switch` |
| `IterationTests.cs` | `for…of` over lists, strings (by code point), Maps and Sets, with declarations, existing targets and patterns, live lists, jumps and labels; `for…in` over objects, lists, strings and non-objects, with keys deleted or added during the loop; and the iterator protocol as spread, destructuring and the Map and Set constructors use it |
| `ArrowFunctionTests.cs` | Arrow functions: every parameter and body form, `() => {}` as an empty block, closures, and taking `this`, `args` and `super` from the surrounding code; not being constructors |
| `ClassTests.cs` | `new` with constructor functions and built-ins (and how it binds: `new a.B()`, `new Foo`, `new (f())()`); classes: constructors, methods, computed and keyword names, fields, static members, getters and setters, `extends` and `super` (including the errors for misusing them), extending `Error`, class expressions, the temporal dead zone; `instanceof`; `toString` in conversions; how functions and classes print; the README's examples |
| `ObjectLiteralTests.cs` | Shorthand properties, methods, computed keys and getters and setters in object literals, and getters being read by `Object.values`, spread, destructuring, JSON, `for…in` and `Map` |
| `GeneratorTests.cs` | Generators: `next`, `return` and `throw` (including `finally` blocks and the generator already running), `yield*` with generators and other iterables, generators as iterables (closed when a loop stops early), `yield` in every kind of statement and expression, generator methods, misuse, and the README's examples |
| `AsyncTests.cs` | Promises (`then`/`catch`/`finally`, thenables, chaining cycles, the combinators), async functions, methods and arrows, `await` in loops and expressions, interleaving, job order compared with JavaScript's, top-level `await`, unhandled rejections, timers (off by default, then with `EventLoop.UseTimers`), running jobs from the host, and the README's examples |
| `SymbolTests.cs` | Symbols: uniqueness, the registry, symbol keys and what lists them, conversions; `Symbol.iterator` for script-defined iterables and iterators (closing them when a loop stops early, and misbehaving ones), and the iterators of built-in iterables |
| `MoreBuiltinTests.cs` | The built-ins added by the audit against JavaScript: list, string and number methods (`at`, `flat`, `toSorted`, `codePointAt`, `toPrecision` and so on), `Array`, the rest of `Math`, Set algebra, `groupBy`, freezing and sealing, property descriptors, `Object.is` and prototypes |
| `ModuleTests.cs` | Modules: every form of `import` and `export`, live and read-only bindings, running each module once, re-exports, top-level `await` in a module, cycles, the errors, the host's `ModuleLoader`, and the README's example |
| `ReflectionTests.cs` | `Proxy` (each trap, function proxies, revoking) and `Reflect`; BigInt (arithmetic, comparisons, conversions and the errors for mixing); WeakMap and WeakSet; the README's examples |
| `DiagnosticsTests.cs` | Syntax errors with their line and column, tokens' positions, errors' stack traces (including after caught errors), and the numeric literals: exponents, hexadecimal, binary and octal, and separators |
| `SemicolonTests.cs` | JavaScript's syntax as written in files: programs without braces, semicolon insertion (line breaks, before `}`, after `do`/`while`) and where a line break isn't allowed, single-quoted strings, the `\x` and `\u{...}` escapes, named function and class expressions, and syntax errors' positions after an inserted `;`. Run through `Interpreter.Run`, as a host would |
| `PrototypeTests.cs` | `call`, `apply` and `bind`; extending built-in prototypes, with each program (even ones running at once) keeping its own; `Object.prototype`; callable `Number`, `Boolean` and `Object`; conversions through `valueOf`, `toString`, `Symbol.toPrimitive` and `Symbol.hasInstance`; `globalThis`; and `eval` and `Function(...)`, off and allowed |
| `DestructuringTests.cs` | Array and object patterns in declarations, assignments, parameters and catch clauses: holes, rest, nesting, defaults, iterables and primitives, errors; and default parameters |
| `BuiltinTests.cs` | Built-in list, string and number methods, and the `Math`, `Number` and `Object` globals |
| `RegexTests.cs` | Regular expressions: literals beside division, group numbering, flags and `lastIndex`, replacement patterns, `split`, the match timeout |
| `DateTests.cs` | Dates: UTC and local components, parsing, rollover in setters, arithmetic, formats checked against the host time zone, .NET conversion |
| `JsonTests.cs` | `JSON.parse` and `JSON.stringify`: formatting, replacers, revivers, cycles, .NET objects, Map and Set |
| `CollectionTests.cs` | `Map` and `Set`: methods, insertion order, key equality (`NaN`, `1` and `1.0`, objects by identity), constructors, printing, misuse |
| `ErrorTests.cs` | `throw`, `try`/`catch`/`finally` and their interaction with `return` and loops, `Error` and its subtypes, rethrown .NET exceptions |
| `CommentTests.cs` | Comments in every kind of position, commented-out code never running, look-alikes, the trailing newline a final line comment needs |
| `HostTests.cs` | Hosting: running a parsed program many times and on many threads at once, sharing variables with the host, `Evaluate` with a context, building values and listing the built-ins, and interop edge cases (wrong argument counts, `params`, `null` results, structs, every .NET primitive type in both directions) |
| `TimeZoneTests.cs` | Dates across daylight saving changes in New York and Sydney (skipped and repeated hours, 23- and 25-hour days, offsets and zone names), using `DateValue.UseTimeZone`, plus how that setting is scoped |
| `PrecedenceFuzzTests.cs` | 400 random expressions over the precedence levels from `? :` to literals, including `**` and `>>>`, printed with as few brackets as precedence allows, checked against evaluating their trees directly. Checked by making `-` right-associative, which it catches |
| `JsonFuzzTests.cs` | 300 random nested values (awkward strings, any finite double) round-tripped through `JSON.stringify` and `JSON.parse`, validated by .NET's JSON parser and checked for stable output; and 20,000 random doubles formatted and read back exactly. Checked by formatting with too few digits, which it catches |
| `MethodWrapperTests.cs` | Calling .NET methods from script values: overload selection, optional parameters, nulls, `void` methods, static methods, error cases |
| `ObjectWrapperTests.cs` | Wrapping .NET objects: property get/set with type conversion, read-only properties, hidden properties, overloaded indexers, method lookup |

## Running

```powershell
dotnet test Mellow.EcmaScript.Tests
```

For the pinned ECMAScript conformance baseline, see [Mellow.EcmaScript Test262](../Mellow.EcmaScript.Test262/README.md).

## Measuring coverage

Both test projects collect coverage with coverlet:

```powershell
dotnet test Mellow.Compilers.sln --collect:"XPlat Code Coverage" --results-directory coverage
```

This writes one `coverage.cobertura.xml` per test project. Mellow.Compilers is exercised by both, so merge the two reports before reading the library's figures. Note that their file paths are relative to different source folders (each report's `<source>`).

At the last measurement (December 2026), with the reports merged:

| Assembly | Lines | Branches |
|---|---|---|
| Mellow.Compilers | 94.4% | 88.2% |
| Mellow.EcmaScript | 94.6% | 87.6% |

What's left uncovered is mostly small `Equals` overloads, indexers on primitive values, and defensive fallbacks. Coverage only shows code was run, not that every combination of inputs is right; the fuzz tests help with that.

## Writing tests

Most language tests are rows in a table: a source string and the expected result as text. A syntax error shows as just `ERROR Not complete`, whatever its position, so the tables don't depend on where the parser stops; `DiagnosticsTests.cs` checks positions. Add a row to the table in the file for that feature:

```csharp
("{ var a = 1; a += 2; return a; }", "3"),
```

Each file has an `expressions` table (run through `Evaluate`, which parses an expression) and/or a `programs` table (run through `Run`, which parses a `{ ... }` program and shows what it returns). Both live in `ScriptRunner`, and both show values as the script would print them. An exception shows as `ERROR` followed by its message, so failures can be tested the same way:

```csharp
("{ break; }", "ERROR 'break' outside a loop"),
```

Use a `[Fact]` for anything a table can't express, such as checking a `ScriptException` reaches the host, or running with a particular time zone or culture.
