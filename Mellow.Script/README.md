# Mellow.Script

A small JavaScript-like scripting language, built with [Mellow.Compilers](../Mellow.Compilers/README.md). It's both a real language under development and the main example of how to define a grammar with that library. Every syntax node is a class with a `[Nonterminal]` constructor, and the same classes evaluate themselves at runtime.

The language is **a work in progress**: some constructs parse but aren't wired into the grammar yet. See [Current status](#current-status) for what works today.

## Running a script

```csharp
using Mellow.Compilers;
using Mellow.Script;
using Mellow.Script.Values;

Block program = Parser.Parse<Block>("{ var a = 1; a += 2; return a; }");

Context context = new Context();
program.Run(context);

IValue result = context.Return;   // IntegerValue 3
```

To evaluate a single expression, parse it as an `IResolvable` and call `Resolve`:

```csharp
IResolvable expression = Parser.Parse<IResolvable>("(1 + 2) * 3");
IValue value = expression.Resolve(new Context());   // IntegerValue 9
```

Every node implements `ISourceNode`, which ignores whitespace, so spaces and newlines can go between any two tokens.

## Language

### Program structure

| Construct | Syntax | Class |
|---|---|---|
| Block | `{ statement... }` (at least one statement) | `Block` |
| Statement | `executable ;` | `Statement` |
| Nested block | `{ ... }` inside a block | `Block` |
| Return | `return expression` | `Return` |
| Variable declaration | `var name` | `Declaration` |
| Assignment | `target = expression` | `Assign` |
| Compound assignment | `+= -= *= /= %= &= \|= ^= <<= >>= &&= \|\|=` | `Operators/Assignment/*` |
| Function declaration | `function name(a, b) { ... }` | `FunctionDeclaration` |
| Function expression | `function(a, b) { ... }` | `FunctionInitialiser` |

Only things that do something can be statements: declarations, assignments, function declarations and `return`. A bare expression such as `1 + 2;` isn't a valid statement.

`var a = 1` works because `Declaration` is assignable: it's an `Assign` whose left side is a declaration.

### Literals

| Literal | Example | Value type |
|---|---|---|
| Integer | `42` | `IntegerValue` (64-bit) |
| Number | `2.5`, `.5` | `NumberValue` (double) |
| String | `"hello"` (`\"` escapes a quote) | `StringValue` |
| Character | `'a'` (backslash escapes allowed) | `CharacterValue` |
| Boolean | `true`, `false` | `BooleanValue` |
| Null / undefined | `null`, `undefined` | `NullValue`, `UndefinedValue` |

Identifiers start with a letter or `_`, followed by letters, digits or `_`.

### Operators

Expressions are layered by precedence using the interface hierarchy `IFactor : IProduct : ISum : IBitwiseDifference : IBitwiseUnion : IBitwiseIntersection : IResolvable`. Each binary operator takes its own level on the left and the next-higher level on the right, so they're left associative.

From tightest to loosest binding:

| Level (interface) | Operators |
|---|---|
| `IFactor` | literals, `( expression )` |
| `IProduct` | `*` `/` |
| `ISum` | `+` `-` |
| `IBitwiseDifference` | `^` |
| `IBitwiseUnion` | `\|` |
| `IBitwiseIntersection` | `&` |

Note that the bitwise operators bind in the **opposite order to C**: here `&` is the loosest. There are a few more quirks:

- `^` can't be chained (`1 ^ 2 ^ 3` doesn't parse), because `BitwiseXor` doesn't implement `IBitwiseDifference`.
- `<<` and `>>` take any expression on either side and aren't in the precedence chain yet.

Arithmetic follows the usual numeric promotion: integer with integer gives an integer, and a number on either side gives a number (`1 + 1.5` is `2.5`). `+` with a string on either side concatenates. The runtime rules are in [Operators/Operations.cs](Operators/Operations.cs).

### Scope and functions

- Each `Block` creates a new `Context` whose parent is the enclosing one. Lookups walk up the chain.
- Variables must be declared with `var` before you assign to them. Assigning to an undeclared name throws `"<name> does not exist"`, and declaring the same name twice in one scope throws `"<name> already declared"`.
- `return` stops the current block and every enclosing block, and stores the value in `Context.Return`.
- A function captures the `Context` it was defined in. When called, it binds its named parameters, plus an `args` list holding all the arguments, and returns the `return` value, or `null` if there isn't one.

## Current status

Checked by parsing and running each example:

