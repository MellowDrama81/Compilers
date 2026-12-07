# Mellow.EcmaScript

A small JavaScript-like scripting language, built with [Mellow.Compilers](../Mellow.Compilers/README.md). It's both a usable language and the main example of how to define a grammar with that library. Every syntax node is a class with a `[Nonterminal]` constructor, and the same classes evaluate themselves at runtime.

## Running a script

Mellow.EcmaScript targets .NET 10 and references the in-repository Mellow.Compilers project. The [Test262 runner](../Mellow.EcmaScript.Test262/README.md) measures the native parser and interpreter against ECMAScript.

The embedded locale and text data use CLDR 48 and Unicode 17. See the [Unicode data license](Syntax/Unicode-LICENSE.txt). Named time-zone transitions use [IANA tzdb 2026b](https://www.iana.org/time-zones).

### Standards execution

Create one `EcmaScriptRuntime` per realm. Script executions on that instance share the global environment, intrinsics, and job queue. Pass source text or a `ScriptRoot` to `Execute`. Its result is the ECMAScript Script completion value. The runtime drains queued jobs after each execution. The [Mellow.EcmaScript.Cli](../Mellow.EcmaScript.Cli/README.md) console app runs `.js` files through this API.

```csharp
using Mellow.EcmaScript;
using Mellow.EcmaScript.Values;

var runtime = new EcmaScriptRuntime();
runtime.GlobalObject.DefineOwn(new StringValue("offset"), new IntegerValue(2));
runtime.Execute("let start = 40;");
IValue answer = runtime.Execute("start + offset;", "calculator.js");
```

Modules use a graph associated with the runtime. The source callback supplies text by resolved module ID and returns `null` for missing sources. The optional resolver receives the requested specifier and the referrer's source name or module ID. Once a load succeeds, the referrer reuses that module for the same specifier and import attributes, regardless of attribute order. Reuse a graph to retain its module instances and live export bindings. Graphs created by the same runtime share its Script globals and intrinsics.

```csharp
var graph = runtime.CreateModuleGraph(id => id switch
{
    "main" => "import { base } from 'numbers'; export const answer = await Promise.resolve(base + offset);",
    "numbers" => "export const base = start;",
    _ => null,
});

PromiseValue evaluation = graph.ExecuteModule("main");
if (evaluation.IsRejected)
    throw new ScriptException(evaluation.Result);
if (evaluation.IsFulfilled)
{
    ModuleNamespaceValue exports = graph.GetNamespace("main");
    IValue moduleAnswer = exports[new StringValue("answer")];
}
```

`ExecuteModule` links dependencies, starts evaluation, and drains the runtime's queued jobs, including continuations from top-level `await`. Parse and link errors are thrown to the host. Evaluation errors are returned as promise rejections. Evaluations awaiting work the host has yet to deliver can return a pending promise. Call `runtime.RunPendingJobs()` after that work becomes ready. Use `graph.ExecuteScript(source, sourceName)` when a Script needs dynamic `import()` through the graph. The source name is the Script's referrer for module resolution.

### Compatibility execution and migration

Existing callers can continue to use `Interpreter.Run`, `Interpreter.Evaluate`, `Context`, and `ModuleLoader`. To migrate a compatibility script with a top-level `return expression`, use a final expression statement in standards mode. Expose host values as properties on `runtime.GlobalObject` and use the graph callbacks to load modules. Each standards runtime has its own global object and job queue. Evaluate code serially within a runtime.

### Parsing source

Use `EcmaScriptParser.ParseScript`, `ParseModule`, `ParseEval`, or `ParseDynamicFunction` to parse ECMAScript 2026 source. Each method returns syntax trees with locations in the original input. Call `tree.SpanOf(node)` to obtain a node's UTF-16 offset and its line and column. The parsers use the first-party Mellow.Compilers grammar and Unicode 17.0 data. Test262 exercises this grammar through `--constructor-syntax`. `Interpreter.Run` uses the original execution grammar.

Mellow.Compilers runs the tokenizer and the constructor grammar. Mellow.EcmaScript supplies ECMAScript's lexical productions, terminal conditions, syntax classes, and early-error rules.

The root types also work directly through Mellow.Compilers.

```csharp
using Mellow.Compilers;
using Mellow.EcmaScript;

EcmaSyntaxTree tree = Parser.Parse<ScriptRoot>("const value = 42;").Tree;
EcmaSyntaxTree module = Parser.Parse<ModuleRoot>("export const answer = 42;").Tree;
EcmaSyntaxTree eval = Parser.Parse<EvalRoot>("value", new EvalParseOptions(StrictCaller: true)).Tree;
```

### Compatibility interpreter

Use the `Interpreter` class to run existing compatibility scripts:

```csharp
using Mellow.EcmaScript;
using Mellow.EcmaScript.Values;

IValue result = Interpreter.Run(@"{
    // Recursive factorial
    function fact(n) {
        if (n <= 1) return 1;
        return n * fact(n - 1);
    }
    return fact(5);
}");                                                    // IntegerValue 120

IValue sum = Interpreter.Evaluate("(1 + 2) * 3");      // IntegerValue 9

IValue same = Interpreter.Run("const x = 6\nreturn x * 7");   // IntegerValue 42: braces and semicolons are optional
```

A program can be written as in a JavaScript file, as statements one after another, or as a `{ ... }` block, which is the same thing with braces round it. Semicolons are optional, as in JavaScript (see [Semicolons and line breaks](#semicolons-and-line-breaks)).

`Run` returns the program's `return` value, or `undefined`. To give a script variables, or to read them afterwards, pass in a `Context`:

```csharp
Context context = new Context();
context.Add("limit", new IntegerValue(10));
Interpreter.Run("{ return limit * 2; }", context);     // IntegerValue 20
```

To keep a parsed program and run it several times, use `Interpreter.Parse` and call `Run(context)` on the result. Prefer it to `Parser.Parse<Block>`, which needs the braces, doesn't add the trailing newline a `//` comment on the last line needs (see [Comments](#comments)), and doesn't put in the semicolon before a `}` that JavaScript allows in some places.

Some things to know when hosting scripts:
- **A parsed program can be reused and shared.** The syntax tree holds no state from a run, so one `Block` can run many times, including on many threads at once, each with its own `Context`.
- **Only variables you add to the `Context` are shared.** After a run you can read them back (`context["result"]`). Variables the script declares with `var`, `let` or `const` belong to the program's block and aren't visible afterwards.
- **Scripts can be given their own time zone** with `DateValue.UseTimeZone` (see [Dates](#dates)).
- **Syntax errors say where they are.** Parsing throws a `ParseException` (from Mellow.Compilers) whose message gives the line and column: `Not complete: unexpected ')' at line 3, column 14`. Its `Line`, `Column` and `Index` say the same for a host to use.
- **Script errors have stack traces.** An error object's `stack` lists the calls in progress when it was created, with the line and column of each (see [Error objects](#error-objects)). When one reaches the host, `ScriptException.ScriptStackTrace` gives it.
- **Programs can import modules** if you give the context a `ModuleLoader`, which finds a module's source from its name: `new Context { Modules = new ModuleLoader(name => File.ReadAllText(name + ".js")) }`. See [Modules](#modules).
- **Each program has its own built-in prototypes**, so one that adds to `Array.prototype` doesn't change another (see [Prototypes and conversions](#prototypes-and-conversions)).
- **`eval` and `Function(...)` are off** unless you allow them with `Interpreter.AllowEval()`, which returns an `IDisposable`, since they let a script run code it builds.
- **A program's asynchronous work is finished by the time `Run` returns.** Promise callbacks, and the code after each `await`, run as jobs once the program's own code has finished, and a promise rejection that nothing handles fails the run. Timers (`setTimeout`, `setInterval`) are off unless you turn them on with `EventLoop.UseTimers()`, since they make `Run` wait in real time. If you call a script's async function from C# yourself, run its jobs with `EventLoop.RunPendingJobs()`. See [Promises and async functions](#promises-and-async-functions).

## Language

### Comments

```js
// A line comment runs to the end of the line.
var total = 0;   /* A block comment can sit inline, */
/* or span
   several lines. */
```

Comments, like whitespace, may appear between any two tokens. They can't appear inside a token, so `"http://x"` is just a string. Block comments don't nest: the first `*/` ends them.

A line comment includes the newline that ends it. Without that, the parser (which has no longest-match rule) could end the comment early and run the rest of the line as code: `// return 5` would become `return 5`. As a result, a line comment on the very last line of the input needs a newline after it. `Interpreter.Run`, `Parse` and `Evaluate` add one for you. `Parser.Parse` doesn't.

### Statements

| Statement | Syntax |
|---|---|
| Block | `{ statements }` (may be empty). Each block is a new scope |
| Expression | `expression;`, for example `a = 1;`, `f(x);` or `i++, j--;` |
| Variable declaration | `var name;`, `let name = value;` or `const name = value;`, or a destructuring pattern: `let [a, b] = list;`, `const {x, y} = point;` (see [Destructuring](#destructuring)). Several at once are separated by commas, `let a = 1, b, [c, d] = pair;`, and each is declared in turn, so later initialisers can use earlier names. A `const` needs a value for every name, and can't be assigned again (see [Scope and functions](#scope-and-functions)) |
| Return | `return value;` or `return;` |
| Function declaration | `function name(a, b) { ... }` (no `;` needed). Hoisted: it can be called anywhere in its block. Parameters can have defaults and be patterns, and the last can be a rest parameter: `function name(a, b = 1, {c}, ...rest) { ... }`. `function* name() { ... }` declares a [generator](#generators), and `async function name() { ... }` an [async function](#promises-and-async-functions) |
| Import / export | `import { a } from "m";`, `export const x = 1;` and the other forms (see [Modules](#modules)) |
| Class declaration | `class Name { ... }` or `class Name extends Parent { ... }` (no `;` needed). Like `let`, the name can't be used before the declaration has run (see [Classes](#classes)) |
| If | `if (condition) statement`, optionally followed by `else statement` |
| While | `while (condition) statement` |
| Do-while | `do statement while (condition);`. The body runs at least once, and `continue` skips to the condition check |
| For | `for (initialiser; condition; step) statement`. Any of the three parts can be left out: `for (;;)` loops until a `break` or `return` |
| For-of | `for (const item of items) statement`: once for each item of a list, string, Set or Map (see below) |
| For-in | `for (const key in obj) statement`: once for each key of an object, or index of a list or string (see below) |
| Break / continue | `break;` leaves the innermost loop or switch, and `continue;` skips to the next iteration of the innermost loop (in a `for`, the step still runs) |
| Labels | `label: statement`, with `break label;` and `continue label;` (see below) |
| Throw | `throw value;` (see [Exceptions](#exceptions)) |
| Try | `try { } catch (e) { }`, `try { } finally { }`, or `try { } catch (e) { } finally { }` |
| Switch | `switch (value) { case 1: ... break; case 2: case 3: ... default: ... }` (see below) |
| Empty | `;` |

- In `if (a) if (b) x; else y;` the `else` belongs to the inner `if`, as in C and JavaScript. The grammar enforces this with `IClosedBlock`/`IOpenBlock`, so the parse isn't ambiguous.
- A `for` loop's initialiser is a declaration (`let i = 0, n = list.length`) or any expression. Variables declared in it are scoped to the loop. Without a condition, the loop runs until a `break` or `return`.
- **With `let` or `const`, each iteration of a `for` loop gets its own copy of the loop variables**, as in JavaScript, so closures made in the body keep that iteration's values: `for (let i = 0; i < 3; i++) fs.push(function() { return i; })` gives functions returning 0, 1 and 2. The copy is made after the body and before the step, so changes made in the body carry over. With `var`, the iterations share one variable, so the same functions would all return 3.
- **`for…of`** steps through anything iterable: a list's elements, a string's characters (whole code points, so an emoji is one), a Set's values, or a Map's `[key, value]` pairs, so `for (const [key, value] of map)` works. A list is read live, as in JavaScript: items the body pushes are visited too. Anything else is a `TypeError`: `o is not iterable, so it can't be looped over with for…of`.
- **`for…in`** visits an object's keys, its own in the order they were added and then its prototype's, or a list's or string's indexes. Keys are always strings, so `for (const i in [7, 8])` gives `"0"` and `"1"`. A key deleted before its turn is skipped, one added during the loop isn't visited, and `null`, `undefined`, numbers, Maps and Sets have no keys, so the loop doesn't run.
- **The left side of `for…of` and `for…in`** is a declaration without a value (`const x`, `let [a, b]`, `var {name}`), which declares new names for each iteration, or an existing variable, property, element or pattern (`x`, `obj.last`, `[a, b]`), which is assigned each item. `of` is only a keyword here, so it can still be used as a name.
- Unlabelled `break` and `continue` affect the innermost loop. `break` also leaves a switch, while `continue` passes through it to the enclosing loop. Using either outside a loop throws `'break' outside a loop` (or `'continue'`). That includes inside a function called from a loop: a jump never crosses a function boundary.
- `return` exits all enclosing loops.

### Semicolons and line breaks

```js
let total = 0
for (const n of [1, 2, 3]) total += n
const doubled = [1, 2, 3]
  .map(n => n * 2)          // a line starting with . carries the statement on
return total
```

As in JavaScript, a `;` can be left out at the end of a statement:
- **At a line break, if the next line can't carry the statement on.** `a = b` followed by `(c)` on the next line is one statement, `a = b(c)`, as in JavaScript; and a line starting with `.`, an operator or `[` carries on the statement before it.
- **Before a `}`**, as in `{ return x }` or `if (done) return }`, and **at the end of the program**.
- **After `do ... while (...)`**, which never needs one.

Some places can't have a line break, as in JavaScript, so a line break there ends the statement:
- between `return`, `throw`, `break`, `continue` or `yield` and what follows, so `return` on a line of its own returns `undefined`;
- before a postfix `++` or `--`, so `a` then `++b` on the next line is two statements;
- before `=>`, and between `async` and the function after it.

How it works: a line break is a way to end a statement, but one that costs more than a `;` (see Mellow.Compilers' `Cost`), so the parser only reads it that way when nothing cheaper fits. A `}` that can't be parsed is handled by `Interpreter.Parse`, which puts a `;` before it and parses again. The grammar is a little more lenient than JavaScript: an expression statement may start with `function` or `class`.

### Labels

```js
outer: for (var i = 0; i < 3; i += 1) {
    for (var j = 0; j < 3; j += 1) {
        if (grid[i][j] == target) break outer;    // leaves both loops
        if (grid[i][j] == null) continue outer;   // next i
    }
}
```

- Any statement can have a label (`name:`), including blocks, `if`s and switches. Labels can be stacked: `a: b: while (...)`.
- `break label;` leaves the labelled statement, from any depth inside it.
- `continue label;` starts the next iteration of the labelled loop, from any depth inside it. The label must be on a loop.
- Jumps pass through inner loops and switches on the way out, and any `finally` blocks they leave still run.
- A label only applies inside its own statement. Jumping to a label that doesn't enclose the jump throws `'break x' doesn't match an enclosing label`, and so does a jump across a function boundary. `continue` aimed at a label that isn't on a loop throws `'continue x' must refer to a loop`.
- Labels have their own namespace, so a label can share a name with a variable.

### Switch

```js
switch (command) {
    case "start":
    case "run":           // several cases can share statements
        running = true;
        break;
    case "stop":
        running = false;  // no break: falls through to the next clause
    default:
        log.push(command);
}
```

Switches work as in JavaScript:
- The value is evaluated once.
- The `case` expressions, which can be any expressions, are evaluated in order until one equals it. As in JavaScript, cases compare strictly (`===`), so `case 1` matches `1.0` but not `"1"`.
- If no case matches, execution starts at `default`, which can appear anywhere in the list (at most one per switch).
- From the starting clause, execution falls through into later clauses until a `break`, which leaves the switch. A labelled `break` goes to its label, passing through the switch.
- `continue` and `return` pass through to the enclosing loop or function.
- The whole switch body is a single scope.

### Expressions

From loosest to tightest binding. Each level is an interface deriving from the one above it:

| Level (interface) | Operators | Associativity |
|---|---|---|
| `IExpression` | `,` (the comma operator) | left |
| `IResolvable` | `=` `+=` `-=` `*=` `/=` `%=` `**=` `&=` `\|=` `^=` `<<=` `>>=` `>>>=` `&&=` `\|\|=` `??=`, `? :`, [arrow functions](#arrow-functions) `x => ...`, and `yield`, `yield*` | right |
| `ILogicalUnion`, or `NullishCoalescing` beside it (both `IShortCircuit`) | `\|\|`, or `??` | left |
| `ILogicalIntersection` | `&&` | left |
| `IBitwiseUnion` | `\|` | left |
| `IBitwiseDifference` | `^` | left |
| `IBitwiseIntersection` | `&` | left |
| `IEquality` | `==` `!=` `===` `!==` | left |
| `IRelational` | `<` `>` `<=` `>=` `in` `instanceof` | left |
| `IShift` | `<<` `>>` `>>>` | left |
| `ISum` | `+` `-` | left |
| `IProduct` | `*` `/` `%` | left |
| `IExponent` | `**` | right |
| `IUnary` | prefix `-` `+` `!` `~` `typeof` `void` `delete` `await` | right |
| `IUpdate` | `++` `--`, prefix and postfix, and `new Foo` without arguments | |
| `IPostfix` | calls `f(a, b)`, member access `a.b`, indexing `a[i]`, their optional forms `f?.(a)`, `a?.b`, `a?.[i]`, tagged templates `` tag`text` ``, `new Foo(a, b)`, `super(a)` and `super.name` | left |
| `IFactor` | literals (including `[...]` and `{...}`), variables, `( expression )`, `function(a) { ... }`, `class { ... }` | |

This is the same order as JavaScript. Statements, conditions, brackets, indexes and `return` take an `IExpression`, so they can use the comma operator. Comma-separated lists (arguments, elements, properties, declarators and defaults) take an `IResolvable`, so their commas aren't read as the operator: `f(a, b)` passes two arguments, and `f((a, b))` passes one.

- `&&` and `||` short-circuit and, as in JavaScript, return one of their operands rather than a boolean. `a && b` gives `a` when it's falsy, otherwise `b`; `a || b` gives `a` when it's truthy, otherwise `b`. So `name || "default"` and `user && user.name` work as usual, and `!!(a || b)` gives a boolean.
- **`a ** b`** raises `a` to the power `b`, like `Math.pow`: integers stay integers unless the result overflows or the exponent is negative (`2 ** -1` is `0.5`). It's right-associative, so `2 ** 3 ** 2` is `2 ** 9`. As in JavaScript, its left side can't be a unary expression: `-2 ** 2` is a syntax error, so write `(-2) ** 2` or `-(2 ** 2)`.
- **`++` and `--`** add or subtract one from a variable, property or element. The prefix forms (`++i`) give the new value, and the postfix forms (`i++`) the old one. The value is converted to a number first, as `+x` would, so `s++` on `"5"` gives `5` and leaves `6`. The target's object and key are evaluated once, so `list[i++]++` moves `i` on by one; the same goes for compound assignments like `list[i++] += 1`.
- **The longest operator wins**, as in JavaScript: `a+++b` is `a++ + b`, and `a--b` is a syntax error rather than `a - -b`. Write `a - -b` with a space.
- **Bitwise operators** work on 32-bit integers, as in JavaScript: each operand is converted to a whole number and wrapped into the 32-bit range first, so `2 ** 32 | 0` is `0` and `2147483648 | 0` is `-2147483648`. Shift counts use their lowest five bits (`1 << 33` is `2`). **`a >>> b`** shifts right without the sign, giving a result that isn't negative: `-1 >>> 0` is `4294967295`.
- **`typeof x`** gives `"number"`, `"string"` (for characters too), `"boolean"`, `"undefined"`, `"function"`, `"symbol"`, `"bigint"` or `"object"`, which includes `null` and lists, as in JavaScript. A name that isn't declared gives `"undefined"` rather than the `ReferenceError` reading it would.
- **`void x`** evaluates `x` and gives `undefined`.
- **`delete obj.name`** and **`delete obj[key]`** remove a property and give `true`. A list element becomes `undefined` and the list keeps its length, as JavaScript leaves a hole. Other values have no properties that can be removed, so `delete list.length` gives `false`. `delete name` leaves a variable alone and gives `false`, and deleting from `null` or `undefined` is a TypeError. Through an optional chain, `delete a?.b` gives `true` and removes nothing when `a` is `null` or `undefined`.
- **`key in obj`** tells whether `obj` has the property, its own or its prototype's (`"push" in []` is true), even when its value is `undefined`. For a list or typed array, it tells whether the index is in range. Using `in` on a number, string, boolean, `null` or `undefined` is a TypeError, as in JavaScript.
- **`value instanceof Type`** tells whether `Type.prototype` is on `value`'s prototype chain, for a class or constructor function, so an instance of a subclass is an instance of its parent too. For the built-in constructors, such as `Map`, `Set`, `Date`, `RegExp`, `Promise`, `Uint8Array`, `Error` and its subtypes, it tells whether the value is one of their kind (`TypeError("x") instanceof Error` is true). Other built-in functions give `false`, and anything that isn't a function on the right is a TypeError.
- **The comma operator**, `a, b`, evaluates both, left first, and gives `b`. It's mostly useful in `for` loops: `for (var i = 0, j = n; i < j; i++, j--)`.
- **`a ?? b`** gives `a` unless it's `null` or `undefined`, in which case it evaluates and gives `b`. Unlike `||`, it keeps other falsy values: `0 ?? 5` is `0`. As in JavaScript, it can't be mixed with `&&` or `||` without brackets: `a || b ?? c` is a syntax error, but `(a || b) ?? c` is fine. Its operands bind like those of `|`, so `x ?? 1 + 2` is `x ?? (1 + 2)`.
- **Optional chaining:** `a?.b`, `a?.[i]` and `f?.(x)` give `undefined` when `a` (or `f`) is `null` or `undefined`, instead of an error. They skip the rest of the chain too, so `user?.address.street.trim()` is `undefined` when `user` is null, and the keys and arguments in the skipped part aren't evaluated. Brackets end the chain: `(user?.address).street` is an error when `user` is null. Calling something other than a function, null or undefined is still an error, and an optional chain can't be assigned to. A `?` followed by a number is still the conditional operator: `x?.5:1` is `x ? .5 : 1`.
- **Reading or setting a property of `null` or `undefined`** throws a `TypeError` worded as in JavaScript: `Cannot read properties of null (reading 'name')`.
- **`this`:** calling a property, whether as `obj.f()`, `obj["f"]()` or `obj?.f()`, passes the object as `this`. Calling a function any other way (`f()`) leaves `this` as `undefined`, as in JavaScript's strict mode, and so does the top level of a program. An arrow function has no `this` of its own: it uses the `this` of the code it was written in.
- `a &&= b` evaluates and assigns `b` only when `a` is truthy, `a ||= b` only when `a` is falsy, and `a ??= b` only when `a` is `null` or `undefined`. `b` is assigned as it is, not converted to a boolean, so `count ||= 10` gives `10`.
- **Integers and numbers:** integer with integer gives an integer, and a number on either side gives a number (`1 + 1.5` is `2.5`). Results match JavaScript's, which has a single number type:
  - **dividing integers** gives an integer when the result is exact (`6 / 2` is `3`), and a number otherwise (`7 / 2` is `3.5`);
  - **integers are exact up to 2⁵³**, as JavaScript's numbers are: a result beyond `Number.MAX_SAFE_INTEGER` (2⁵³ − 1) is a number, rounded as JavaScript would round it, so `2 ** 53 + 1` is `9007199254740992`. Integer literals beyond 2⁵³ are numbers too;
  - **`-0`** exists, as in JavaScript: `-0`, `0 * -1`, `-1 % 1` and `Math.round(-0.4)` give it. It equals `0` (`Object.is` tells them apart), prints as `-0`, and turns into text as `"0"`.
- **Dividing by zero** gives `Infinity`, `-Infinity` or `NaN`, as in JavaScript, rather than an error. So does `%` by zero, which gives `NaN`. `%` works on numbers too (`5.5 % 2` is `1.5`).
- **Operands are converted as in JavaScript:**
  - text is read as a number: `"5" - 1` is `4`, `"" - 1` is `-1`, and `"a" - 1` is `NaN`;
  - `true`/`false` are 1/0 and `null` is 0;
  - `undefined` is `NaN`, and an object is first converted to a primitive, as below: `+[]` is `0`, `+[7]` is `7`, and `+{}` is `NaN`.

  Arithmetic and bitwise operators never throw because of an operand's type, except for mixing a BigInt with a number. Bitwise operators truncate numbers to whole numbers (`7.9 | 0` is `7`).
- **`+`** first converts any object to a primitive, as JavaScript does (see [Prototypes and conversions](#prototypes-and-conversions)): a list becomes its items joined with commas, a plain object `"[object Object]"`, a date its text, and an object with `valueOf` or `Symbol.toPrimitive` whatever that gives. Then it concatenates if either side is text, and adds otherwise. So `"x" + [1, 2]` is `"x1,2"` and `[] + []` is `""`.
- **Numbers print as JavaScript prints them**, whatever the host's culture: `2.5`, `Infinity`, `NaN`, `1e+21`, `0.30000000000000004`. Number literals are also read the same way in every culture.
- **Equality works as in JavaScript.** `===` and `!==` are strict: no conversion, so `1 === "1"` is false, while `1 === 1.0` is true because integers and numbers are one kind.

  `==` and `!=` convert first, using JavaScript's rules:
  - `1 == "1"` is true: text compares with a number as a number;
  - `null == undefined` is true, but neither equals anything else;
  - `true == 1` is true: booleans compare as 1/0;
  - `[1, 2] == "1,2"` is true: an object compared with text or a number is first converted to a primitive, as for `+`.

  `NaN` equals nothing, not even itself. Objects, lists, functions and dates are only equal to themselves, so compare dates with `getTime()`. A character compares as a one-letter string, in equality and in `<` and `>` (`"abc"[0] === "a"`, `'a' < "b"`).
- `<`, `>`, `<=` and `>=` work on numbers, strings (ordinal) and characters.
- Truthiness: `false`, `0`, `NaN`, `""`, `null` and `undefined` are falsy. Everything else is truthy.
- The runtime rules live in [Operators/Operations.cs](Operators/Operations.cs).

### Literals

| Literal | Example | Value type |
|---|---|---|
| Integer | `42`, `1_000_000`, hexadecimal `0xFF`, binary `0b1010`, octal `0o17` | `IntegerValue` (up to ±2⁵³) |
| Number | `2.5`, `.5`, `1e3`, `6.02e+23`, `1E-7` | `NumberValue` (double) |
| BigInt | `123n`, `1_000n` (see [BigInt](#bigint)) | `BigIntValue` |
| String | `"hello"`, `"say \"hi\"\n"` | `StringValue` |
| String (single quotes) | `'hello'`, `'it\'s'`: the same as double quotes | `StringValue` |
| Template | `` `Hello, ${name}!` `` (see [Template literals](#template-literals)) | `StringValue` |
| Boolean | `true`, `false` | `BooleanValue` |
| Null / undefined | `null`, `undefined` | `NullValue`, `UndefinedValue` |
| Array | `[1, "two", x + 3]`, `[]` | `ListValue` |
| Object | `{ name: "Ann", "full name": x, 1: true, [key]: v, age, greet() { ... }, get size() { ... } }`, `{}` | `ObjectValue` |
| Regular expression | `/ab+c/gi` (see [Regular expressions](#regular-expressions)) | `RegexValue` |

Number literals can group digits with single underscores, as in JavaScript (`1_000`, `0xFF_FF`). An integer literal beyond 2⁵³ is a number.

Strings and templates support the escapes `\n`, `\r`, `\t`, `\b`, `\f`, `\v`, `\0`, `\xHH`, `\uXXXX` and `\u{X...}` (any code point, such as `\u{1F600}`). A backslash before any other character stands for that character, so `\"`, `\'` and `\\` give a quote, an apostrophe and a backslash. A backslash at the end of a line continues the literal on the next line, without a line break, as in JavaScript.

Array and object literals:
- Accept a trailing comma: `[1, 2,]`.
- Take object keys as a name, a string, an integer, or a computed key in brackets, `{[prefix + "id"]: 1}`, evaluated in order with the values. Keywords can be names here, as in JavaScript: `{ if: 1, default: 2 }`.
- Have the JavaScript shorthands: `{name, age}` is short for `{name: name, age: age}`; `{greet(x) { ... }}` defines a method (like `greet: function(x) { ... }`, but it can use `super` and can't be called with `new`); and `{get size() { ... }, set size(v) { ... }}` define a getter and setter (see [Getters and setters](#getters-and-setters)).
- Name the anonymous functions they hold after their keys: `{f: () => 1}.f.name` is `"f"`.
- Create a new value each time they're evaluated. Objects inherit from `Object.prototype` (see [Prototypes and conversions](#prototypes-and-conversions)).
- Read and write elements with `a[i]`, `o.name` and `o["name"]`. Writing past the end of an array grows it (filling the gap with `null`), and `a.length = n` truncates or extends it. A property can hold `undefined` like any other value; `delete` removes it.
- Can hold functions, and `this` refers to the object when a function is called as `o.method()`.

As in JavaScript, a statement that starts with `{` is a block: write `return {};`, `var o = {};` or `({ a: 1 }).a;` when you mean an object.

### Template literals

```js
var user = {name: "Ann", tags: ["a", "b"]};
`${user.name} has ${user.tags.length} tags`;   // "Ann has 2 tags"
`Total: $${(19.5 * 2)}`;                       // "Total: $39"
`first line
second line`;                                  // the line break is part of the text
```

Template literals work as in JavaScript:
- **Substitutions:** each `${expression}` is evaluated in order and converted to text as `String(x)` converts it, as in JavaScript: `${[1, 2]}` gives `1,2`.
- **Text** can span lines, and keeps its spaces, quotes and comment markers as they are. Line breaks become `\n` whatever the source file uses.
- **`$`** is text unless it's followed by `{`: `` `$5` `` is `$5`. Write `` \` ``, `\${` or `\\` for a literal backtick, `${` or backslash.
- **Nesting:** substitutions can contain anything, including braces, strings with `}` in them, and other templates (`` `a ${ok ? `yes` : `no`}` ``).
- **Tagged templates:** `` tag`a ${x} b ${y}` `` calls `tag(strings, x, y)`, where `strings` is the list of text pieces (`["a ", " b ", ""]`, always one more than there are substitutions) with escapes resolved, and `strings.raw` lists them as written. The tag can return anything. As for calls, `` obj.tag`...` `` passes `obj` as `this`, and the tag is evaluated before the substitutions.

  ```js
  function html(strings, value) {
      return strings[0] + String(value).replace("<", "&lt;") + strings[1];
  }
  html`<p>${"<b>"}</p>`;              // "<p>&lt;b></p>"
  String.raw`C:\temp\new ${"file"}`;  // "C:\temp\new file": the backslashes are kept
  ```

  A tag that takes any number of substitutions uses a rest parameter: `function tag(strings, ...values) { ... }`. Unlike JavaScript, each call gets new `strings` lists rather than one frozen list per template.

### Spread

```js
var a = [1, 2];
[...a, 3, ...a];                     // [1, 2, 3, 1, 2]
Math.max(...a);                      // 2
var defaults = {color: "red", size: 1};
({...defaults, size: 3});            // {color: "red", size: 3}
```

`...` spreads a value in place, as in JavaScript:
- **In a list or a call's arguments**, it inserts the items of anything iterable, as `for…of` sees them: the items of a list, the characters of a string (as one-character strings, by whole code point), the values of a Set, or the `[key, value]` pairs of a Map. Spreading anything else is a `TypeError`: `5 is not iterable, so it can't be spread`.
- **In an object literal**, it copies the own enumerable properties of an object or error (reading any getters), or the elements of a list or string under their indexes (`{...[7, 8]}` is `{0: 7, 1: 8}`). Anything else, including `null`, `undefined`, Maps and Sets, copies nothing. A later property with the same key replaces an earlier one, so `{...defaults, ...options}` lets `options` win.
- Items are evaluated left to right, and the copy is shallow: `[...a]` is a new list, but objects inside it are shared.
- Combined with a rest parameter, `function f(...args) { return g(...args); }` passes its arguments on.

### Destructuring

```js
var [first, , third = 0, ...others] = [1, 2, undefined, 4, 5];
// first is 1, third is 0 (the default), others is [4, 5]

var {name, age: years = 0, ...extra} = {name: "Ann", city: "Perth"};
// name is "Ann", years is 0, extra is {city: "Perth"}

[a, b] = [b, a];                         // swaps a and b
function area({width, height = width}) { return width * height; }
try { risky(); } catch ({message}) { log.push(message); }
```

Destructuring works as in JavaScript, in `var`, `let` and `const` declarations, assignments, `for…of` and `for…in` loops, function parameters and catch clauses:
- **Array patterns** take a list's elements in order, or the items of a string, Set or Map, as for [spread](#spread). Items are taken one at a time, and only as many as the pattern needs. Missing items are `undefined`. Leave a gap to skip one (`[, b]`), and end with `...rest` for the remaining items as a list.
- **Object patterns** take properties by name: `{a}` is short for `{a: a}`, and `{a: x}` puts property `a` in `x`. Keys can be names, strings or integers. `...rest` collects the own properties that weren't named into a new object. Any value but `null` and `undefined` can be destructured, so `var {length} = "abc"` works.
- **Defaults** (`= value`) are used when the value is `undefined`, and are only evaluated then.
- **Patterns nest:** `var {a: [x, {y}]} = ...`.
- **In declarations**, a pattern needs a value (`var [a];` is a syntax error), and declares every name in it.
- **In assignments**, the targets can be variables, properties or elements: `[obj.x, list[0]] = pair`. The right side is evaluated first, so `[a, b] = [b, a]` swaps. Unlike JavaScript, an object pattern at the start of a statement needs no brackets: `{a, b} = obj;` works.
- **Errors:** destructuring something that isn't iterable as an array is a `TypeError` (`5 is not iterable, so it can't be destructured`), and so is destructuring `null` or `undefined` as an object (`Cannot destructure null`).

### Arrow functions

```js
var double = x => x * 2;
var add = (a, b) => a + b;
var greet = ({name}, greeting = "Hi") => { return greeting + ", " + name; };
[3, 1, 2].sort((a, b) => a - b);         // [1, 2, 3]
var make = () => ({ id: 1 });            // brackets to return an object literal
```

- The parameters are as for `function`: defaults, patterns and a rest parameter. A single plain name needs no brackets.
- The body is a block, or an expression whose value is returned. `() => {}` is an empty block, as in JavaScript, so an object literal needs brackets.
- **An arrow function has no `this`, `arguments`, `super` or `new.target` of its own.** It uses those of the code it was written in, so a callback inside a method still sees the method's `this`: `this.items.map(item => this.format(item))`. Calling it as a method doesn't change that.
- It can't be called with `new`, and has no `prototype`.

### Classes

```js
class Shape {
    sides = 0;                                     // a field, set on each new object
    static count = 0;                              // a static field, on the class
    constructor(name) { this.name = name; Shape.count++; }
    describe() { return this.name + " with " + this.sides + " sides"; }
    get isPolygon() { return this.sides >= 3; }
    static create(name) { return new Shape(name); }
}

class Square extends Shape {
    sides = 4;
    constructor(size) { super("square"); this.size = size; }
    get area() { return this.size ** 2; }
    describe() { return super.describe() + ", area " + this.area; }
}

var s = new Square(3);
s.describe();                 // "square with 4 sides, area 9"
s instanceof Shape;           // true
s;                            // Square {sides: 4, name: "square", size: 3}
```

Classes work as in JavaScript:
- **`new Name(...)`** makes an object whose prototype is the class's `prototype`, sets the instance fields on it in order, then runs `constructor`. If the constructor returns an object, that's the result instead. A class can only be called with `new`.
- **Methods, getters and setters** go on the prototype, where every instance shares them. They aren't enumerable, so `Object.keys`, `for…in`, spread and `JSON.stringify` only see an instance's own properties. Their names can be strings, integers, keywords or computed (`[key]() { ... }`).
- **Fields** (`name = value` or `name`, with a `;` or a line break after) are evaluated for each new object, with `this` as that object, so `handler = () => this.run()` keeps its `this`.
- **`static`** members belong to the class itself. Static fields are evaluated once the class is defined, with `this` as the class.
- **`extends`** takes any expression up to a call or member access: `class B extends A`, `class C extends mixin(A)`. The subclass's prototype inherits from the parent's, and the subclass inherits the parent's static members.
- **`super(...)`**, in a subclass's constructor, has the parent create the object, which then becomes `this`. Using `this` before it, calling it twice, or returning without calling it is a `ReferenceError`. A subclass with no constructor passes its arguments straight to the parent's. The subclass's fields are set when `super(...)` returns.
- **`super.name`** in a method reads the parent's member, with the same `this`: `super.describe()`. In a static method it reads the parent class's static member.
- **The class's name** is in scope inside it, read-only, so methods can refer to the class even if the variable holding it changes. A class declaration is scoped to its block, and, like `let`, can't be used before it has run.
- **Class expressions:** `const Point = class { ... }` takes its name from the variable, and a named one, `class Point { ... }` as a value, has its own name in scope inside it only. At the start of a statement, `class Name { ... }` is a declaration.
- **A class can extend a constructor function**, or `Error` and its subtypes (see [Error objects](#error-objects)). Other built-ins, such as `Map`, can't be extended.
- **Constructor functions** work with `new` as in JavaScript too: `function Point(x) { this.x = x; }`, with methods added to `Point.prototype`.
- **`new` binds as in JavaScript:** `new Foo(1).bar()` calls `bar` on the new object, and `new a.b.Foo()` and `new Foo` (no argument list) work. To use a call's result as the constructor, add brackets: `new (factory())()`. The built-ins `Map`, `Set`, `Date`, `RegExp` and the error constructors work with or without `new`; using `new` on anything that isn't a function, or on an arrow function or method, is a `TypeError`.
- **`new.target`**, in a function or class body, is the constructor `new` was used with, or `undefined` in an ordinary call. In a parent's constructor it's the subclass being made, so a base class can tell what it's building, or refuse to be made directly.

#### Private members and static blocks

```js
class Counter {
    #count = 0;                                     // a private field
    static #made = 0;                               // a private static field
    static { Counter.#made = 0; }                   // a static block, run once the class is defined
    constructor() { Counter.#made++; }
    #check(n) { if (n < 0) throw RangeError("negative"); }   // a private method
    add(n) { this.#check(n); this.#count += n; return this; }
    get value() { return this.#count; }
    static isCounter(x) { return #count in x; }     // a brand check
}
new Counter().add(2).value;                         // 2
```

- **Private fields, methods, getters and setters** have names starting with `#`, and can be static. They're only visible inside the class's body, by `this.#x` or `other.#x` (and `other?.#x`), and don't show up as properties: `Object.keys`, `for…in`, spread, `JSON.stringify`, proxies and `Reflect` don't see them.
- **Each evaluation of a class has its own private names**, so two classes with a `#x` (or one class expression evaluated twice) never see each other's. Reading or writing a private member of an object whose class didn't declare it is a `TypeError` (`Cannot read private member #x from an object whose class did not declare it`), as is assigning to a private method or initialising a field twice.
- **`#x in obj`** tells whether `obj` has the private member, without the `TypeError`.
- **A private name must be declared in an enclosing class**, and only once (a getter and setter pair excepted). Unlike JavaScript, which reports a missing one when the code is parsed, it's a `SyntaxError` when the code using it runs.
- **`static { ... }`** blocks run in order with the static fields, with `this` as the class. They have their own scope, and can use the class's private names; `return` isn't allowed in one.

#### Getters and setters

```js
var temperature = {
    celsius: 20,
    get fahrenheit() { return this.celsius * 9 / 5 + 32; },
    set fahrenheit(f) { this.celsius = (f - 32) * 5 / 9; },
};
temperature.fahrenheit = 212;
temperature.celsius;                     // 100
```

- `get name() { ... }` runs when the property is read, and `set name(value) { ... }` when it's assigned, with the object as `this`. They work in object literals and classes, and are found through the prototype chain, so an instance uses its class's.
- Assigning to a property that has a getter but no setter is a `TypeError`. Reading one that has only a setter gives `undefined`.
- An object literal's getters and setters are enumerable, as in JavaScript: `Object.values`, spread and `JSON.stringify` read them. Printed, they show as `[Getter]`, `[Setter]` or `[Getter/Setter]`.
- `delete` removes a getter or setter like any property.

### Generators

```js
function* range(start, end, step = 1) {
    for (let i = start; i < end; i += step) yield i;
}
[...range(0, 10, 3)];                    // [0, 3, 6, 9]

function* naturals() { let n = 0; while (true) yield n++; }
const [a, b, c] = naturals();            // 0, 1, 2: only as many as needed

function* conversation() {
    const name = yield "What's your name?";
    yield `Hello, ${name}!`;
}
const talk = conversation();
talk.next().value;                       // "What's your name?"
talk.next("Ann").value;                  // "Hello, Ann!"
```

Generators work as in JavaScript:
- **Calling a generator function** (`function* f() { ... }`, `function*() { ... }`, or a method `*name() { ... }` in a class or object literal) binds its parameters but runs none of its body. It gives a generator, whose `next()` runs the body up to the next `yield` and gives `{value, done: false}`, or `{value, done: true}` once the body returns. After that, `next()` gives `{value: undefined, done: true}`.
- **`yield value`** gives `value` to the caller of `next`, and the paused `yield` then gives whatever the next call passes: `next(x)` makes it `x`. A bare `yield` yields `undefined`.
- **`yield* iterable`** yields every item of a list, string, Set, Map or another generator in turn. With a generator, what's passed to `next`, `throw` and `return` reaches it, and `yield*` gives its return value.
- **`return(value)`** finishes the generator as if the paused `yield` were `return value`, running its `finally` blocks (a `catch` doesn't see it). **`throw(error)`** throws `error` at the paused `yield`, where the body can catch it. Calling `next` from inside the generator's own body is a `TypeError`.
- **Generators are iterable**, so `for…of`, spread, array destructuring, `Map`, `Set` and `Promise.all` step through them. A loop that stops early, by `break`, `return` or an exception, or destructuring that needs no more items, calls `return()`, so the generator's `finally` blocks run.
- A generator function can't be called with `new`, and `yield` only works directly in its body, not in a function nested in it.
- **Generators have the iterator helpers**, as every built-in iterator does (see [Symbols and iterators](#symbols-and-iterators)): `naturals().filter(n => n % 2).take(3).toArray()` is `[1, 3, 5]`.

### Promises and async functions

```js
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

async function load(id) {
    const user = await fetchUser(id);            // pauses until the promise settles
    if (!user) throw Error("no user " + id);     // rejects the promise load() gave
    return user.name;
}

try {
    const names = await Promise.all([1, 2].map(load));   // top-level await
} catch (e) {
    // the first rejection
}
```

Promises, `async` and `await` work as in JavaScript:
- **`new Promise((resolve, reject) => ...)`** runs the function straight away; the promise settles when it calls `resolve(value)` or `reject(reason)`, or throws. Only the first call counts, and resolving with another promise (or an object with a `then` method) makes it follow that one. `Promise.resolve(value)` and `Promise.reject(reason)` make settled ones.
- **`then(onFulfilled, onRejected)`**, **`catch(onRejected)`** and **`finally(callback)`** give a new promise for what the callback returns or throws. Callbacks never run straight away: they run as jobs after the current code, in the order they were scheduled.
- **`Promise.all`**, **`allSettled`**, **`race`** and **`any`** take anything iterable, and treat values that aren't promises as fulfilled ones. `any` rejects with an `AggregateError` whose `errors` lists every reason. **`Promise.withResolvers()`** gives `{promise, resolve, reject}`, for settling a promise from outside its executor.
- **An async function** (`async function f() { ... }`, `async (x) => ...`, `async x => ...`, or a method `async name() { ... }`) runs straight away, up to its first `await`, and gives a promise for what it returns, or for what it throws. Falling off the end resolves the promise with `undefined`, as an ordinary function returns `undefined`. Its parameters are bound when it's called; if that fails, the promise is rejected rather than the call throwing.
- **`await value`** pauses until the promise settles, then gives its value or throws its reason, which `try`/`catch` can catch. A value that isn't a promise is treated as a fulfilled one. Other code, such as other async functions, runs while it waits. A value read before the `await` isn't read again afterwards, so `total += await next()` reads `total` before pausing, as in JavaScript.
- **`await` at the top level** of a program makes the whole program wait: `Run` returns once it has finished, with its `return` value, or throws if it threw. Waiting for a promise that never settles is an error rather than a hang.
- **Jobs run before `Run` returns.** Once the program's code has finished, its jobs run until there are none left, then any timers (see below). So `Run` gives a promise in its final state, and changes that callbacks make to the program's values have happened.
- **A rejection that nothing handles** by the time the jobs run out fails the program with its reason, as it does in Node. Handle it with `catch`, `then(..., onRejected)`, `await` in a `try`, or `Promise.allSettled`.
- **`queueMicrotask(callback)`** runs a callback as a job, as promise callbacks run.
- **Timers:** `setTimeout(callback, ms, ...args)` and `setInterval(callback, ms, ...args)` give an id that `clearTimeout` and `clearInterval` cancel. Timers run in order of when they're due, after the jobs, and `Run` waits for them in real time. They're off unless the host turns them on with `EventLoop.UseTimers()`, which returns an `IDisposable`; calling `setTimeout` without that is an error, so a script can't keep its host waiting by accident.
- **`import(name)`** loads a module while the program runs, giving a promise for its namespace (see [Modules](#modules)).

#### Async generators and `for await`

```js
async function* pages(url) {
    let next = url;
    while (next) {
        const page = await fetchPage(next);    // await and yield in the same body
        yield* page.items;
        next = page.next;
    }
}

for await (const item of pages("/items")) process(item);
const all = await Array.fromAsync(pages("/items"));
```

- **An async generator** (`async function* f() { ... }`, as a declaration, an expression, or a method `async *name() { ... }`) can both `await` and `yield`. Calling one gives an async iterator, whose `next()`, `return()` and `throw()` each give a promise for `{value, done}`. Requests are queued, as in JavaScript: calling `next()` twice without waiting gives two promises, which settle in order.
- **A yielded promise is awaited first**, so `yield fetchIt()` gives the result; a rejected one is thrown at the `yield`, where the body can catch it. What the body returns, and the value passed to `return(value)`, are awaited too.
- **`for await (const x of source)`**, in an async function, an async generator or at the top level of a program, steps through anything with a `[Symbol.asyncIterator]()` method, awaiting each `next()`. An ordinary iterable works too, with each item awaited, so `for await (const x of [p1, p2])` gives the promises' values in order. Leaving the loop early calls the iterator's `return()`, as `for…of` does.
- **`Symbol.asyncIterator`** makes an object async iterable, as `Symbol.iterator` makes one iterable.
- **`Array.fromAsync(source, map?)`** collects an async iterable, an iterable of promises, or an array-like into a list, giving a promise for it.

### Exceptions

```js
{
    var log = [];

    function parse(text) {
        if (text == "") throw SyntaxError("empty input");
        return text.length;
    }

    try {
        parse("");
    } catch (e) {
        log.push(e.message);
    } finally {
        log.push("done");
    }

    return log;              // ["empty input", "done"]
}
```

- **`throw value;`** throws any value, but usually an error object (see [Error objects](#error-objects)).
- **`try`** needs a `catch`, a `finally`, or both. The catch binding is optional (`catch { ... }`), can be a pattern (`catch ({message}) { ... }`), and is scoped to the catch block.
- **`catch` catches runtime errors too**, as error objects:
  - the language's own errors have JavaScript's names where JavaScript has them: reading or assigning an undeclared name is a `ReferenceError` (`x is not defined`), and passing a built-in something that isn't a function where it wants one is a `TypeError`. Others have the name `"Error"`;
  - exceptions thrown by .NET methods called from the script keep their type name, for example `"ArgumentOutOfRangeException"`. If the script rethrows one, the host gets the original .NET exception as the `InnerException`.
- **Throws unwind through everything:** function calls, callbacks passed to `map` and friends, and loops.
- **`finally`** always runs, after the `try` or `catch` block, including when they `return`, `break`, `continue` or throw. As in JavaScript:
  - a `return`, `break` or `continue` inside `finally` replaces whatever was pending, and silently discards a pending exception;
  - a `throw` inside `finally` replaces a pending exception.
- **An uncaught throw** reaches the host as a `ScriptException`. Its `Value` is the thrown value, and its `Message` is the error's message (or the value's `message` property, or the value itself).

#### Error objects

```js
try {
    throw RangeError("too big", { cause: input });
} catch (e) {
    e.name;          // "RangeError"
    e.message;       // "too big"
    e.toString();    // "RangeError: too big"
}
```

- `Error(message?, options?)` creates an error, as do the subtypes `TypeError`, `RangeError`, `SyntaxError`, `ReferenceError`, `EvalError` and `URIError`. They can be called with or without `new`.
- An error has `name`, `message` (`""` if none was given) and, if `options.cause` was given, `cause`. All three can be changed.
- `toString()` gives `"Name: message"`, or just the name when there's no message. Errors print the same way, and `"x" + error` joins that text.
- Other properties can be added (`e.code = 42`). As in JavaScript, only those are seen by `Object.keys` and `JSON.stringify`, because `name`, `message` and `cause` aren't enumerable.
- A custom error type is a class that extends `Error` (or a subtype). Its objects are errors, with the class's methods and getters, and `instanceof` tells them apart:

  ```js
  class ValidationError extends Error {
      constructor(field) { super(field + " is invalid"); this.name = "ValidationError"; this.field = field; }
  }
  try { throw new ValidationError("email"); }
  catch (e) { if (e instanceof ValidationError) report(e.field); else throw e; }
  ```
- `instanceof Error` is true for every error, and `instanceof TypeError` (and so on) for errors made by that constructor or a class extending it.
- **`stack`** gives the error's text and the calls in progress when it was created, innermost first, with where each call was made:

  ```
  RangeError: negative: -1
      at check (line 3, column 40)
      at run (line 10, column 21)
      at <program> (line 16, column 14)
  ```

  The first line inside a function points at the call that made the error (`RangeError(...)`). An error the interpreter raises itself, such as reading a property of `null`, is only known to be in its function, so that line has no position. Calls made by built-ins (a `map` callback, say) aren't listed. `stack` can be replaced, as in JavaScript, and a host reads it from `ScriptException.ScriptStackTrace`.
- **Runaway recursion** throws a catchable `RangeError: Maximum call stack size exceeded` before the .NET stack overflows. (A .NET stack overflow can't be caught, and would end the host process.) The check measures the stack actually left, so it also protects hosts that run scripts on threads with small stacks. A simple recursive function reaches about 1,150 calls on a 1 MB thread stack and about 1,800 on the 1.5 MB main thread of the `dotnet` host; a host that needs deeper recursion can run scripts on a thread with a larger stack.

### Prototypes and conversions

```js
function greet(greeting) { return greeting + ", " + this.name }
const hi = greet.call({name: "Ann"}, "Hi")        // "Hi, Ann"
const hiBob = greet.bind({name: "Bob"}, "Hi")     // hiBob() is "Hi, Bob"

Array.prototype.last = function () { return this[this.length - 1] }
const three = [1, 2, 3].last()                    // 3

const price = { amount: 5, valueOf() { return this.amount }, toString() { return "$" + this.amount } }
const doubled = price * 2                         // 10
const text = `${price}`                           // "$5"
```

Built-in values have JavaScript's prototypes:
- **`Object.prototype`** is what objects inherit: `hasOwnProperty`, `isPrototypeOf`, `propertyIsEnumerable`, `toString` (`[object Object]`, `[object Array]` and so on, or an object's `Symbol.toStringTag`), `toLocaleString`, `valueOf` and `constructor`. Object literals, class instances and `new` objects inherit from it; `Object.create(null)` makes one that doesn't.
- **`Function.prototype`** gives every function `call(thisValue, ...args)`, `apply(thisValue, list)` and `bind(thisValue, ...args)`. A bound function always uses its `this` and leading arguments, works with `new` (which ignores the bound `this`), and is named `bound f`.
- **`Array.prototype`, `String.prototype`, `Number.prototype` and `Boolean.prototype`** hold the [built-in methods](#built-in-methods), so scripts can add their own (`String.prototype.shout = function () { ... }`) or borrow them (`Array.prototype.map.call(...)`).
- **Each program has its own prototypes**, made when it first needs them: what one program adds isn't seen by another, even one running at the same time. A module shares its importer's, as in JavaScript. Code a host calls outside any program uses a shared set.
- **`Object`, `Number`, `Boolean`, `String`, `Array`, `Function` and `Iterator`** are functions with a `prototype`. `Number(x)` and `Boolean(x)` convert, `Object(x)` gives `x` (or a new object for `null` and `undefined`), and `x instanceof Object`, `Array` or `Function` work. There are no wrapper objects: `new Number(5)` is just `5`.

**Converting objects to primitives** works as in JavaScript, wherever a primitive is needed (`+`, arithmetic, `==`, `<`, templates, `String(x)`, property keys):
1. An object's `[Symbol.toPrimitive](hint)` method, if it has one, is called with `"number"`, `"string"` or `"default"`.
2. Otherwise `valueOf()` and `toString()` are tried, `toString` first when text is wanted, and the first to give a primitive wins.
3. If neither does, it's a `TypeError`, `Cannot convert object to primitive value`.

So a list converts to its items joined with commas (`String([1, [2, 3]])` is `"1,2,3"`), a plain object to `"[object Object]"`, an error to `"Name: message"`, and a date to its text, or its time for arithmetic. Printing a value (as the host or a REPL shows it) is unchanged: `[1, 2]` still prints as `[1, 2]`.

**`Symbol.hasInstance`**: a class with a static `[Symbol.hasInstance](value)` method decides what `instanceof` it means.

**`globalThis`** is the globals as an object. A script can add to it (`globalThis.config = {...}`), and what it adds can then be read and assigned by name anywhere in the program. Each program has its own. Unlike JavaScript, top-level variables aren't its properties.

**`eval(code)`** runs text as code and gives the value of its last expression statement. Written as `eval(...)`, it runs in the caller's scope, so it can use and change local variables; called any other way, it runs in a scope of its own. **`Function("a", "b", "return a + b")`** makes a function from text, which only sees the globals. Both are off unless the host allows them with `Interpreter.AllowEval()`; otherwise they're an `EvalError`.

### Built-in methods

Lists and strings have JavaScript's most common methods. They're called like any method, and they chain:

```js
var words = " The quick brown fox ".trim().toLowerCase().split(" ");
return words.filter(function(w) { return w.length > 3; }).map(function(w) { return w.toUpperCase(); }).join("-");
// "QUICK-BROWN"
```

| On | Methods |
|---|---|
| Lists (change the list) | `push(...items)`, `pop()`, `shift()`, `unshift(...items)`, `splice(start, deleteCount?, ...items)`, `reverse()`, `sort(compare?)`, `fill(value, start?, end?)`, `copyWithin(target, start?, end?)` |
| Lists (return a new value) | `slice(start?, end?)`, `concat(...listsOrItems)`, `indexOf(x)`, `lastIndexOf(x)`, `includes(x)`, `join(separator = ",")`, `at(index)`, `flat(depth = 1)`, `toReversed()`, `toSorted(compare?)`, `toSpliced(...)`, `with(index, value)`, and the iterators `keys()`, `values()` and `entries()` |
| Lists (take a callback) | `forEach`, `map`, `filter`, `find`, `findIndex`, `findLast`, `findLastIndex`, `some`, `every`, `flatMap`, `reduce(callback, initial?)`, `reduceRight(callback, initial?)` |
| Strings | `indexOf`, `lastIndexOf`, `includes`, `startsWith`, `endsWith`, `charAt`, `charCodeAt`, `codePointAt`, `at`, `slice`, `substring`, `split`, `toUpperCase`, `toLowerCase`, `trim`, `trimStart`, `trimEnd`, `padStart`, `padEnd`, `repeat`, `replace`, `replaceAll`, `concat`, `normalize(form = "NFC")`, `isWellFormed`, `toWellFormed`, `localeCompare(other, locales?, options?)` (see [Intl](#intl)), and with regular expressions `match`, `matchAll` and `search` |

Most of them behave as they do in JavaScript:
- `slice`, `splice`, `at`, `with` and `fill` accept negative positions, counting back from the end.
- `toReversed`, `toSorted`, `toSpliced` and `with` leave the list alone and give a changed copy.
- `push` and `unshift` return the new length.
- `pop` and `shift` return `undefined` when the list is empty.
- With a string to search for, `replace` replaces only the first occurrence. See [Regular expressions](#regular-expressions) for regex searches and replacement patterns.
- Callbacks receive `(element, index, list)`, and `reduce` receives `(accumulator, element, index, list)`. Those that take a callback also take a `thisArg` after it, passed to the callback as `this`.
- `some`, `every`, `find` and `findIndex` stop at the first decisive element.
- `indexOf` and `lastIndexOf` compare strictly (`===`); `includes` does too, except that it also finds `NaN`.
- String search arguments can be strings or characters (`"hello".indexOf('l')`).

- **`sort()` with no comparer** compares the items as text, as JavaScript does, so `[10, 9, 1].sort()` is `[1, 10, 9]`; `undefined`s go last. Pass a comparer for numbers: `sort((a, b) => a - b)`. The sort is stable.
- **`s[i]`** gives a one-character string, as `s.charAt(i)` does.
- **`isWellFormed()`** tells whether a string has no lone surrogates, and **`toWellFormed()`** replaces each with `U+FFFD`.
- **A frozen or sealed list** (`Object.freeze(list)`) rejects the methods that would change it, as below.

`Array(n)` makes a list of `n` `undefined`s (`Array(1, 2)` is `[1, 2]`), and `Array.isArray(x)`, `Array.from(iterableOrArrayLike, map?)`, `Array.fromAsync(...)` (see [Async generators](#async-generators-and-for-await)) and `Array.of(...items)` work as in JavaScript. `String.fromCharCode` and `String.fromCodePoint` build strings from character codes.

The methods are `NativeFunction`s defined in [Builtins/](Builtins/). To add one, add an entry to `ArrayMethods` or `StringMethods` (the more recent ones are in `AddedMethods.cs`).

### Numbers, Math and Object

Integers and numbers have these methods:

| Method | Example |
|---|---|
| `toFixed(digits = 0)` | `3.14159.toFixed(2)` is `"3.14"` |
| `toString(radix = 10)` | `255.toString(16)` is `"ff"`. A radix other than 10 needs a whole number |
| `toPrecision(digits?)` | `123.456.toPrecision(4)` is `"123.5"`, and `123456.toPrecision(2)` is `"1.2e+5"` |
| `toExponential(digits?)` | `123.456.toExponential(2)` is `"1.23e+2"` |
| `toLocaleString(locales?, options?)` | `1234.5.toLocaleString()` is `"1,234.5"`, and `0.25.toLocaleString("en-US", {style: "percent"})` is `"25%"` (see [Intl](#intl)) |

`5.toFixed(2)` works without brackets, because `5.` isn't a number literal here (JavaScript needs `(5).toFixed(2)`).

There are also built-in globals, available in every script:

| Global | Members |
|---|---|
| `Math` | `PI`, `E`, `LN2`, `LN10`, `LOG2E`, `LOG10E`, `SQRT2`, `SQRT1_2`, `abs`, `sign`, `min`, `max`, `pow`, `floor`, `ceil`, `round`, `trunc`, `sqrt`, `cbrt`, `exp`, `expm1`, `log`, `log1p`, `log2`, `log10`, `sin`, `cos`, `tan`, `asin`, `acos`, `atan`, `atan2`, `sinh`, `cosh`, `tanh`, `asinh`, `acosh`, `atanh`, `hypot`, `fround`, `clz32`, `imul`, `random` |
| `Number` | `isInteger`, `isNaN`, `isFinite`, `parseInt`, `parseFloat`, `MAX_SAFE_INTEGER`, `MIN_SAFE_INTEGER`, `EPSILON`, `NaN`, `POSITIVE_INFINITY`, `NEGATIVE_INFINITY` |
| `Object` | `keys`, `values`, `entries`, `fromEntries`, `assign`, `hasOwn` |
| `String` | `String(value)` converts a value to text as `+` does. `String.raw` is the tag that keeps a template's escapes as written, and can also be called as `String.raw({raw: ["a", "b"]}, 1)` |
| `JSON` | `parse`, `stringify` (see [JSON](#json)) |
| `RegExp` | `RegExp(pattern, flags?)` builds a regular expression (see [Regular expressions](#regular-expressions)) |
| `Date` | `Date(...)` builds a date. Also `Date.now`, `Date.parse` and `Date.UTC` (see [Dates](#dates)) |
| Errors | `Error`, `TypeError`, `RangeError`, `SyntaxError`, `ReferenceError`, `EvalError`, `URIError` (see [Error objects](#error-objects)) |
| Collections | `Map(entries?)`, `Set(items?)`, `WeakMap`, `WeakSet`, `WeakRef`, `FinalizationRegistry` (see [Map and Set](#map-and-set)) |
| Binary data | `ArrayBuffer`, `DataView`, and the typed arrays `Int8Array`, `Uint8Array`, `Uint8ClampedArray`, `Int16Array`, `Uint16Array`, `Int32Array`, `Uint32Array`, `Float32Array`, `Float64Array`, `BigInt64Array` and `BigUint64Array` (see [Typed arrays](#typed-arrays-and-binary-data)) |
| `Intl` | `NumberFormat`, `DateTimeFormat`, `Collator`, `getCanonicalLocales` (see [Intl](#intl)) |
| `Iterator` | `Iterator.from(iteratorOrIterable)`, and `x instanceof Iterator` (see [Symbols and iterators](#symbols-and-iterators)) |
| Functions | `parseInt(text, radix?)`, `parseFloat(text)`, `isNaN(value)`, `isFinite(value)`, `encodeURIComponent`, `encodeURI`, `decodeURIComponent`, `decodeURI`, `structuredClone(value)` (see [Other built-ins](#other-built-ins)) |
| Values | `Infinity`, `NaN` |

```js
var counts = {};
["a", "b", "a"].forEach(function(w) {
    counts[w] = (Object.hasOwn(counts, w) ? counts[w] : 0) + 1;
});
return Object.entries(counts);      // [["a", 2], ["b", 1]]
```

Most of these behave as they do in JavaScript:
- `parseInt("42px")` is `42` and `parseFloat("3.5kg")` is `3.5`. Without a radix, `parseInt` reads `0x` as hexadecimal.
- The global `isNaN` and `isFinite` convert their argument, so `isNaN("x")` is true. `Number.isNaN` and `Number.isFinite` don't.
- `Object.keys`, `values` and `entries` list an object's own properties in the order they were added.
- `Object.assign(target, ...sources)` copies properties into `target` and returns it.
- `Object.create(proto)` makes an empty object whose prototype is `proto` (or none, for `null`), `Object.getPrototypeOf(value)` gives a value's prototype, or `null`, and `Object.setPrototypeOf(obj, proto)` changes it.
- **`Object.freeze`, `seal` and `preventExtensions`**, with `isFrozen`, `isSealed` and `isExtensible`: a frozen object's properties can't be added, removed or written, a sealed one's can only be written, and a non-extensible one can't gain properties. Breaking those rules is a `TypeError` (as in JavaScript's strict mode), such as `Cannot assign to read only property 'x' of object`. Lists can be frozen too: a frozen list rejects `push`, `pop`, `sort`, `fill`, `splice`, assigning an element or its `length`, and the rest; a sealed one can have its elements written but can't grow or shrink; and a non-extensible one can shrink but not grow. Methods that make a new list, such as `map` and `toSorted`, still work.
- **`Object.defineProperty(obj, key, descriptor)`** and `defineProperties` define a property with `value`, `writable`, `enumerable` and `configurable`, or with `get` and `set`; as in JavaScript, those three default to `false` for a new property. `getOwnPropertyDescriptor(s)` describe properties the same way, and `getOwnPropertyNames` lists every own key, enumerable or not.
- `Object.is(a, b)` is like `===`, except that `NaN` equals `NaN` and `0` and `-0` differ. `Object.groupBy(items, callback)` and `Map.groupBy` group items by the key the callback gives.
- `Number.isSafeInteger`, `MAX_VALUE` and `MIN_VALUE` are there too.
- Only enumerable properties are listed: class methods and a prototype's `constructor` aren't, as in JavaScript. Getters are read for their values.

Where this language's separate integer and number types show (a host sees `IntegerValue` or `NumberValue`; a script can't tell them apart):
- **`Math.floor`, `ceil`, `round` and `trunc` return integers** (or `-0`), so the result can be used as an index: `list[Math.floor(i / 2)]`.
- **`Math.abs`, `min` and `max` keep their argument's type.** `Math.pow` keeps integers as integers unless the result is beyond 2⁵³, in which case it's a number.
- **Object keys** come back as they were written: `Object.keys({1: "one"})` is `[1]`, not `["1"]`.

The globals are read-only and shared by every script. `Math.PI = 3` throws `Math is read-only`. Assigning `Math = 1` throws too, but a script can declare its own variable with the same name (`var Math = ...`), which shadows the built-in. Name lookups only fall back to the globals when no enclosing scope declares the name.

### Map and Set

```js
var counts = Map();
["a", "b", "a", "a"].forEach(function(w) { counts.set(w, counts.has(w) ? counts.get(w) + 1 : 1); });
counts.get("a");                    // 3
counts;                             // Map(2) {"a" => 3, "b" => 1}

var seen = Set([3, 1, 3, 2]);
seen.has(3);                        // true
[...seen];                          // [3, 1, 2]: duplicates dropped, first-seen order kept
```

`Map` and `Set` work as in JavaScript. They're created with `new Map(...)` and `new Set(...)`, or by calling `Map(...)` and `Set(...)` without `new`.

| Type | Created from | Methods |
|---|---|---|
| `Map` | Nothing, anything iterable that gives `[key, value]` pairs (a list or a Set of them, or another Map), or an object's properties | `get`, `set` (returns the map, so calls chain), `has`, `delete`, `clear`, `forEach`, `keys`, `values`, `entries`, and `size` |
| `Set` | Nothing, or anything iterable: a list, another Set, a Map (its pairs), or text (its characters) | `add` (returns the set), `has`, `delete`, `clear`, `forEach`, `values`, `keys`, `entries`, and `size` |

- **Order:** entries and values keep the order they were added. Setting an existing key keeps its place.
- **Keys** compare like `===`, except that `NaN` equals `NaN`. So `1` and `1.0` are one key, `"1"` is another, and objects are only equal to themselves. A character is the same key as the one-letter string.
- **Callbacks:** `forEach` calls back with `(value, key, collection)`. A Set passes each value as both value and key.
- **`keys()`, `values()` and `entries()`** return iterators, as in JavaScript, over the entries there when they're called: spread one (`[...map.keys()]`) for a list, or use the iterator helpers (`map.values().filter(...)`). A Map or Set can be looped over directly with `for…of`.
- **Entries aren't properties.** `map.x = 1` is an error (use `set`), and `Object.keys(map)` is `[]`. `Object.fromEntries(map)` turns a Map into an object.
- **JSON** writes them in their natural shapes rather than as JavaScript's `{}` (see [JSON](#json)).

Sets also have JavaScript's set algebra: `union`, `intersection`, `difference`, `symmetricDifference`, `isSubsetOf`, `isSupersetOf` and `isDisjointFrom`, each taking another Set.

**WeakMap and WeakSet** work as in JavaScript: `new WeakMap(entries?)` with `get`, `set`, `has` and `delete`, and `new WeakSet(values?)` with `add`, `has` and `delete`. Keys must be objects (or symbols not made by `Symbol.for`), and holding one doesn't keep it alive, so there's no `size` and no way to list them.

**`new WeakRef(target)`** holds an object without keeping it alive: `deref()` gives it, or `undefined` once .NET's garbage collector has reclaimed it. **`new FinalizationRegistry(callback)`** has `register(target, heldValue, unregisterToken?)` and `unregister(token)`, but its callback never runs here. JavaScript allows that, since it never promises when, or whether, an object is reclaimed.

### Symbols and iterators

```js
const id = Symbol("id");
const user = {name: "Ann", [id]: 7};
user[id];                                // 7
Object.keys(user);                       // ["name"]: symbol keys aren't listed

class Countdown {
    constructor(from) { this.from = from; }
    *[Symbol.iterator]() { for (let i = this.from; i > 0; i--) yield i; }
}
[...new Countdown(3)];                   // [3, 2, 1]
```

- **`Symbol(description?)`** makes a unique value, mostly used as a property key that can't clash with others. `Symbol.for(key)` gives the same symbol for the same key everywhere, and `Symbol.keyFor` gives a registered symbol's key. A symbol has `description` and `toString()`, and `typeof` gives `"symbol"`.
- **Symbol keys aren't listed** by `Object.keys`, `values`, `entries`, `for…in` or `JSON.stringify`; `Object.getOwnPropertySymbols` lists them. Spread and printing include them.
- **A symbol doesn't turn into text by itself:** `"" + s` and `` `${s}` `` are `TypeError`s. Use `String(s)` or `s.toString()`.
- **`Symbol.iterator`** makes an object iterable: its `[Symbol.iterator]()` method returns an iterator, an object whose `next()` gives `{value, done}`. `for…of`, spread, destructuring, `yield*`, `Array.from`, `Map`, `Set` and `Promise.all` all accept such objects. A generator method, as above, is the easiest way to write one. If a loop stops early, the iterator's `return()` method is called, if it has one.
- **Built-in iterables have iterators too:** `list[Symbol.iterator]()`, and likewise for strings, Maps, Sets and generators, gives an iterator to drive by hand with `next()`. So do `list.values()`, `map.entries()` and the like.
- **Iterator helpers:** every built-in iterator, generators included, has `map`, `filter`, `take`, `drop` and `flatMap`, which give new iterators that work lazily, one item at a time, and `reduce`, `toArray`, `forEach`, `some`, `every` and `find`, which use the iterator up: `[1, 2, 3].values().map(x => x * 2).filter(x => x > 2).toArray()` is `[4, 6]`. `take` and `drop` close the iterator they read from once they're done with it. **`Iterator.from(x)`** gives an iterator with the helpers for any iterable, or for any object with a `next()` method.

### BigInt

```js
2n ** 64n;                               // 18446744073709551616n
7n / 2n;                                 // 3n: division truncates
BigInt("0xff") + 1n;                     // 256n
1n + 1;                                  // TypeError: Cannot mix BigInt and other types
```

BigInts work as in JavaScript:
- **They're whole numbers of any size**, written `123n` or made by `BigInt(value)` from a whole number, text or a boolean. `typeof` gives `"bigint"`, and they print as `123n`.
- **Arithmetic and bitwise operators** work between two BigInts, exactly: `+`, `-`, `*`, `/` (truncating), `%`, `**`, `&`, `|`, `^`, `~`, `<<` and `>>`, and `++`/`--`. Dividing by `0n` is a `RangeError`, and `>>>` and unary `+` are `TypeError`s.
- **Mixing a BigInt with a number** in arithmetic is a `TypeError`, as is passing one to `Math`. Comparisons do mix: `1n < 1.5`, `1n == 1` and `1n == "1"` are true, though `1n === 1` is false.
- `toString(radix?)`, `BigInt.asIntN(bits, n)` and `BigInt.asUintN(bits, n)` work as in JavaScript. `JSON.stringify` refuses BigInts.

### Modules

```js
// "geometry", as the host's ModuleLoader finds it
export const unit = 1;
export function area(r) { return Math.PI * r * r; }
export default class Circle { constructor(r) { this.r = r; } }

// the program
import Circle, { area as circleArea } from "geometry";
import * as geometry from "geometry";
circleArea(2);                           // 12.566...
```

Modules work as in JavaScript, with the host deciding where they come from:
- **The host gives a `ModuleLoader`** on the program's context (`context.Modules`). It's made with a function from a module's name, the text in quotes, to its source, or `null` if there's none. Names are passed as written; the host decides what they mean. Without a loader, `import` is an error.
- **Each module runs once**, the first time it's imported, in a context of its own, and every importer shares its exports. A module with a top-level `await` finishes before its importer carries on. A module that throws isn't kept, so importing it again runs it again.
- **Imports** come in every form: `import x from "m"` (the default export), `import { a, b as c } from "m"`, `import * as ns from "m"`, `import x, { a } from "m"`, `import x, * as ns from "m"`, and `import "m"` just to run a module. They're hoisted: the modules run before the rest of the program. Imported names are read-only and **live**: they always give the exporting module's current value.
- **Exports:** `export` before a `var`, `let`, `const`, function or class declaration; `export { a, b as c };`; `export default value;`, `export default function() {}` or `export default class {}`; and the re-exports `export { a } from "m";`, `export * from "m";` and `export * as ns from "m";`.
- **A namespace object** (`import * as ns`) has the exports as read-only properties, in alphabetical order. `ModuleLoader.Import(name)` gives one to the host.
- Modules can import each other in a cycle, as long as neither reads the other's bindings before they're set. Importing a name a module doesn't export is a `SyntaxError`, and so is exporting one name twice.
- A module doesn't see the variables of the program that imported it: it shares only what it exports. `import` and `export` declarations only work outside functions.
- **`import(name)`** loads a module while the program runs, from anywhere, with a name that can be worked out: it gives a promise for the namespace object, or a rejected one if the module can't be found or throws.
- **`import.meta`** is an object describing the current module: its `url` is the name the module was imported by (`undefined` in the program the host ran). It's the same object each time, and scripts can add to it.

### Proxy and Reflect

```js
const logged = [];
const watched = new Proxy({}, {
    set(target, key, value) { logged.push(key); target[key] = value; return true; },
});
watched.x = 1;                           // logged is ["x"]

Reflect.ownKeys({a: 1, [Symbol("s")]: 2});   // ["a", Symbol(s)]
```

- **`new Proxy(target, handler)`** stands in for `target`, calling the handler's traps for the operations it has them for: `get`, `set`, `has` (`in`), `deleteProperty` (`delete`), `ownKeys` (`Object.keys`, `for…in`, spread), `getPrototypeOf` (`instanceof`), `setPrototypeOf`, `getOwnPropertyDescriptor`, `defineProperty`, `isExtensible` and `preventExtensions`, and for a function, `apply` (calls) and `construct` (`new`). Operations without a trap go straight to the target. `Proxy.revocable` gives `{proxy, revoke}`.
- **A trap that reports failure** by returning something falsy (`set`, `deleteProperty`, `defineProperty`, `setPrototypeOf`, `preventExtensions`) makes the `Object` function or operator a `TypeError`, while the `Reflect` function gives `false`. As in JavaScript, an `isExtensible` trap must agree with the target, a `preventExtensions` trap that says it succeeded must have made the target non-extensible, and a `getOwnPropertyDescriptor` trap must give an object or `undefined`; anything else is a `TypeError`. JavaScript's other invariant checks (on non-configurable properties) aren't made.
- **`Reflect`** has the object operations as functions: `get`, `set`, `has`, `deleteProperty`, `ownKeys` (every own key, symbols and non-enumerable ones included), `getPrototypeOf`, `setPrototypeOf`, `defineProperty`, `getOwnPropertyDescriptor`, `isExtensible`, `preventExtensions`, `apply` and `construct`. Those that change something give `false` rather than throwing when they can't.

### Typed arrays and binary data

```js
const bytes = new Uint8Array([1, 2, 300]);       // Uint8Array(3) [1, 2, 44]: 300 wraps around
const words = new Uint16Array(bytes.buffer, 0, 1);
const view = new DataView(new ArrayBuffer(8));
view.setFloat32(0, 1.5);                         // big-endian unless told otherwise
view.getUint8(0);                                // 63
```

Typed arrays work as in JavaScript:
- **`new Int8Array(...)`** and the rest (`Uint8Array`, `Uint8ClampedArray`, `Int16Array`, `Uint16Array`, `Int32Array`, `Uint32Array`, `Float32Array`, `Float64Array`, `BigInt64Array`, `BigUint64Array`) take a length (filled with zeros), a list, another typed array or any iterable or array-like (whose items are converted and copied), or an `ArrayBuffer` with an optional byte offset and length (to view its bytes rather than copy them). `from(source, map?)`, `of(...items)` and `BYTES_PER_ELEMENT` are on each constructor.
- **Elements are converted as they're stored**: integers wrap around (`300` in a `Uint8Array` is `44`, and `-1` is `255`), `Uint8ClampedArray` clamps to 0–255 and rounds halves to even, floats are rounded to their precision, and the BigInt kinds take BigInts only. Reading or writing an index outside the array does nothing, and other properties can't be added.
- **Properties and methods:** `length`, `byteLength`, `byteOffset`, `buffer`, and most of the list methods: `at`, `fill`, `set(source, offset?)`, `subarray`, `slice`, `map`, `filter`, `forEach`, `reduce`, `reduceRight`, `find`, `findIndex`, `findLast`, `findLastIndex`, `every`, `some`, `indexOf`, `lastIndexOf`, `includes`, `join`, `reverse`, `sort`, `toReversed`, `toSorted`, `with`, `copyWithin`, `keys`, `values` and `entries`. `map`, `filter` and `slice` make a new typed array of the same kind; `subarray` gives a view of the same bytes. `sort()` with no comparer orders by number, unlike a list's.
- **Typed arrays are iterable** (spread, `for…of`, `Array.from`), and `for…in`, `Object.keys` and `JSON.stringify` see their indexes. `Array.isArray` is false for them.
- **`new ArrayBuffer(length)`** is a block of zeroed bytes, with `byteLength` and `slice(start?, end?)`. `ArrayBuffer.isView(x)` tells whether `x` is a typed array or `DataView`. Typed arrays use the host's byte order (little-endian on every platform .NET runs on).
- **`new DataView(buffer, byteOffset?, byteLength?)`** reads and writes numbers of any type at any byte offset: `getInt8`, `getUint8`, `getInt16`, `getUint16`, `getInt32`, `getUint32`, `getFloat32`, `getFloat64`, `getBigInt64`, `getBigUint64`, and the matching `set...` methods. Each takes an optional last argument, `littleEndian`; without it the bytes are big-endian. An offset outside the view is a `RangeError`.

### Intl

```js
new Intl.NumberFormat("de-DE", { style: "currency", currency: "EUR" }).format(1234.5);   // "1.234,50 €"
new Intl.DateTimeFormat("en-US", { dateStyle: "long", timeZone: "UTC" }).format(date);  // "January 2, 2024"
["a10", "a2", "a1"].sort(new Intl.Collator("en", { numeric: true }).compare);           // ["a1", "a2", "a10"]
```

A subset of JavaScript's `Intl`, using .NET's culture data. **The locale defaults to `en-US`**, not the host's culture, so a script formats the same way on every machine; pass a locale (or a list of them, of which the first is used) to choose another. An unknown locale is a `RangeError`.
- **`Intl.NumberFormat(locales?, options?)`** has `format(number)` (BigInts too) and `resolvedOptions()`. Options: `style` (`"decimal"`, `"percent"` or `"currency"`), `currency` (a three-letter code, needed for currency style), `minimumFractionDigits`, `maximumFractionDigits`, `minimumIntegerDigits` and `useGrouping`. Numbers are rounded half away from zero, as JavaScript does. `Number.prototype.toLocaleString(locales?, options?)` formats the same way.
- **`Intl.DateTimeFormat(locales?, options?)`** has `format(date)` and `resolvedOptions()`. Options: `dateStyle` and `timeStyle` (`"full"`, `"long"`, `"medium"` or `"short"`), or the parts `weekday`, `year`, `month`, `day`, `hour`, `minute` and `second`, with `hour12`; and `timeZone`, `"UTC"` or an IANA name such as `"Australia/Sydney"` (the script's local time zone by default). Without options it gives the date in numbers, `1/2/2024`. The parts follow the locale's own order and separators, though not always exactly as JavaScript's data has them.
- **`Intl.Collator(locales?, options?)`** has `compare(a, b)`, which gives `-1`, `0` or `1` and is bound to the collator, so `list.sort(collator.compare)` works. Options: `sensitivity` (`"base"`, `"accent"`, `"case"` or `"variant"`), `numeric` (runs of digits compare by value, so `"a2"` comes before `"a10"`) and `ignorePunctuation`. `String.prototype.localeCompare(other, locales?, options?)` compares the same way.
- **`Intl.getCanonicalLocales(locales)`** and each constructor's `supportedLocalesOf(locales)` give the locales' standard names.
- Not supported: `formatToParts`, `PluralRules`, `RelativeTimeFormat`, `ListFormat`, `Segmenter`, `DisplayNames`, and the `unit`, `compact` and `scientific` notations.

### Other built-ins

- **`encodeURIComponent(text)`** escapes everything but letters, digits and `-_.!~*'()` as the `%XX` of its UTF-8 bytes; **`encodeURI(text)`** also leaves the characters that structure a URI (`;/?:@&=+$,#`). **`decodeURIComponent`** and **`decodeURI`** undo them, `decodeURI` leaving escapes of those structural characters as they are. A malformed escape, or a lone surrogate to encode, is a `URIError`, `URI malformed`.
- **`structuredClone(value)`** makes a deep copy of objects, lists, Maps, Sets, dates, regular expressions, errors, ArrayBuffers and typed arrays, keeping shared and circular references as they were. As in JavaScript, an object's class isn't kept, so a class instance becomes a plain object of its own properties (getters on its prototype aren't copied). Functions and symbols can't be copied: that's a `DataCloneError`.

### Regular expressions

```js
var date = /(?<year>\d{4})-(?<month>\d{2})-(\d{2})/;
var m = date.exec("Due 2026-11-30.");
m.groups.month;                                   // "11"
m[3];                                             // "30"
m.index;                                          // 4

"a1b22c333".match(/\d+/g);                        // ["1", "22", "333"]
"John Smith".replace(/(\w+) (\w+)/, "$2, $1");    // "Smith, John"
"a1b2".replace(/\d/g, function(d) { return d * 2; });   // "a2b4"
"one,  two,three".split(/,\s*/);                  // ["one", "two", "three"]
```

**Creating them**
- A literal `/pattern/flags`, or `RegExp(pattern, flags)` (with or without `new`) to build one from a string.
- A `/` inside a character class needs no escape (`/[/]/`). Elsewhere, escape it (`/a\/b/`).
- A literal can't be empty or start with `*`, so `//` and `/*` always begin comments.
- Division and regex literals don't clash. A regex can only appear where an operand is expected, so `a / b / c` is still division.
- An invalid pattern or unknown flag throws `Invalid regular expression ...` when the expression is evaluated, so it can be caught.

**Flags:** `g` (global), `i` (ignore case), `m` (`^` and `$` match at line breaks), `s` (`.` matches newlines), `y` (sticky: match only at `lastIndex`), and `u`, which is accepted and has no effect. A regex has the properties `source`, `flags`, `global`, `ignoreCase`, `multiline`, `dotAll`, `sticky`, `unicode` and `lastIndex`. Only `lastIndex` can be set.

**Methods**

| Method | Result |
|---|---|
| `re.test(text)` | `true` if it matches |
| `re.exec(text)` | A match result, or `null` |
| `text.match(re)` | Without `g`, like `exec`. With `g`, a list of every matched string, or `null` |
| `text.matchAll(re)` | A list of match results (JavaScript returns an iterator). Needs `g` |
| `text.search(re)` | The index of the first match, or -1 |
| `text.replace(re, replacement)` | Replaces the first match, or every match with `g` |
| `text.replaceAll(re, replacement)` | Replaces every match. Needs `g` |
| `text.split(re, limit?)` | Splits at each match, including any captured groups in the result |

These follow JavaScript's semantics:
- A **match result** is a list of the whole match and each group, with `undefined` for a group that didn't take part. It also has `index`, `input` and `groups` properties; `groups` holds the named groups, or is `undefined` if there are none.
- **With `g` or `y`**, `test` and `exec` start at `lastIndex` and advance it, and reset it to 0 when nothing matches. So `while ((m = re.exec(s)) != null)` loops over every match. A literal creates a new regex each time it's evaluated, so its `lastIndex` starts at 0.
- **Groups are numbered left to right, named or not**, as in JavaScript. (.NET numbers named groups last. The pattern is rewritten so `$1` and `m[1]` mean what they would in JavaScript.)
- **A replacement string** can use `$&` (the match), `$1`–`$99`, `$<name>`, `` $` `` (the text before), `$'` (the text after) and `$$`. A replacement function is called with `(match, group1, ..., index, input)`, plus `groups` if the pattern has named groups.
- **Plain-string searches** in `replace` and `replaceAll` also expand `$&` and `$$`, and accept a replacement function. A string passed to `match`, `matchAll` or `search` is treated as a pattern.

**Differences from JavaScript.** Matching uses .NET's regex engine, which supports the same common syntax: classes, quantifiers (including lazy ones), groups, backreferences, lookahead and lookbehind. The differences:
- `\d`, `\w` and `\s` match Unicode characters (other scripts' digits and letters), not just ASCII.
- A few .NET-only constructs are accepted, such as `(?i)` inline flags and atomic groups `(?>...)`.
- Each match is limited to 2 seconds. A pattern with catastrophic backtracking, such as `/(a+)+$/` against a long non-matching string, throws a `RegexMatchTimeoutException` (catchable) instead of hanging.

### Dates

```js
var due = Date(2026, 10, 30, 17, 0);            // 30 Nov 2026, 5pm local time (months count from 0)
due.setDate(due.getDate() + 7);                 // a week later: rolls over into December
due.toISOString();                              // in UTC, e.g. "2026-12-07T06:00:00.000Z" in Sydney

var start = Date("2026-11-30T09:00:00Z");
(Date("2026-11-30T09:30:00Z") - start) / 60000; // 30 (minutes)
JSON.stringify({ start: start });               // '{"start":"2026-11-30T09:00:00.000Z"}'
```

Dates work as in JavaScript. A date is a moment in time, stored as milliseconds since 1970-01-01 UTC, and read or changed in either the host's local time zone or UTC.

**Creating dates.** `new Date(...)` and `Date(...)` both create a date. (In JavaScript, calling `Date()` without `new` returns a string instead.)

| Call | Date |
|---|---|
| `Date()` | Now |
| `Date(milliseconds)` | That many milliseconds after 1970-01-01 UTC |
| `Date(text)` | Parsed as by `Date.parse` |
| `Date(otherDate)` | A copy |
| `Date(year, month, day?, hours?, minutes?, seconds?, ms?)` | In local time. `month` counts from 0, and years 0-99 mean 1900-1999 |

`Date.now()` gives the current time in milliseconds, and `Date.UTC(year, month, ...)` gives the milliseconds for a UTC date.

`Date.parse(text)` reads ISO 8601, then falls back to other common formats such as `"Nov 30 2026 10:00"`. In ISO, a date on its own (`"2026-11-30"`) is UTC, a date and time without a zone (`"2026-11-30T10:00"`) is local, and `Z` or `+05:30` gives the zone. Text that isn't a date gives `NaN`, and `Date(text)` gives an invalid date.

**Methods**

| Kind | Methods |
|---|---|
| Local time | `getFullYear`, `getMonth`, `getDate`, `getDay`, `getHours`, `getMinutes`, `getSeconds`, `getMilliseconds` and the matching `set...` methods |
| UTC | `getUTCFullYear` ... `getUTCMilliseconds` and `setUTCFullYear` ... `setUTCMilliseconds` |
| Time value | `getTime`, `valueOf`, `setTime`, `getTimezoneOffset` |
| Text | `toString`, `toDateString`, `toTimeString`, `toISOString`, `toUTCString`, `toJSON`, `toLocaleString`, `toLocaleDateString`, `toLocaleTimeString` |

- **Setters take the same optional extra fields as JavaScript's**, such as `setHours(h, m?, s?, ms?)`, and return the new time value.
- **Values out of range roll over:** `setDate(0)` is the last day of the previous month, and `setMonth(12)` is January of the next year.
- **In arithmetic and comparisons, a date is its time value:** `later - earlier` is a number of milliseconds, and `<` and `>` compare dates. `==` compares identity, as in JavaScript, so use `a.getTime() == b.getTime()` to compare values.
- **`+` with a date joins its `toString()`,** as in JavaScript.
- **An invalid date's** getters return `NaN`, and `toString()` is `"Invalid Date"`. `toISOString()` throws, and `JSON.stringify` writes `null`.
- **The text formats** match JavaScript's: `toString()` is `"Mon Nov 30 2026 15:04:05 GMT+1100 (Australian Eastern Daylight Time)"`, and `toISOString()` is `"2026-11-30T04:04:05.000Z"`. The `toLocale...` methods use .NET's culture formatting, either the host's current culture or a culture name: `toLocaleDateString("en-US")`. For more control, use [`Intl.DateTimeFormat`](#intl).
- **Daylight saving changes are handled as in JavaScript.** A local time skipped when clocks go forward moves on by the skipped amount (2:30 becomes 3:30), and a local time that happens twice when clocks go back means the earlier one. Adding a day with `setDate(getDate() + 1)` keeps the local time of day, so that day is 23 or 25 hours long.
- **The local time zone is the host's**, unless the host sets another for a script:

  ```csharp
  using (DateValue.UseTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Australia/Sydney")))
      Interpreter.Run(source, context);
  ```

  The setting applies to the current thread and its async continuations only, so scripts running in parallel can use different zones.
- **.NET dates from the host become script dates.** A `DateTimeOffset` keeps its exact moment. A `DateTime` is read as UTC if its `Kind` is UTC, and as local time otherwise. A script date passed to a .NET method that takes a `DateTime` arrives as a UTC `DateTime`.

### JSON

```js
var text = JSON.stringify({ name: "Ann", tags: ["a", "b"], age: 30 });
// '{"name":"Ann","tags":["a","b"],"age":30}'

var data = JSON.parse(text);
return data.tags.length;                     // 2
```

**`JSON.stringify(value, replacer?, space?)`** produces the same text as JavaScript:
- **Properties** are written in the order they were added. `undefined` and functions are left out of objects, and written as `null` in lists. Values with no JSON form at all (`undefined`, a function) make `stringify` return `undefined`.
- **Numbers:** `NaN` and the infinities become `null`. Other numbers are formatted like JavaScript's: `1e+21`, `0.000001`, `1e-7`.
- **Strings** escape `"`, `\` and control characters, and keep everything else as is.
- **`space`** indents the output: a number of spaces (up to 10), or a string (up to 10 characters).
- **`replacer`** is either a function `(key, value)` returning the value to write (`undefined` leaves the property out), or a list of the property names to keep.
- **A circular structure** throws `JSON.stringify can't convert a circular structure`. The same object appearing twice is fine.
- **A `Set`** is written as an array of its values, and **a `Map`** as an object when every key is text, otherwise as an array of `[key, value]` pairs. (JavaScript writes both as `{}`, losing the contents.) An empty Map is `{}`. JSON has no Map or Set, so `JSON.parse` gives objects and lists; turn them back with `Map(...)` and `Set(...)`, or in a reviver: `function(k, v) { return k == "tags" ? Set(v) : v; }`.
- **Dates** are written as ISO strings in UTC (`"2026-11-30T04:05:06.000Z"`), and invalid dates as `null`.
- **Typed arrays** are written as objects keyed by index (`{"0":1,"1":2}`), as in JavaScript, and `ArrayBuffer`s and `DataView`s as `{}`.
- **.NET objects** from the host are converted by `System.Text.Json`: collections become arrays, dictionaries become objects, and other objects become their public properties.

**`JSON.parse(text, reviver?)`** reads strict JSON, as JavaScript does: double quotes only, and no comments or trailing commas.
- Whole numbers become integers. `1.0`, `1e2` and numbers too big for 64 bits become numbers.
- Objects become ordinary objects that keep their key order. If a key appears twice, the last one wins.
- Invalid input throws an error whose message starts with `Invalid JSON:` and gives the position.
- The **`reviver`** is called as `(key, value)` for every value, innermost first, with the root under the key `""`. Whatever it returns replaces the value, and `undefined` removes a property.

### Identifiers and keywords

Identifiers start with a letter or `_`, followed by letters, digits or `_`. The keywords `var`, `let`, `const`, `function`, `return`, `if`, `else`, `while`, `do`, `for`, `break`, `continue`, `try`, `catch`, `finally`, `throw`, `switch`, `case`, `default`, `true`, `false`, `null`, `undefined`, `typeof`, `void`, `delete`, `in`, `instanceof`, `new`, `class`, `extends`, `super`, `yield`, `await`, `import` and `export` can't be used as names. (`this` and `arguments` are names the language gives values; `of`, `get`, `set`, `static`, `async`, `as`, `from`, `target` and `meta` are only keywords where they're expected, so they can be names too.) They're removed from the identifier pattern with `Except` (see [Patterns.cs](Patterns.cs)). Property names are different: after `.`, and before `:` in an object literal or pattern, any word will do, as in JavaScript, so `map.delete(key)` and `{default: 1}` work.

Keywords are only recognised as whole words, so names that start with one are fine: `variable`, `returnValue`, `elsewhere` and `breakout` are ordinary names, not `var iable` or `return Value`. A keyword needs no space before punctuation: `return(x)`, `if(x)`, `else{`, `case"a":` and `throw(e)` all work. Nor can a keyword start straight after a letter or digit, so `Math.asin(1)` isn't `Math.as in (1)`. (The grammar uses the library's `[Keyword]` attribute for this.)

### Scope and functions

- Each `Block` creates a new `Context` whose parent is the enclosing one. Lookups walk up the chain, then fall back to the [built-in globals](#numbers-math-and-object) and what the program has added to `globalThis`. Reading a name that isn't declared anywhere is a `ReferenceError`, `x is not defined`, as in JavaScript (`typeof x` is the safe way to ask).
- **Function declarations are hoisted** to the start of their block, as in JavaScript. Code can call a function declared further down, and functions can call each other (mutual recursion). They're scoped to their block, and declaring the same name twice in one block is an error.
- **`var` is scoped to the enclosing function** (or program), as in JavaScript, wherever in it it's declared: in a block, a loop, a `try` or a `switch`. Its name is hoisted, holding `undefined` until the declaration runs, so `if (x) { var y = 1 } return y` works. Declaring it again is allowed, and `var a;` with no value leaves `a` as it was. A `var` in `eval` belongs to the eval's own scope. **`let` and `const`** are scoped to their block, and clash with a `var` of the same name in the same function: `{ var x; let x; }` is `x already declared`.
- **`let` and `const` have a temporal dead zone.** Their names exist from the start of the block, so a function in the block can use one declared further down once it has been declared. Using one before its declaration has run is a `ReferenceError`, `Cannot access 'x' before initialization`, even if an outer scope has a variable of the same name.
- **`const` can't be assigned again**, by `=`, a compound assignment, `++`/`--` or destructuring: that's a `TypeError`, `Assignment to constant variable 'x'`. The value it holds can still change, so `const list = []; list.push(1)` is fine.
- **Closures share variables, they don't copy them.** A function sees the variable's current value when it runs, not the one it had when the function was made. The exception is a loop with `let` or `const`, where [each iteration has its own variables](#statements).
- **`this`** is the object a function was called on (`o.f()`), or the new object in a constructor called with `new`. Calling a method on its own (`var g = o.f; g()`), or any function as `f()`, leaves `this` as `undefined`, as in JavaScript's strict mode. An arrow function has no `this`, `arguments` or `super` of its own: it uses those of the code around it.
- **Functions are objects:** they have a `name` (`""` for an anonymous one, unless it's assigned straight to a variable or property, which names it), a `length` (the parameters before the first default or rest one), and `call`, `apply` and `bind`. They can be given properties (`f.count = 0`), and, except for arrow functions and methods, have a `prototype` object for `new` to use.
- **Named function expressions:** `const fact = function f(n) { return n < 2 ? 1 : n * f(n - 1) }`. The name is in scope inside the function only, read-only. At the start of a statement, `function f() {}` is a declaration, as in JavaScript.
- Assigning to an undeclared name is a `ReferenceError`, `<name> is not defined` (as in strict mode; it doesn't make a global). Declaring a `let`, `const`, class or function name twice in one scope throws `<name> already declared`.
- `return` stops every enclosing block and loop, and stores the value in `Context.Return`. A pending `break` or `continue` is held in `Context.Jump` the same way, until a loop consumes it.
- A function captures the scope it was defined in. When called, it binds its parameters (`undefined` for any not passed), and returns the `return` value, or `undefined` if there isn't one. A [generator function](#generators) gives a generator instead, and an [async function](#promises-and-async-functions) a promise.
- **Default parameters:** `function(a, b = a * 2)` uses the default when the argument is missing or `undefined` (not `null`). Defaults are evaluated at each call, in order, so they can use earlier parameters and `arguments`.
- **Pattern parameters:** a parameter can be a destructuring pattern, `function({name, age = 0})` or `function([first, second])`, with its own default: `function({a} = {})`.
- **Rest parameters:** a last parameter written `...name` gets a list of the remaining arguments, which is empty when there are none. So `function sum(...xs)` called as `sum(1, 2, 3)` gets `xs` as `[1, 2, 3]`, and `function(a, ...rest)` called with one argument gets `rest` as `[]`. As in JavaScript, there can only be one, it must come last, and it can't have a trailing comma.
- **`arguments`:** every function (but an arrow function) also gets an `arguments` list holding all its arguments, as in JavaScript. A parameter called `arguments` takes its place. Unlike JavaScript's, it's an ordinary list, and isn't linked to the parameters.
- Recursion is limited by the stack available. Going too deep throws a catchable `RangeError` (see [Exceptions](#exceptions)).
- In `obj.method(x)`, `obj` is passed as `this`. As in JavaScript, its members are read through `this` (`this.name`), not as bare names.

## Values and runtime

Runtime values live in `Mellow.EcmaScript.Values` and all implement `IValue`, which supports equality and indexing by key (`value[key]`, which is what `a.b` and `a[i]` use).

| Type | Notes |
|---|---|
| `IntegerValue`, `NumberValue`, `StringValue`, `BooleanValue` | Primitives. Strings support `.length`, `[index]` and the [built-in methods](#built-in-methods) |
| `CharacterValue` | A .NET `char` passed to a script. It behaves as a one-character string; scripts can't write one, since `'a'` is a string |
| `Realm` | A program's built-in prototypes and `globalThis` (`Realm.Current`). `Realm.NewObject()` makes an object as an object literal does |
| `BoundFunction` | What `f.bind(...)` gives |
| `NullValue.Instance`, `UndefinedValue.Instance` | Singletons |
| `ListValue` | Indexed list, with `length` and the [built-in methods](#built-in-methods). Prints as `[1, "a"]` |
| `ObjectValue` | Key/value object with a prototype. Keeps properties in the order they were added. A property can be a getter and setter, and can be hidden from listings (`DefineOwn` and `DefineAccessor`). Prints as `{a: 1}`, or `Point {x: 1}` for an instance of a class or constructor function |
| `NamespaceValue` | A read-only set of built-ins, such as `Math` |
| `RegexValue` | A regular expression. Prints as `/ab+c/gi` |
| `DateValue` | A date: milliseconds since 1970 UTC, or NaN when invalid. Prints like JavaScript's `toString()` |
| `ErrorValue` | An error object, from `Error(...)` or a caught runtime or .NET error. Prints as `Error: message` |
| `MapValue`, `SetValue` | A Map or Set. Print as `Map(2) {"a" => 1, "b" => 2}` and `Set(2) {1, 2}` |
| `IIterable` | The iterator protocol: `Iterate()` gives the items that `for…of`, spread and array destructuring step through. `ListValue`, `StringValue`, `CharacterValue`, `MapValue` and `SetValue` implement it; implement it on your own value type to make it iterable |
| `FunctionValue` | A script function (`IFunction.Call(thisValue, arguments)`). `Kind` says whether it's a normal function, an arrow function, a method or a class. Normal functions and classes are `IConstructor`s, which `new` uses (`Construct(arguments, newTarget)`) |
| `ClassValue` | A class: a `FunctionValue` whose body is its constructor, with its `Parent` class, if any. Its methods live on its `prototype` |
| `SymbolValue` | A symbol. `SymbolValue.Iterator` is `Symbol.iterator` |
| `BigIntValue` | A BigInt, holding a `System.Numerics.BigInteger`. Prints as `123n` |
| `ProxyValue`, `FunctionProxyValue` | A proxy, and a proxy for a function |
| `WeakMapValue`, `WeakSetValue` | A WeakMap or WeakSet |
| `ModuleNamespaceValue` | A module's namespace object |
| `IteratorValue` | An iterator over a built-in iterable, as `list[Symbol.iterator]()` gives |
| `GeneratorValue` | What a generator function gives: an iterator (`next`, `return`, `throw`) that's also `IIterable` |
| `AsyncGeneratorValue` | What an async generator function gives: an async iterator whose `next`, `return` and `throw` give promises |
| `Builtins.TypedArrayValue`, `ArrayBufferValue`, `DataViewValue` | A typed array (its `Kind`, `Buffer`, `ByteOffset` and `Length`), the bytes it views, and a `DataView` |
| `Builtins.WeakRefValue`, `FinalizationRegistryValue` | A WeakRef and a FinalizationRegistry |
| `PromiseValue` | A promise: `IsPending`, `IsFulfilled`, `IsRejected` and `Result` tell a host how it settled. Prints as `Promise {1}`, `Promise {<pending>}` or `Promise {<rejected> Error: bad}` |
| `NativeFunction` | A function implemented in C#. Wrap a `Func<IValue, IReadOnlyList<IValue>, IValue>` (this, arguments) to give scripts your own functions |
| `BaseValue` | Base class for values with a prototype chain. Missing keys are looked up on `Prototype` |

`EventLoop` runs the jobs that promises and timers schedule (see [Promises and async functions](#promises-and-async-functions)): `UseTimers()` turns timers on, and `RunPendingJobs()` runs the jobs waiting on the current thread.

`Context` holds variables (`context["name"]`, `context.Add(name, value)`), the parent scope, the current `this` value and the `Return` value. `MakeConstant(name)` makes a variable read-only, as `const` does, so a host can give scripts values they can't reassign.

## Calling C# from scripts (`External`)

Put a .NET object into the context and scripts can use its public properties and methods:

```csharp
var builder = new StringBuilder();
var context = new Context();
context.Add("sb", ValueWrapper.Wrap(builder));

Parser.Parse<Block>("{ sb.Append(\"hi \"); sb.Append(42); return sb.Length; }").Run(context);
// builder.ToString() == "hi 42", context.Return == 5
```

- **`ValueWrapper.Wrap(object)` / `Unwrap(IValue)`** convert between .NET values and script values. Integral types become `IntegerValue`, `float`/`double` become `NumberValue`, strings, chars and bools map directly, and `DateTime`/`DateTimeOffset` become `DateValue`. Anything else is wrapped in an `ObjectWrapper`.
- **`ObjectWrapper`** exposes an object's public properties (read and write, with type checks and numeric conversion) and public methods. The members of each type are reflected once and cached.
- **`MethodWrapper`** represents every overload of a method. When called, it:
  - picks the best overload, preferring ones that need fewer optional parameters filled in;
  - breaks ties by specificity: `long` over `int` over `double` over `float` for integer arguments, more derived types over base types, `T` over `T?`;
  - converts the arguments, invokes the method and wraps the result (`void` methods return `undefined`);
  - throws if no overload fits or the call is ambiguous. If the method itself throws, that exception is rethrown as is;
  - doesn't yet support `params` arrays (neither separate arguments nor a list match them), `ref`/`out` parameters or generic methods.
- **A .NET method or property returning `null`** gives the script `null`.
- **Structs are copied when wrapped.** The script reads and changes its own copy, and the host's original isn't changed.
- **Calling with the wrong number or types of arguments** throws `No overload of 'Name' accepts N argument(s) of the given types`, which the script can catch.

`Prototypes` holds the wrapped prototype objects for each primitive kind (`Prototypes.String`, `Prototypes.Integer` and so on).

## Limitations

- Only the error constructors among the built-ins can be extended by a class.
- No wrapper objects (`new Number(5)` is `5`), and top-level variables aren't properties of `globalThis`.
- Object keys aren't converted to strings: `{1: 2}["1"]` is `undefined`, and `Object.keys({1: 2})` is `[1]`.
- Parameter defaults have no temporal dead zone of their own: `function f(a = b, b = 1)` reads an outer `b` (or is a `ReferenceError`) rather than complaining that `b` isn't initialised yet.
- A function declared in a block is scoped to that block, as in JavaScript's strict mode.
- An expression statement may start with `function` or `class` (`function () {};` runs rather than being a `SyntaxError`). The parser's lookahead works a token at a time, so it can't rule that out cheaply.
- Unknown private names (`this.#nope`) are reported when the code runs, not when it's parsed.
- `yield*` in an async generator delegates to ordinary iterables only, not to async iterators; and `for await` in an ordinary function is an error when it runs rather than when it's parsed.
- Syntax errors say where they are, but not what was expected there.
- No resizable `ArrayBuffer`s, `SharedArrayBuffer`, `Atomics` or `Float16Array`. `Intl` has only `NumberFormat`, `DateTimeFormat` and `Collator`, with the common options (see [Intl](#intl)).
- `yield` and `await` work in every statement, and in most expressions, but not inside `++` or `--`, `delete`, a tagged template, a destructuring pattern (in its defaults or assignment targets), `super[...]`'s key, `new`'s callee unless it's in brackets, or a class's `extends`, computed keys and fields. Using one there is a `SyntaxError` when the code runs. The rest of the function isn't affected.
- Generators and async functions run on a slower, resumable interpreter, but only for the statements and expressions that contain a `yield` or `await`; the rest of their bodies, and all other code, runs at the usual speed.

## Source layout

| Path | Contents |
|---|---|
| `Interpreter.cs` | `Run`, `Evaluate` and `Parse` entry points |
| `Interpreter.cs`, `Script.cs` | Parsing a program (with or without braces), with the semicolon put in before a `}` |
| `Patterns.cs` | Token patterns (`Identifier`, numbers, `String` and `SingleQuotedString`, the pieces of a template literal, and `LineEnd`), comments and the `Gap` skipped between tokens, and the keyword list |
| `ISourceNode.cs`, `IResolvable.cs`, `IExecutable.cs`, `IBlock.cs`, `IPostfix.cs`, `IFactor.cs`, `IAssignable*.cs` | The grammar's interface hierarchy |
| `Block.cs`, `Statement.cs`, `Return.cs`, `Declaration.cs`, `FunctionDeclaration.cs` | Statements (including `StatementEnd`, a `;` or line break), and generator and async function declarations |
| `Operators/Conversions.cs` | Converting objects to primitives |
| `Yield.cs` | `yield`, `yield*` and `await` |
| `Coroutines/` | The resumable interpreter that generators and async functions run on (`Resumable.*.cs`, with `Suspendable.cs` deciding which nodes need it), the async function driver, and the `EventLoop` |
| `Classes.cs` | Class declarations and expressions, class members, and how a class is made from them |
| `Private.cs` | Private names and the private members objects hold, `#x in obj`, `new.target` and static blocks |
| `AsyncIteration.cs` | `for await`, `import(...)` and `import.meta` |
| `New.cs` | `new`, `super(...)` and `super.name` |
| `Modules.cs` | `import` and `export`, the `ModuleLoader`, and module namespaces |
| `CallStack.cs` | The calls in progress, for errors' stack traces |
| `ControlFlow/` | `if`/`else`, `while`, `do`/`while`, `for`, `for…of`/`for…in` (`ForEach.cs`), `switch`, `break`, `continue`, `throw` and `try`/`catch`/`finally` |
| `ScriptException.cs` | The exception an uncaught `throw` raises, and the conversion of .NET exceptions to error objects |
| `Variable.cs`, `Brackets.cs`, `Call.cs`, `MemberAccess.cs`, `Index.cs`, `OptionalChaining.cs`, `TaggedTemplate.cs`, `Spread.cs`, `Parameters.cs`, `Destructuring.cs` | Basic and postfix expressions |
| `Constants/` | Literal nodes |
| `Operators/` | Operator nodes, one folder per kind, plus `CommaOperation.cs`, `KeywordOperations.cs` (`typeof`, `void`, `delete`, `in`, `instanceof`) and `Operations.cs` (runtime semantics) |
| `Initialisers/` | Function (including generator and async), arrow function, array, object (with its methods, getters and setters), regular expression and template literals |
| `Values/` | Runtime value types, including `NativeFunction` for functions written in C#, `ClassValue`, `GeneratorValue`, `AsyncGeneratorValue`, `PromiseValue`, `SymbolValue`, `BigIntValue`, `ProxyValue`, the weak collections, `ObjectOperations.cs` (what `Object` and `Reflect` share, proxies included), and `IIterable.cs`, the iterator protocol, which also steps through objects with a `[Symbol.iterator]` method |
| `Builtins/` | Built-in list, string, number, regular expression and date methods (`AddedMethods.cs` has the more recent ones), Map and Set, the error constructors, `Promise` and the timers, `Symbol`, `BigInt`, `Reflect` and `Proxy`, the iterator helpers (`IteratorHelpers.cs`), typed arrays (`BinaryData.cs`, `TypedArrayMethods.cs`), `Intl` (`IntlMethods.cs`), the URI functions, `structuredClone`, `WeakRef` and `FinalizationRegistry` (`WebMethods.cs`), and the `Math`, `Number`, `Object`, `Array`, `JSON`, `RegExp` and `Date` globals |
| `External/` | .NET interop: wrappers, method overload resolution, prototypes |
| `Context.cs` | Variable scope and return state |
| `Utility/` | Reflection helpers |
