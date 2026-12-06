# Mellow.Compilers

A parser library where **the grammar is your C# classes**. You don't write a grammar file or generate code. Each class with a `[Nonterminal]` constructor is a grammar rule, and the constructor's parameters are the rule's right-hand side, in order. Parsing a string gives you a fully built object tree, made by calling those constructors.

```csharp
public class Assignment
{
    [Nonterminal]
    public Assignment(Token<IdentifierPattern> name, [Literal("=")] Token equals, IExpression value) { ... }
}

Assignment result = Parser.Parse<Assignment>("x = 1 + 2");
```

Use `TokenGrammarParser.Parse<T>(ITokenSource)` when the grammar determines how the input should be tokenized. It discovers the same `[Nonterminal]` constructors. A parameter marked `[Terminal(name, lexicalGoal)]` asks the supplied token source to recognize that terminal at the current source offset. Different grammar paths can request different lexical goals at the same offset. Constructor invocation happens after choosing a successful parse, and a token source can represent virtual terminals such as inserted semicolons.

A root marked `[TokenGrammar(typeof(Definition))]` can also be parsed through `Parser.Parse<Root>(source)`. Its `ITokenGrammar<Root>` definition supplies the token source and context, along with optional validation and completion hooks. Pass `ParseOptions` when the grammar needs caller settings.

Use `RepeatedTokens<T>` for consecutive items or `SeparatedTokens<T, TSeparator>` for a nonempty list with a grammar-defined separator. `SourceMap` maps offsets to line and column, and `TokenTreeRanges` derives production ranges from the grammar's terminal ranges.

For source text, define ordered `LexicalRule` productions and pass them to `Tokenizer`. The tokenizer skips the grammar's whitespace and comments and reports whether trivia contains a line break. `LexicalReader` provides reusable scanning for identifiers, digit sequences, literals, and delimited text. `LexicalTokenSource` caches each read by offset and lexical goal and applies the grammar's terminal conditions.

Use `[GrammarContext(Enable = ..., Disable = ...)]` on a parameter to set or clear context flags for that part of a production. The parser passes those flags to the token source. Mellow.EcmaScript uses them for rules such as when `yield` is a keyword.

For a virtual token that should match only when no production can consume input at the current offset, set `TerminalMatch.OnlyAtOffendingToken`. Mellow.EcmaScript uses this for automatic semicolon insertion.

The project targets **.NET 10** and has no dependencies.

## Contents

