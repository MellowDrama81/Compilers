# Mellow.Script

A small JavaScript-like scripting language, built with [Mellow.Compilers](../Mellow.Compilers/README.md). It's both a usable language and the main example of how to define a grammar with that library. Every syntax node is a class with a `[Nonterminal]` constructor, and the same classes evaluate themselves at runtime.

## Running a script

The `Interpreter` class is the simplest entry point:

```csharp
using Mellow.Script;
using Mellow.Script.Values;

IValue result = Interpreter.Run(@"{
    // Recursive factorial
    function fact(n) {
        if (n <= 1) return 1;
        return n * fact(n - 1);
    }
    return fact(5);
}");                                                    // IntegerValue 120

IValue sum = Interpreter.Evaluate("(1 + 2) * 3");      // IntegerValue 9
```

`Run` returns the program's `return` value, or `undefined`. To give a script variables, or to read them afterwards, pass in a `Context`:

```csharp
Context context = new Context();
context.Add("limit", new IntegerValue(10));
Interpreter.Run("{ return limit * 2; }", context);     // IntegerValue 20
```

To keep a parsed program and run it several times, use `Interpreter.Parse` (or `Parser.Parse<Block>` directly) and call `Run(context)` on the result. Prefer the `Interpreter` methods to `Parser.Parse`: they add a trailing newline, which a `//` comment on the last line needs (see [Comments](#comments)).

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
| Expression | `expression;`, for example `a = 1;` or `f(x);` |
| Variable declaration | `var name;` or `var name = value;` |
| Return | `return value;` or `return;` |
| Function declaration | `function name(a, b) { ... }` (no `;` needed) |
| If | `if (condition) statement`, optionally followed by `else statement` |
| While | `while (condition) statement` |
| Do-while | `do statement while (condition);`. The body runs at least once, and `continue` skips to the condition check |
| For | `for (initialiser; condition; step) statement` |
| Break / continue | `break;` leaves the innermost loop or switch, and `continue;` skips to the next iteration of the innermost loop (in a `for`, the step still runs) |
| Labels | `label: statement`, with `break label;` and `continue label;` (see below) |
| Throw | `throw value;` (see [Exceptions](#exceptions)) |
| Try | `try { } catch (e) { }`, `try { } finally { }`, or `try { } catch (e) { } finally { }` |
| Switch | `switch (value) { case 1: ... break; case 2: case 3: ... default: ... }` (see below) |
| Empty | `;` |

- In `if (a) if (b) x; else y;` the `else` belongs to the inner `if`, as in C and JavaScript. The grammar enforces this with `IClosedBlock`/`IOpenBlock`, so the parse isn't ambiguous.
- All three parts of a `for` loop are required, and variables declared in the initialiser are scoped to the loop.
- Unlabelled `break` and `continue` affect the innermost loop. `break` also leaves a switch, while `continue` passes through it to the enclosing loop. Using either outside a loop throws `'break' outside a loop` (or `'continue'`). That includes inside a function called from a loop: a jump never crosses a function boundary.
- `return` exits all enclosing loops.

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
- The `case` expressions, which can be any expressions, are evaluated in order until one equals it. Equality is the language's `==`, so `1` matches `1.0`.
- If no case matches, execution starts at `default`, which can appear anywhere in the list (at most one per switch).
- From the starting clause, execution falls through into later clauses until a `break`, which leaves the switch. A labelled `break` goes to its label, passing through the switch.
- `continue` and `return` pass through to the enclosing loop or function.
- The whole switch body is a single scope.

### Expressions

From loosest to tightest binding. Each level is an interface deriving from the one above it:

| Level (interface) | Operators | Associativity |
|---|---|---|
| `IResolvable` | `=` `+=` `-=` `*=` `/=` `%=` `&=` `\|=` `^=` `<<=` `>>=` `&&=` `\|\|=`, `? :` | right |
| `ILogicalUnion` | `\|\|` | left |
| `ILogicalIntersection` | `&&` | left |
| `IBitwiseUnion` | `\|` | left |
| `IBitwiseDifference` | `^` | left |
| `IBitwiseIntersection` | `&` | left |
| `IEquality` | `==` `!=` | left |
| `IRelational` | `<` `>` `<=` `>=` | left |
| `IShift` | `<<` `>>` | left |
| `ISum` | `+` `-` | left |
| `IProduct` | `*` `/` `%` | left |
| `IUnary` | prefix `-` `+` `!` `~` | right |
| `IPostfix` | calls `f(a, b)`, member access `a.b`, indexing `a[i]` | left |
| `IFactor` | literals (including `[...]` and `{...}`), variables, `( expression )`, `function(a) { ... }` | |

This is the same order as C and JavaScript.

- `&&` and `||` short-circuit and always return a boolean.
- Arithmetic follows the usual numeric promotion: integer with integer gives an integer, and a number on either side gives a number (`1 + 1.5` is `2.5`).
- `+` concatenates when either side is a string or a character.
- `==` compares numbers by value (`1 == 1.0` is true), and other values with `Equals`.
- `<`, `>`, `<=` and `>=` work on numbers, strings (ordinal) and characters.
- Truthiness: `false`, `0`, `NaN`, `""`, `null` and `undefined` are falsy. Everything else is truthy.
- The runtime rules live in [Operators/Operations.cs](Operators/Operations.cs).

### Literals

| Literal | Example | Value type |
|---|---|---|
| Integer | `42` | `IntegerValue` (64-bit) |
| Number | `2.5`, `.5` | `NumberValue` (double) |
| String | `"hello"`, `"say \"hi\"\n"` | `StringValue` |
| Character | `'a'`, `'\n'` | `CharacterValue` |

Strings and characters support the escapes `\n`, `\r`, `\t`, `\b`, `\f`, `\v`, `\0` and `\uXXXX`. A backslash before any other character stands for that character, so `\"`, `\'` and `\\` give a quote, an apostrophe and a backslash.
| Boolean | `true`, `false` | `BooleanValue` |
| Null / undefined | `null`, `undefined` | `NullValue`, `UndefinedValue` |
| Array | `[1, "two", x + 3]`, `[]` | `ListValue` |
| Object | `{ name: "Ann", "full name": x, 1: true }`, `{}` | `ObjectValue` |

Array and object literals:
- Accept a trailing comma: `[1, 2,]`.
- Take object keys as a name, a string or an integer. Keywords must be quoted: `{ "if": 1 }`.
- Create a new value each time they're evaluated. Objects get no prototype, so they have only their own properties.
- Read and write elements with `a[i]`, `o.name` and `o["name"]`. Writing past the end of an array grows it (filling the gap with `null`), and `a.length = n` truncates or extends it. Setting an object property to `undefined` removes it.
- Can hold functions, and `this` refers to the object when a function is called as `o.method()`.

As in JavaScript, a statement that starts with `{` is a block: write `return {};`, `var o = {};` or `({ a: 1 }).a;` when you mean an object.

### Exceptions

```js
{
    var log = [];

    function parse(text) {
        if (text == "") throw { name: "ParseError", message: "empty input" };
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

- **`throw value;`** throws any value: a string, a number, or an object. By convention, errors are objects with a `message`.
- **`try`** needs a `catch`, a `finally`, or both. The catch binding is optional (`catch { ... }`), and it's scoped to the catch block.
- **`catch` catches runtime errors too**, as error objects `{ name, message }`:
  - the language's own errors have the name `"Error"`, for example `"x does not exist"` or `"f is not a function"`;
  - exceptions thrown by .NET methods called from the script keep their type name, for example `"ArgumentOutOfRangeException"`.
- **Throws unwind through everything:** function calls, callbacks passed to `map` and friends, and loops.
- **`finally`** always runs, after the `try` or `catch` block, including when they `return`, `break`, `continue` or throw. As in JavaScript:
  - a `return`, `break` or `continue` inside `finally` replaces whatever was pending, and silently discards a pending exception;
  - a `throw` inside `finally` replaces a pending exception.
- **An uncaught throw** reaches the host as a `ScriptException`. Its `Value` is the thrown value, and its `Message` is the value's `message` property if it has one, or else the value itself.
- **What can't be caught:** a stack overflow from runaway recursion ends the process, as it does for any .NET code.

### Built-in methods

Lists and strings have JavaScript's most common methods. They're called like any method, and they chain:

```js
var words = " The quick brown fox ".trim().toLowerCase().split(" ");
return words.filter(function(w) { return w.length > 3; }).map(function(w) { return w.toUpperCase(); }).join("-");
// "QUICK-BROWN"
```

| On | Methods |
|---|---|
| Lists (change the list) | `push(...items)`, `pop()`, `shift()`, `unshift(...items)`, `splice(start, deleteCount?, ...items)`, `reverse()`, `sort(compare?)` |
| Lists (return a new value) | `slice(start?, end?)`, `concat(...listsOrItems)`, `indexOf(x)`, `lastIndexOf(x)`, `includes(x)`, `join(separator = ",")` |
| Lists (take a callback) | `forEach`, `map`, `filter`, `find`, `findIndex`, `some`, `every`, `reduce(callback, initial?)` |
| Strings | `indexOf`, `lastIndexOf`, `includes`, `startsWith`, `endsWith`, `charAt`, `slice`, `substring`, `split`, `toUpperCase`, `toLowerCase`, `trim`, `trimStart`, `trimEnd`, `padStart`, `padEnd`, `repeat`, `replace`, `replaceAll`, `concat` |

Most of them behave as they do in JavaScript:
- `slice` and `splice` accept negative positions, counting back from the end.
- `push` and `unshift` return the new length.
- `pop` and `shift` return `undefined` when the list is empty.
- `replace` replaces only the first occurrence.
- Callbacks receive `(element, index, list)`, and `reduce` receives `(accumulator, element, index, list)`.
- `some`, `every`, `find` and `findIndex` stop at the first decisive element.
- String search arguments can be strings or characters (`"hello".indexOf('l')`).

The differences from JavaScript:
- **`sort()` with no comparer** orders values with the language's `<`: numbers numerically, strings ordinally. JavaScript compares everything as strings, so there `[10, 9].sort()` stays `[10, 9]`; here it's `[9, 10]`. The sort is stable.
- **`replace`, `replaceAll` and `split`** take plain strings. There are no regular expressions.
- **`s[i]`** gives a character (`'e'`), whereas `s.charAt(i)` gives a one-character string (`"e"`).

The methods are `NativeFunction`s defined in [Builtins/](Builtins/). To add one, add an entry to `ArrayMethods` or `StringMethods`.

### Numbers, Math and Object

Integers and numbers have two methods:

| Method | Example |
|---|---|
| `toFixed(digits = 0)` | `3.14159.toFixed(2)` is `"3.14"` |
| `toString(radix = 10)` | `255.toString(16)` is `"ff"`. A radix other than 10 needs a whole number |

`5.toFixed(2)` works without brackets, because `5.` isn't a number literal here (JavaScript needs `(5).toFixed(2)`).

There are also built-in globals, available in every script:

| Global | Members |
|---|---|
| `Math` | `PI`, `E`, `abs`, `sign`, `min`, `max`, `pow`, `floor`, `ceil`, `round`, `trunc`, `sqrt`, `cbrt`, `exp`, `log`, `log2`, `log10`, `sin`, `cos`, `tan`, `asin`, `acos`, `atan`, `atan2`, `hypot`, `random` |
| `Number` | `isInteger`, `isNaN`, `isFinite`, `parseInt`, `parseFloat`, `MAX_SAFE_INTEGER`, `MIN_SAFE_INTEGER`, `MAX_INTEGER`, `MIN_INTEGER`, `EPSILON`, `NaN`, `POSITIVE_INFINITY`, `NEGATIVE_INFINITY` |
| `Object` | `keys`, `values`, `entries`, `fromEntries`, `assign`, `hasOwn` |
| `JSON` | `parse`, `stringify` (see [JSON](#json)) |
| Functions | `parseInt(text, radix?)`, `parseFloat(text)`, `isNaN(value)`, `isFinite(value)` |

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

Where this language's separate integer and number types matter:
- **`Math.floor`, `ceil`, `round` and `trunc` return integers**, so the result can be used as an index: `list[Math.floor(i / 2)]`.
- **`Math.abs`, `min` and `max` keep their argument's type.** `Math.pow` keeps integers as integers unless the result overflows, in which case it falls back to a number.
- **`Number.MAX_INTEGER` and `MIN_INTEGER`** are the 64-bit integer limits. `MAX_SAFE_INTEGER` is JavaScript's 2⁵³ − 1.
- **Object keys** come back as they were written: `Object.keys({1: "one"})` is `[1]`, not `["1"]`.

The globals are read-only and shared by every script. `Math.PI = 3` throws `Math is read-only`. Assigning `Math = 1` throws too, but a script can declare its own variable with the same name (`var Math = ...`), which shadows the built-in. Name lookups only fall back to the globals when no enclosing scope declares the name.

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
- **.NET objects** from the host are converted by `System.Text.Json`: collections become arrays, dictionaries become objects, dates become ISO strings, and other objects become their public properties.

**`JSON.parse(text, reviver?)`** reads strict JSON, as JavaScript does: double quotes only, and no comments or trailing commas.
- Whole numbers become integers. `1.0`, `1e2` and numbers too big for 64 bits become numbers.
- Objects become ordinary objects that keep their key order. If a key appears twice, the last one wins.
- Invalid input throws an error whose message starts with `Invalid JSON:` and gives the position.
- The **`reviver`** is called as `(key, value)` for every value, innermost first, with the root under the key `""`. Whatever it returns replaces the value, and `undefined` removes a property.

### Identifiers and keywords

Identifiers start with a letter or `_`, followed by letters, digits or `_`. The keywords `var`, `function`, `return`, `if`, `else`, `while`, `do`, `for`, `break`, `continue`, `try`, `catch`, `finally`, `throw`, `switch`, `case`, `default`, `true`, `false`, `null` and `undefined` can't be used as names. They're removed from the identifier pattern with `Except` (see [Patterns.cs](Patterns.cs)).

`var`, `return`, `throw`, `case` and named `function` declarations must be followed by whitespace or a comment, and so must `else` and `do` unless a `{` follows them. That's how `variable`, `returnValue` and `elsewhere` stay ordinary names rather than reading as `var iable` or `return Value`. A consequence is that `return(x)` must be written `return (x)`.

### Scope and functions

- Each `Block` creates a new `Context` whose parent is the enclosing one. Lookups walk up the chain, then fall back to the [built-in globals](#numbers-math-and-object). Looking up an unknown name gives `undefined`.
- Assigning to an undeclared name throws `"<name> does not exist"`, and declaring a name twice in one scope throws `"<name> already declared"`.
- `return` stops every enclosing block and loop, and stores the value in `Context.Return`. A pending `break` or `continue` is held in `Context.Jump` the same way, until a loop consumes it.
- A function captures the scope it was defined in. When called, it binds its named parameters, plus an `args` list holding all the arguments, and returns the `return` value, or `null` if there isn't one.
- In `obj.method(x)`, `obj` is passed as `this`, and its members can be read by name inside the function.

## Values and runtime

Runtime values live in `Mellow.Script.Values` and all implement `IValue`, which supports equality and indexing by key (`value[key]`, which is what `a.b` and `a[i]` use).

| Type | Notes |
|---|---|
| `IntegerValue`, `NumberValue`, `StringValue`, `CharacterValue`, `BooleanValue` | Primitives. Strings support `.length`, `[index]` and the [built-in methods](#built-in-methods) |
| `NullValue.Instance`, `UndefinedValue.Instance` | Singletons |
| `ListValue` | Indexed list, with `length` and the [built-in methods](#built-in-methods). Prints as `[1, "a"]` |
| `ObjectValue` | Key/value object with a prototype. Keeps properties in the order they were added. Prints as `{a: 1}` |
| `NamespaceValue` | A read-only set of built-ins, such as `Math` |
| `FunctionValue` | A script function (`IFunction.Call(thisValue, arguments)`) |
| `NativeFunction` | A function implemented in C#. Wrap a `Func<IValue, IReadOnlyList<IValue>, IValue>` (this, arguments) to give scripts your own functions |
| `BaseValue` | Base class for values with a prototype chain. Missing keys are looked up on `Prototype` |

`Context` holds variables (`context["name"]`, `context.Add(name, value)`), the parent scope, the current `this` value and the `Return` value.

## Calling C# from scripts (`External`)

Put a .NET object into the context and scripts can use its public properties and methods:

```csharp
var builder = new StringBuilder();
var context = new Context();
context.Add("sb", ValueWrapper.Wrap(builder));

Parser.Parse<Block>("{ sb.Append(\"hi \"); sb.Append(42); return sb.Length; }").Run(context);
// builder.ToString() == "hi 42", context.Return == 5
```

- **`ValueWrapper.Wrap(object)` / `Unwrap(IValue)`** convert between .NET values and script values. Integral types become `IntegerValue`, `float`/`double` become `NumberValue`, and strings, chars and bools map directly. Anything else is wrapped in an `ObjectWrapper`.
- **`ObjectWrapper`** exposes an object's public properties (read and write, with type checks and numeric conversion) and public methods. The members of each type are reflected once and cached.
- **`MethodWrapper`** represents every overload of a method. When called, it:
  - picks the best overload, preferring ones that need fewer optional parameters filled in;
  - breaks ties by specificity: `long` over `int` over `double` over `float` for integer arguments, more derived types over base types, `T` over `T?`;
  - converts the arguments, invokes the method and wraps the result (`void` methods return `undefined`);
  - throws if no overload fits or the call is ambiguous. If the method itself throws, that exception is rethrown as is;
  - doesn't yet support `params` arrays, `ref`/`out` parameters or generic methods.

`Prototypes` holds the wrapped prototype objects for each primitive kind (`Prototypes.String`, `Prototypes.Integer` and so on).

## Limitations

- No `Error` constructor (throw plain objects), regular expressions, `Date`, or `toPrecision`/`toExponential` on numbers.
- `for` needs all three clauses.
- Keywords need whitespace after them (see [Identifiers and keywords](#identifiers-and-keywords)).
- Parse errors only report "Not complete", with no position.

## Source layout

| Path | Contents |
|---|---|
| `Interpreter.cs` | `Run`, `Evaluate` and `Parse` entry points |
| `Patterns.cs` | Token patterns (`Identifier`, `Number`, `String`, `Character`), comments and the `Gap` skipped between tokens, and the keyword list |
| `ISourceNode.cs`, `IResolvable.cs`, `IExecutable.cs`, `IBlock.cs`, `IPostfix.cs`, `IFactor.cs`, `IAssignable*.cs` | The grammar's interface hierarchy |
| `Block.cs`, `Statement.cs`, `Return.cs`, `Declaration.cs`, `FunctionDeclaration.cs` | Statements |
| `ControlFlow/` | `if`/`else`, `while`, `do`/`while`, `for`, `switch`, `break`, `continue`, `throw` and `try`/`catch`/`finally` |
| `ScriptException.cs` | The exception an uncaught `throw` raises, and the conversion of .NET exceptions to error objects |
| `Variable.cs`, `Brackets.cs`, `Call.cs`, `MemberAccess.cs`, `Index.cs` | Basic and postfix expressions |
| `Constants/` | Literal nodes |
| `Operators/` | Operator nodes, one folder per kind, plus `Operations.cs` (runtime semantics) |
| `Initialisers/` | Function, array and object literals |
| `Values/` | Runtime value types, including `NativeFunction` for functions written in C# |
| `Builtins/` | Built-in list, string and number methods, and the `Math`, `Number`, `Object` and `JSON` globals |
| `External/` | .NET interop: wrappers, method overload resolution, prototypes |
| `Context.cs` | Variable scope and return state |
| `Utility/` | Reflection helpers |