| Works | Doesn't work yet |
|---|---|
| `1 + 2 * 3`, `(1 + 2) * 3`, `10 - 4 - 3` | Variables inside arithmetic: `return a + 1;` (`Variable` isn't an `IFactor`) |
| `2.5 * 2`, `"a" + "b"`, `6 & 3`, `1 << 2` | Unary operators in expressions: `-3 + 1`, `!x`, `~x` |
| `1 + 1.5`, `1 \| 2 & 3` | Chained xor: `1 ^ 2 ^ 3` |
| `{ return 1 + 2; }` | Logical operators: `true && false`, `a \|\| b` |
| `{ var a = 1; return a; }` | Ternary: `c ? 1 : 2` |
| `{ var a = 1; a += 2; return a; }` | Empty block `{}`, and functions with no parameters `function() {...}` |
| Nested blocks, function declarations and expressions | Calling functions, property access (`a.b`), indexing (`a[0]`) |
| | Expression statements (`1 + 2;`), control flow (`if`, `while`, `for`) |

Most of these are grammar wiring rather than missing runtime support. For example, `Operations.LogicalAnd` and `Negative` exist, but nothing connects them to the precedence chain yet. Fixing them is mostly a matter of making the node classes implement the right interfaces.

## Values and runtime

Runtime values live in `Mellow.Script.Values` and all implement `IValue`, which supports equality and indexing by key (`value[key]`).

| Type | Notes |
|---|---|
| `IntegerValue`, `NumberValue`, `StringValue`, `CharacterValue`, `BooleanValue` | Primitives |
| `NullValue.Instance`, `UndefinedValue.Instance` | Singletons |
| `ListValue` | Indexed list, with `length` |
| `ObjectValue` | Key/value object with a prototype |
| `FunctionValue` | A script function (`IFunction.Call(thisValue, arguments)`) |
| `BaseValue` | Base class for values with a prototype chain. Missing keys are looked up on `Prototype` |

`Context` holds variables (`context["name"]`, `context.Add(name, value)`), the parent scope, the current `this` value and the `Return` value.

## Calling C# from scripts (`External`)

`Mellow.Script.External` exposes .NET objects to scripts:

- **`ValueWrapper.Wrap(object)` / `Unwrap(IValue)`** convert between .NET values and script values. Integral types become `IntegerValue`, `float`/`double` become `NumberValue`, and strings, chars and bools map directly. Anything else is wrapped in an `ObjectWrapper`.
- **`ObjectWrapper`** wraps a .NET object. `Get(name)` returns a public property's value or a `MethodWrapper` for a public method, and `Set(name, value)` writes a public property. Property sets are type-checked, and integers and numbers are converted to the property's numeric type. The members of each type are reflected once and cached.
- **`MethodWrapper`** represents every overload of a method. `Call(thisValue, arguments)` handles the overloads like this:
  - picks the applicable overload, preferring ones that need fewer optional parameters filled in;
  - breaks ties by specificity: `long` over `int` over `double` over `float` for integer arguments, more derived types over base types, `T` over `T?`;
  - converts the arguments, fills in optional parameters with their defaults, invokes the method and wraps the result (`void` methods return `undefined`);
  - throws if no overload fits or the call is ambiguous. If the method itself throws, that exception is rethrown as is.
  - `params` arrays, `ref`/`out` parameters and generic methods aren't supported yet.

```csharp
var wrapper = new ObjectWrapper(new StringBuilder());
var append = (MethodWrapper)wrapper.Get("Append");
append.Call(wrapper, [new StringValue("hi")]);
```

`Prototypes` holds the wrapped prototype objects for each primitive kind (`Prototypes.String`, `Prototypes.Integer` and so on). Script syntax can't call any of this yet (see [Current status](#current-status)). For now it's used from C#.

## Source layout

| Path | Contents |
|---|---|
| `Patterns.cs` | Token patterns: `Identifier`, `Number`, `String`, `Character` |
| `ISourceNode.cs`, `IResolvable.cs`, `IExecutable.cs`, `IBlock.cs`, `IFactor.cs`, `IAssignable*.cs` | The grammar's interface hierarchy |
| `Block.cs`, `Statement.cs`, `Return.cs`, `Declaration.cs`, `FunctionDeclaration.cs`, `Variable.cs`, `Brackets.cs` | Statements and basic expressions |
| `Constants/` | Literal nodes |
| `Operators/` | Arithmetic, bitwise, logical, assignment, unary and ternary nodes, plus `Operations.cs` (runtime semantics) |
| `Initialisers/` | Function expressions |
| `Values/` | Runtime value types |
| `External/` | .NET interop: wrappers, method overload resolution, prototypes |
| `Context.cs` | Variable scope and return state |
| `Utility/` | Reflection helpers |