- [Core ideas](#core-ideas)
- [Worked example: a calculator](#worked-example-a-calculator)
- [Parsing API](#parsing-api)
- [Constructor parameters](#constructor-parameters)
- [Lists](#lists)
- [Ignoring whitespace](#ignoring-whitespace)
- [Patterns (tokens)](#patterns-tokens)
- [Precedence and associativity](#precedence-and-associativity)
- [Ambiguity, costs and line breaks](#ambiguity-costs-and-line-breaks)
- [How it works](#how-it-works)
- [Limitations and gotchas](#limitations-and-gotchas)
- [Source layout](#source-layout)

## Core ideas

| Grammar concept | In Mellow.Compilers |
|---|---|
| Nonterminal / rule | A public constructor marked `[Nonterminal]` |
| Right-hand side of a rule | That constructor's parameters, in order |
| Alternatives (`A → B \| C`) | Several classes implementing the same interface or base class, or several `[Nonterminal]` constructors on one class |
| Terminal (fixed text) | A `Token` parameter marked `[Literal("text")]` |
| Terminal (pattern) | A `Token<TPattern>` parameter, where `TPattern` is a `Pattern` subclass |
| Repetition (`B+`) | An `IEnumerable<T>` or `Multiple<T>` parameter |
| Separated list (`B (, B)*`) | `[Separator(",")] IEnumerable<T>`, or `Multiple<T, TSeparator>` |
| Skipped input (whitespace, comments) | `[Ignore(typeof(TPattern))]`, or implementing `IIgnore<TPattern>` |

When you ask for type `T`, the parser looks for every **concrete type assignable to `T` that has at least one public `[Nonterminal]` constructor**. It searches all assemblies loaded in the current `AppDomain`. So a rule like `IExpression` can be satisfied by any class implementing `IExpression`, without listing the alternatives anywhere.

## Worked example: a calculator

This grammar parses and evaluates `+`, `-`, `*` and parentheses, with the usual precedence and left associativity:

```csharp
using Mellow.Compilers;
using Mellow.Compilers.Patterns;

[Ignore(typeof(WhitespacePattern))]                // whitespace is allowed between any two parameters
public interface IExpression { long Evaluate(); }  // lowest precedence: + and -
public interface ITerm : IExpression { }           // *
public interface IFactor : ITerm { }               // numbers and parentheses

public class Add : IExpression
{
    [Nonterminal]
    public Add(IExpression left, [Literal("+")] Token op, ITerm right) { Left = left; Right = right; }
    public IExpression Left { get; }
    public ITerm Right { get; }
    public long Evaluate() => Left.Evaluate() + Right.Evaluate();
}

public class Subtract : IExpression
{
    [Nonterminal]
    public Subtract(IExpression left, [Literal("-")] Token op, ITerm right) { Left = left; Right = right; }
    public IExpression Left { get; }
    public ITerm Right { get; }
    public long Evaluate() => Left.Evaluate() - Right.Evaluate();
}

public class Multiply : ITerm
{
    [Nonterminal]
    public Multiply(ITerm left, [Literal("*")] Token op, IFactor right) { Left = left; Right = right; }
    public ITerm Left { get; }
    public IFactor Right { get; }
    public long Evaluate() => Left.Evaluate() * Right.Evaluate();
}

public class Number : IFactor
{
    [Nonterminal]
    public Number(Token<IntegerPattern> digits) { Value = long.Parse(digits.Value); }
    public long Value { get; }
    public long Evaluate() => Value;
}

public class Parentheses : IFactor
{
    [Nonterminal]
    public Parentheses([Literal("(")] Token open, IExpression inner, [Literal(")")] Token close) { Inner = inner; }
    public IExpression Inner { get; }
    public long Evaluate() => Inner.Evaluate();
}
```

```csharp
Parser.Parse<IExpression>("1 + 2 * 3").Evaluate();   // 7
Parser.Parse<IExpression>(" (1 + 2) * 3 ").Evaluate(); // 9
Parser.Parse<IExpression>("10 - 4 - 3").Evaluate();   // 3  (left associative)
```

## Parsing API

`Parser` is in the `Mellow.Compilers` namespace.

```csharp
// One-shot: parse a whole string.
IExpression expression = Parser.Parse<IExpression>("1 + 2");

// Incremental: feed characters or chunks as they arrive, then read the result.
var parser = new Parser<IExpression>();
parser.Write("1 + ");
parser.Write('2');
IExpression result = parser.Read();
```

- `Read()` throws a `ParseException` if the input so far doesn't form a complete `T`, saying where:
  - **A syntax error** is reported at the first character that no way of parsing the input could take: `Not complete: unexpected ')' at line 2, column 7`. Once every parse path has died, later input is ignored.
  - **Input that's merely unfinished** is reported just after its last character that isn't whitespace: `Not complete: unexpected end of input at line 3, column 1`.

  The exception has `Index` (from 0), `Line` and `Column` (from 1; lines end at `\n`), `Character` (null at the end of the input) and `IsEndOfInput`. The message still starts with `Not complete`. There's no "expected one of" list yet.
- The **whole** input must match. Trailing text the grammar can't consume makes the parse fail. Leading and trailing whitespace is fine if whitespace is ignored (see below).
- A `Parser<T>` is single-use: keep writing to it, then read it once.

## Constructor parameters

Each parameter of a `[Nonterminal]` constructor is matched in order. What a parameter matches depends on its type and attributes:

| Parameter | Matches | Value passed in |
|---|---|---|
| `[Literal("while")] Token` | Exactly the text `while` | `Token` with `Value == "while"` |
| `[Keyword("while")] Token` | The word `while`, but not the start of a longer word such as `whilst` (see [Keywords](#keywords)) | `Token` with `Value == "while"` |
| `[Literal("+", NotFollowedBy = "+")] Token` | `+`, but not where `++` follows (see [Longest operators](#longest-operators)) | `Token` with `Value == "+"` |
| `Token<TPattern>` | Text matching pattern `TPattern` | `Token<TPattern>` |
| `[Pattern(typeof(TPattern))] Token` | Text matching pattern `TPattern` | `Token` |
| `SomeType` (class, interface or base class) | Any nonterminal assignable to `SomeType` | The constructed object |
| `IEnumerable<T>` or `Multiple<T>` | One or more `T` | `Multiple<T>` |
| `[Separator(",")] IEnumerable<T>` | One or more `T`, separated by `,` | `Multiple<T, Token>` |
| `Multiple<T, TSeparator>` | One or more `T`, separated by `TSeparator` nonterminals | `Multiple<T, TSeparator>` |

A `Token` records the matched text (`Value`), the character offset where it started (`Index`), and its `Line` and `Column` (counting from 1). It's common to keep literal tokens as properties, for example so that error messages or stack traces can report where an operator or call was.

`[Literal]` and `[Pattern]` also work on list parameters, where they apply to each item. For example, `[Literal("!")] IEnumerable<Token>` matches `!!!`.

A plain `Token` parameter with neither attribute is an error ("Invalid Token parameter"). The parser can't know what text it should match.

## Lists

`IEnumerable<T>` and `Multiple<T>` parameters match **one or more** items. An empty list doesn't match, so if a construct can be empty, give it a second `[Nonterminal]` constructor (or class) without the list.

```csharp
public class NumberList : IIgnore<WhitespacePattern>
{
    [Nonterminal]
    public NumberList([Literal("[")] Token open, [Separator(",")] IEnumerable<Number> numbers, [Literal("]")] Token close)
    {
        Numbers = numbers.ToList();
    }

    // [] would need its own constructor:
    // [Nonterminal] public NumberList([Literal("[")] Token open, [Literal("]")] Token close) { Numbers = new(); }

    public List<Number> Numbers { get; }
}

Parser.Parse<NumberList>("[1, 2, 3]");  // Numbers = 1, 2, 3
```

Separated lists don't accept a trailing separator: `[1, 2,]` doesn't match.

`Multiple<T>` is the concrete type you receive, and it implements `IEnumerable<T>`. Declare the parameter as `IEnumerable<T>` unless you need the concrete type. A `Multiple<T, TSeparator>` also has `Separators`, the separators between the items, in order. That's useful when they carry meaning, like the `+` and `-` between terms.

## Ignoring whitespace

By default every character must be matched. To allow whitespace (or comments, or anything else described by a pattern) between parameters, do one of the following:

```csharp
[Ignore(typeof(WhitespacePattern))]                    // on a class, interface or constructor
public interface IExpression { ... }

public interface ISourceNode : IIgnore<WhitespacePattern> { }   // or implement IIgnore<TPattern>
```

- The attribute is picked up from the class, **any interface it implements**, and the constructor itself. A common approach is to put it on one root interface that every node implements.
- Several patterns can be ignored at once: `[Ignore(typeof(WhitespacePattern), typeof(CommentPattern))]`.
- Ignored text may appear before the first parameter, between parameters, after the last one, and between list items and separators.
- Ignoring is applied **per rule**. Inside a token (a literal or pattern), no characters are skipped.
- **An ignored pattern can end anywhere it's complete.** There's no longest-match rule, so a line comment defined as `"//"` followed by any characters could stop early, and the rest of the line would be parsed as code. Make such patterns end with something definite: include the newline in a line comment (`Sequence("//", Repeat(Not('\n')).Optional(), '\n')`), and the closing `*/` in a block comment. See [Mellow.EcmaScript's patterns](../Mellow.EcmaScript/Patterns.cs).

## Patterns (tokens)

A pattern describes the text of one token. To define one, derive from `Pattern` (or `SequencePattern` / `AnyPattern`) and give it a **public parameterless constructor**:

```csharp
using Mellow.Compilers.Patterns;
using Mellow.Compilers.Rules;

public class HexPattern : SequencePattern
{
    public HexPattern() : base("0x", Repeat(Any(Digit, Character(Rule.Any('a','b','c','d','e','f','A','B','C','D','E','F'))))) { }
}

public class Hex
{
    [Nonterminal]
    public Hex(Token<HexPattern> token) { Value = Convert.ToInt64(token.Value[2..], 16); }
    public long Value { get; }
}

Parser.Parse<Hex>("0x1F").Value;  // 31
```

### Built-in patterns

| Class | Matches |
|---|---|
| `IntegerPattern` | One or more digits |
| `DecimalPattern` | Optional digits, `.`, then digits (`1.5`, `.5`) |
| `NumberPattern` | `IntegerPattern` or `DecimalPattern` |
| `WhitespacePattern` | One or more whitespace characters |

### Building blocks

These are static members of `Pattern`, so you can use them unqualified inside a pattern class:

| Member | Meaning |
|---|---|
| `Literal("abc")` | The exact text |
| `Sequence(a, b, ...)` / `a.Then(b)` | `a` followed by `b` |
| `Any(a, b, ...)` / `a.Or(b)` | Either alternative |
| `Repeat(a)` / `a.Repeat()` | **One or more** `a` |
| `Optional(a)` / `a.Optional()` | Zero or one `a`. Use `a.Repeat().Optional()` for zero or more |
| `Character('x')`, `Character(rule)` | A single character, matched exactly or by a `Rule` |
| `Letter`, `Digit`, `LetterOrDigit`, `WhitespaceCharacter`, `Wildcard` | A single character of that class (`Wildcard` matches anything) |
| `Letters`, `Digits`, `LettersOrDigits`, `Whitespace`, `Wildcards` | One or more of the above |
| `Not(rule, ...)` | A single character matching none of the given rules |
| `a.Except(b)` / `Except(a, b)` | Text matching `a` but not `b`, for example identifiers that aren't keywords |

Implicit conversions keep patterns short: a `char` becomes `Character`, a `string` becomes `Literal`, a `Rule` becomes a single-character pattern, and a `Pattern[]` becomes `Any`.

**Rules** (`Mellow.Compilers.Rules`) are single-character predicates: `Rule.Character('x')`, `Rule.Letter`, `Rule.Digit`, `Rule.LetterOrDigit`, `Rule.Whitespace`, `Rule.Wildcard`, `Rule.Any(...)` and `Rule.Not(...)`. A `char` converts to a `Rule` implicitly.

Examples from [Mellow.EcmaScript](../Mellow.EcmaScript/Patterns.cs):

```csharp
public class Identifier : SequencePattern
{
    public Identifier() : base(Any('_', Letter), Repeat(Any('_', Letter, Digit)).Optional()) { }
}

public class String : SequencePattern
{
    public String() : base('"', Any(Not('"'), "\\\"").Repeat().Optional(), '"') { }
}
```

### Keywords

A grammar with keywords needs two things.

**1. Match keywords with `[Keyword]`, not `[Literal]`.** There's no tokenizer and no longest-match rule: the parser tries every way of splitting the input. With `[Literal("var")] Token, Token<Identifier> name`, the start of `variable` matches as `var` followed by the name `iable`. That parse is valid, so the input is ambiguous, and which reading wins is arbitrary. `[Keyword("var")]` matches `var` only as a whole word: the next character mustn't be a letter, digit or `_`, and nor may the one before it, so the `in` of `asin` isn't read as a keyword `in`.

```csharp
[Nonterminal]
public Declaration([Keyword("var")] Token var, Token<Identifier> name) { ... }
```

`var x`, `var/* c */x`, `return(x)` and a keyword at the very end of the input all work, and `variable` and `returnValue` stay names. If other characters can continue a word in your language, list them: `[Keyword("var", "$")]`.

This works even though the parser reads one character at a time and can't look ahead. A keyword completes *on condition*: the rule that reads it carries on, but each path it starts is checked against the next character and dropped if the condition fails. A rule that ends with a keyword passes the condition up to the rule containing it, so `break` at the end of a statement is covered too.

**2. Exclude keywords from identifiers.** Otherwise `true` matches both a `true` literal and a variable named `true`, and which one wins is arbitrary. Use `Except`:

```csharp
public class Identifier : Pattern
{
    public Identifier() : base(
        Sequence(Any('_', Letter), Repeat(Any('_', Letter, Digit)).Optional())
            .Except(Any("var", "if", "else", "true", "false"))) { }
}
```

`Except` removes exact matches only, so `iffy` and `variable` are still identifiers.

### Longest operators

The same lack of a tokenizer means operators don't follow JavaScript's longest-match rule either. If a grammar has both `a + +b` (addition and unary plus) and `a++` (increment), then `a+++b` can be read as `a++ + b` or `a + ++b`, and which wins is arbitrary. `NotFollowedBy` on a literal rules a reading out: the literal only completes if the next character isn't one of those given.

```csharp
public Add(IExpression left, [Literal("+", NotFollowedBy = "+")] Token op, ITerm right) { ... }
```

Now `a+++b` can only be `a++ + b`, and `a + +b` (with a space) still works. Like a keyword, the literal completes on condition. It only works on `[Literal]` `Token` parameters.

## Precedence and associativity

Precedence and associativity come from the **types** of the parameters:

- Make one interface per precedence level, with **higher-precedence levels deriving from lower ones** (`IFactor : ITerm : IExpression`). Then anything of higher precedence can stand wherever a lower one is expected.
- For a **left-associative** binary operator at level `L`, take `L` on the left and the next-higher level on the right: `Add(IExpression left, "+", ITerm right)`.
- For a **right-associative** operator, swap them: `Power(IFactor left, "^", IPower right)`.
- To reset precedence, ask for the lowest level again inside a bracket: `Parentheses("(", IExpression, ")")`.

Left recursion (`Add` starting with `IExpression`) is fine, as the calculator example shows.

## Ambiguity, costs and line breaks

Grammars should usually be unambiguous: when input can be read more than one way, which reading wins is otherwise arbitrary. Some languages resolve an ambiguity with a preference instead, and `Cost` expresses that:

```csharp
public class StatementEnd
{
    [Nonterminal] public StatementEnd([Literal(";")] Token semicolon) { }

    // A line break can end a statement too, but costs more, so it's only read that way when nothing cheaper fits.
    [Nonterminal(Cost = 1)] public StatementEnd(Token<LineBreakPattern> lineBreak) { }
}
```

- **The reading whose rules add up to the lowest cost wins.** A rule's cost counts once for each time the reading uses it; most rules cost 0. Between readings that cost the same, which wins is still arbitrary.
- So a costly rule acts as a fallback. Mellow.EcmaScript uses this for JavaScript's semicolon insertion (above), and to prefer a function declaration to a named function expression where both fit.
- Costs only affect which reading is chosen, not what's accepted: input the grammar accepts with a costly rule is still accepted.

`[SameLine]` on a parameter says it must start on the line the previous parameter ended on, whatever the ignored text allows in between:

```csharp
[Nonterminal] public Return([Keyword("return")] Token keyword, [SameLine] IExpression value) { ... }
```

The check is on the parameter's first character that isn't whitespace, against the last character before it that isn't whitespace, so neither a rule's trailing whitespace nor its own leading whitespace can hide a line break. A comment counts as part of the line it's on.

## How it works

A rough picture, useful when debugging:

- `Parser<T>.Write(char)` feeds **one character at a time** to a tree of parsers. `ClassParser` tries each `[Nonterminal]` constructor (a class with just one is parsed by its `ConstructorParser` directly), `TypeParser` tries each implementation of an interface, `ConstructorParser` works through the parameters, `TokenParser` runs a pattern matcher, and `MultipleParser` handles lists.
- Every alternative is tracked **in parallel**. Each parser is `Valid` (could still match), `Complete` (matches the input so far) or `Invalid` (dropped).
- Parsers are cached per (type, start position). That sharing is what makes left recursion terminate.
- A parser is only created if it can take the character in front of it (`FirstCharacters`): a rule can start with a character if a chain of first parameters, or something the rule ignores, leads to a token that accepts it. Most parsers would otherwise die on their first character; after an operand, for instance, every operator that could follow it starts a path. A parser that goes invalid is dropped from its parent for good.
- Left recursion makes the parser graph cyclic, so after each character the statuses are **settled** as a least fixpoint (`ParserContext.SettleStatuses`). Every parser written for that character starts at `Invalid`, and statuses are raised until nothing changes. This keeps results independent of traversal order, and lets cycles with nothing real behind them die.
- A completion can be **conditional** on the next character (`BaseParser.Lookahead`), as a `[Keyword]`'s is. The paths that follow it carry the condition as a guard, which is checked on their first character. A rule reports the condition of the alternative it would read, and prefers an unconditional one, so the value read always matches the guard.
- When two paths through a rule reach the same cached child parser at the same point, only one is kept: the one that has cost less so far, or the first. For example, whitespace after a statement could belong to the statement or to the enclosing block. This is how Earley-style parsers merge states, and it keeps the number of live parsers constant instead of doubling with each ambiguity.
- Each parser can report the **cost** of the alternative it would read (`BaseParser.Cost`), worked out at most once per character, as its lookahead is. A path records what it has cost so far when it moves on to its next parameter, since the child it read keeps changing afterwards.
- Reflection results (implementations of each type, constructors, parameter attributes) are cached in thread-safe caches. Loading an assembly clears the implementation cache.
- Patterns compile to immutable **matchers** (`Mellow.Compilers.Matchers`). Each character produces a new matcher state, much like stepping a non-deterministic automaton.
- `Read()` takes the cheapest complete alternative (the first, if they cost the same) and calls the constructors bottom-up with the parsed values. Each parser remembers the value it read until the next character, because every rule that could continue from a completed child reads that child.

## Limitations and gotchas

- **Implementations must be loaded.** The search for implementations covers assemblies already loaded in the `AppDomain`. If your grammar types live in an assembly nothing has touched yet, they won't be found. The search is also global, so any loaded class implementing your interface becomes part of the grammar.
- **Ambiguity is resolved arbitrarily**, unless costs decide it (see [Ambiguity, costs and line breaks](#ambiguity-costs-and-line-breaks)). If the input can be parsed more than one way at the same cost, the first complete alternative found wins, and that order depends on reflection order. Design grammars to be unambiguous, or give the less likely reading a cost.
- **Error reporting is basic.** A failed parse says where it failed (see [Parsing API](#parsing-api)), but not what was expected there.
- **Lists need at least one item**, and separated lists don't accept trailing separators (see [Lists](#lists)).
- **Open generic rules** are supported: a generic class that implements a generic interface is closed over the requested type's arguments.
- **Constructors run during parsing.** A node is built each time its sub-parse completes, which can be several times for different prefixes of the input. Keep constructors cheap and free of side effects, and don't change the nodes they're given: one node can be handed to several alternatives that are still being tried. Do validation and evaluation later, on the finished tree.
- **Performance** is linear in input length for the grammars tested, but the constant is large: Mellow.EcmaScript parses about 12,000 characters per second, with roughly 330 parser steps per character.
- Parsing is thread-safe in the sense that separate `Parser<T>` instances can run concurrently. A single `Parser<T>` isn't thread-safe.

## Source layout

| Folder / file | Contents |
|---|---|
| `Parser.cs` | Public entry points `Parser.Parse<T>` and `Parser<T>` |
| `NonterminalAttribute`, `LiteralAttribute`, `PatternAttribute`, `SeparatorAttribute`, `IgnoreAttribute`, `IIgnore<T>` | Grammar annotations |
| `Token.cs`, `Multiple.cs` | Values handed to your constructors |
| `Patterns/` | `Pattern` base class and built-in patterns |
| `Rules/` | Single-character rules |
| `Matchers/` | Character-by-character matcher state machines behind patterns |
| `Parsers/` | The parser tree: type, class, constructor, token and list parsers |
| `Chains/` | Small immutable linked lists used to accumulate parsed values |
| `Utility/` | Reflection helpers (finding implementations, resolving generics) |
