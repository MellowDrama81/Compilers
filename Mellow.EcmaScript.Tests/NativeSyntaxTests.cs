using Mellow.EcmaScript.Syntax;

namespace Mellow.EcmaScript.Tests;

public class NativeSyntaxTests
{
    [Fact]
    public void ConstructorRulesChooseBetweenDivisionAndRegexAtTheSameOffset()
    {
        MultiplicativeSyntax division = Assert.IsType<MultiplicativeSyntax>(Parse<IExpressionSyntax>("a / /[\\/]/u"));
        Assert.Equal("/", division.Operator.Value);
        Assert.IsType<IdentifierSyntax>(division.Left);
        RegexLiteralSyntax regex = Assert.IsType<RegexLiteralSyntax>(division.Right);
        Assert.Equal(4, regex.Start);
        Assert.Equal(11, regex.End);
    }

    [Fact]
    public void ConstructorRulesScanTemplateContinuationsInTheirOwnGoal()
    {
        const string source = "\u0060head\u0024{value}middle\u0024{a / b}tail\u0060";
        TemplateSyntax template = Assert.IsType<TemplateSyntax>(Parse<IExpressionSyntax>(source));
        Assert.Equal("head", template.Parts.Head.Value);
        Assert.Equal("middle", template.Parts.Rest?.Part.Value);
        Assert.IsType<MultiplicativeSyntax>(template.Parts.Rest?.Substitution);
        Assert.Equal("tail", template.Parts.Rest?.Rest?.Part.Value);
        Assert.Equal(source.Length, template.End);
    }

    [Fact]
    public void ReturnLooksThroughCommentsForLineTerminators()
    {
        var body = Parse<StatementListSyntax<IStatementSyntax>>("return /* \u2028 */ /a/;");
        Assert.Null(Assert.IsType<ReturnStatementSyntax>(body.Previous?.Last).Expression);
        Assert.IsType<RegexLiteralSyntax>(Assert.IsType<ExpressionStatementSyntax>(body.Last).Expression);

        var sameLine = Parse<StatementListSyntax<IStatementSyntax>>("return /* no newline */ /a/;");
        Assert.IsType<RegexLiteralSyntax>(Assert.IsType<ReturnStatementSyntax>(sameLine.Last).Expression);
    }

    [Fact]
    public void InsertionDoesNotSplitACallThatCanContinueAcrossALineBreak()
    {
        var statements = ParseGoals.Script("f\r\n(x)");
        var expression = Assert.IsType<ExpressionStatementSyntax>(statements.Last);
        Assert.IsType<DirectInvocationSyntax>(expression.Expression);
        Assert.Null(statements.Previous?.Last);
    }

    [Fact]
    public void OperatorsUseSpecPrecedenceAndAssociativity()
    {
        AssignmentSyntax assignment = Assert.IsType<AssignmentSyntax>(Parse<IExpressionSyntax>("a = b = 1 + 2 * 3 ** 4 ** 5"));
        AssignmentSyntax nested = Assert.IsType<AssignmentSyntax>(assignment.Right);
        AdditiveSyntax addition = Assert.IsType<AdditiveSyntax>(nested.Right);
        MultiplicativeSyntax product = Assert.IsType<MultiplicativeSyntax>(addition.Right);
        PowerSyntax power = Assert.IsType<PowerSyntax>(product.Right);
        Assert.IsType<PowerSyntax>(power.Right);
        Assert.IsType<AdditiveSyntax>(Assert.IsType<AdditiveSyntax>(Parse<IExpressionSyntax>("a - b - c")).Left);

        SequenceSyntax sequence = Assert.IsType<SequenceSyntax>(Parse<IExpressionSyntax>("a, b ? c : d"));
        Assert.IsType<ConditionalSyntax>(sequence.Right);
        CoalesceSyntax coalesce = Assert.IsType<CoalesceSyntax>(Parse<IExpressionSyntax>("(a && b) ?? c ?? d"));
        Assert.IsType<CoalesceSyntax>(coalesce.Left);
        Assert.IsType<UnarySyntax>(Assert.IsType<PowerSyntax>(Parse<IExpressionSyntax>("2 ** -3")).Right);
    }

    [Theory]
    [InlineData("-2 ** 3")]
    [InlineData("a ?? b || c")]
    [InlineData("a && b ?? c")]
    [InlineData("f() = 1")]
    [InlineData("a?.b.c = 1")]
    [InlineData("++null")]
    [InlineData("a?.[i]++")]
    public void RejectsInvalidOperatorCompositionAndTargets(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>(source));

    [Theory]
    [InlineData("'use strict'; (eval) = 1")]
    [InlineData("'use strict'; arguments ??= 1")]
    [InlineData("'use strict'; ++arguments")]
    public void StrictAssignmentsRejectRestrictedIdentifiers(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Fact]
    public void ParsesCallArgumentsAndMemberChains()
    {
        const string source = "obj?.['key'](1, ...args,).class";
        MemberSyntax member = Assert.IsAssignableFrom<MemberSyntax>(Parse<IExpressionSyntax>(source));
        InvocationSyntax call = Assert.IsAssignableFrom<InvocationSyntax>(member.Target);
        Assert.Equal("class", member.Name?.Value);
        Assert.Equal(source.Length, member.End);
        Assert.True(Assert.IsAssignableFrom<MemberSyntax>(call.Callee).Optional);
        Assert.NotNull(call.Arguments.Items?.Previous);
        Assert.NotNull(call.Arguments.Items?.Last.Spread);
        Assert.IsType<AssignmentSyntax>(Parse<IExpressionSyntax>("(obj?.key).value = 3"));
        Assert.IsType<UpdateSyntax>(Parse<IExpressionSyntax>("obj[1]++"));
    }

    [Fact]
    public void CallsAcceptFunctionExpressionsAndObjectMethods()
    {
        var call = Assert.IsType<DirectInvocationSyntax>(Parse<IExpressionSyntax>(
            "assert.throws(TypeError, function callback() { throw error; })"));
        var callback = Assert.IsType<FunctionExpressionSyntax>(call.Arguments.Items?.Last.Value);
        Assert.Equal("callback", callback.Name?.Value);
        Assert.IsType<ThrowStatementSyntax>(callback.FunctionBody.Statements.Last);

        var obj = Assert.IsType<ObjectSyntax>(Parse<IExpressionSyntax>(
            "{[name](x) {return x}, get value() {return x}, set value(input) {x = input}}"));
        Assert.NotNull(obj.Properties[0].Method);
        Assert.Equal("get", obj.Properties[1].Method?.Accessor?.Value);
        Assert.Equal("set", obj.Properties[2].Method?.Accessor?.Value);
    }

    [Theory]
    [InlineData("({get value(argument) {}})")]
    [InlineData("({set value(...rest) {}})")]
    [InlineData("({set value(argument,) {}})")]
    [InlineData("({method(a, a) {}})")]
    [InlineData("if (test) let x")]
    [InlineData("if (test) { return 1 }")]
    [InlineData("try {}")]
    [InlineData("try {} catch ([x, x]) {}")]
    public void RejectsInvalidMethodOrControlGrammar(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Fact]
    public void BindsElseToNearestIfAndAllowsReturnsInNestedFunctionBodies()
    {
        var outer = Assert.IsType<IfSyntax<IScriptStatementSyntax>>(
            Assert.IsType<ScriptControlSyntax>(ParseGoals.Script("if (a) if (b) x; else y;").Last).Statement);
        var inner = Assert.IsType<IfSyntax<IScriptStatementSyntax>>(
            Assert.IsType<ScriptControlSyntax>(outer.Consequent).Statement);
        Assert.Null(outer.Alternate);
        Assert.NotNull(inner.Alternate);

        var function = Assert.IsType<FunctionDeclarationSyntax>(
            ParseGoals.Script("function f() { try { if (test) return 1 } catch ({x}) { return x } finally { clean() } }").Last);
        var guarded = Assert.IsType<TrySyntax<IStatementSyntax>>(
            Assert.IsType<FunctionControlSyntax>(function.Body.Last).Statement);
        Assert.Equal("x", Assert.Single(guarded.Handler!.Binding!.Identifiers).Value);
        Assert.IsType<ReturnStatementSyntax>(guarded.Handler.Body.Statements.Last);
        Assert.NotNull(guarded.Finalizer);
    }

    [Fact]
    public void NewAndCallBindAtDistinctPrecedenceLevels()
    {
        var bare = Assert.IsType<BareNewSyntax>(Parse<IExpressionSyntax>("new a.b"));
        Assert.IsType<MemberAccessSyntax>(bare.Callee);
        var call = Assert.IsType<DirectInvocationSyntax>(Parse<IExpressionSyntax>("new a()()"));
        Assert.IsType<NewWithArgumentsSyntax>(call.Callee);
        var member = Assert.IsType<MemberAccessSyntax>(Parse<IExpressionSyntax>("new a().b"));
        Assert.IsType<NewWithArgumentsSyntax>(member.Target);
        var nested = Assert.IsType<BareNewSyntax>(Parse<IExpressionSyntax>("new new a()"));
        Assert.IsType<NewWithArgumentsSyntax>(nested.Callee);
        Assert.IsType<NewWithArgumentsSyntax>(Parse<IExpressionSyntax>("new (a?.b)()"));
    }

    [Theory]
    [InlineData("new a?.b()")]
    [InlineData("new a?.()")]
    [InlineData("import()")]
    [InlineData("import(...args)")]
    [InlineData("import(a, b, c)")]
    [InlineData("new import(a)")]
    public void RejectsInvalidNewAndImportCalls(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>(source));

    [Fact]
    public void DynamicImportAcceptsOptionsAndCanContinueThroughACall()
    {
        var call = Assert.IsType<DirectInvocationSyntax>(Parse<IExpressionSyntax>(
            "import(source, {with: {type: 'json'}},).then(callback)"));
        var member = Assert.IsType<CallMemberAccessSyntax>(call.Callee);
        Assert.IsType<ObjectSyntax>(Assert.IsType<ImportCallSyntax>(member.Target).Options);
    }

    [Fact]
    public void TaggedTemplatesKeepInvalidCookedPartsAndFollowMemberOrCallExpressions()
    {
        var template = Assert.IsType<TemplateSyntax>(Parse<IExpressionSyntax>("\u0060literal\u0060"));
        Assert.Equal("literal", template.Parts.Head.Value);
        var tagged = Assert.IsType<CallTaggedTemplateSyntax>(Parse<IExpressionSyntax>("lookup()\u0060\\xG\u0060"));
        Assert.Null(tagged.Template.Head.Value);
        Assert.IsType<MemberTaggedTemplateSyntax>(Parse<IExpressionSyntax>("obj.tag\u0060text\u0060"));
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>("\u0060\\xG\u0060"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("a?.b\n\u0060text\u0060"));
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>("a?.\u0060text\u0060"));
    }

    [Fact]
    public void ArrowConciseBodiesDistinguishBlocksAndParenthesizedObjects()
    {
        var arrow = Assert.IsType<ArrowSyntax>(Parse<IExpressionSyntax>("({value}, ...rest) => ({value})"));
        Assert.Equal(2, arrow.Parameters.Parameters.Items.Count);
        Assert.IsType<ObjectSyntax>(Assert.IsType<ParenthesizedSyntax>(arrow.Expression).Inner);
        var withBody = Assert.IsType<ArrowSyntax>(Parse<IExpressionSyntax>("x => { return x }"));
        Assert.IsType<ReturnStatementSyntax>(withBody.Body?.Statements.Last);
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>("x\n=> x"));
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>("(x,x) => x"));
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>("(x=1) => { 'use strict'; return x }"));
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>("x => {'value': x}"));
    }

    [Fact]
    public void ClassicForUsesNoInInItsInitializerAndExplicitSeparators()
    {
        var script = ParseGoals.Script("for (var i = 0; i < a.length; i++) process(a[i])");
        var loop = Assert.IsType<ForSyntax<IScriptStatementSyntax>>(Assert.IsType<ScriptControlSyntax>(script.Last).Statement);
        Assert.NotNull(loop.Initializer.Declaration);
        Assert.IsType<RelationalSyntax>(loop.Test);
        Assert.IsType<UpdateSyntax>(loop.Afterthought);
        Assert.IsType<ExpressionStatementSyntax>(loop.Body);

        ParseGoals.Script("for (true ? '' in cond1() : cond2(); false; ) ;");
        ParseGoals.Script("for (var x = (key in obj);; ) {}");
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("for (key in obj;;) {}"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("for (test ? x : key in obj;;) {}"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("for (i = 0\ni < 2; i++) {}"));
    }

    [Fact]
    public void DoWhileAndWithFollowTheirGrammarRestrictions()
    {
        var script = ParseGoals.Script("do {} while (false) next()");
        var loop = Assert.IsType<WhileSyntax<IScriptStatementSyntax>>(
            Assert.IsType<ScriptControlSyntax>(script.Previous?.Last).Statement);
        Assert.True(loop.TestAfterBody);
        Assert.IsType<ExpressionStatementSyntax>(script.Last);
        Assert.IsType<WithSyntax<IScriptStatementSyntax>>(
            Assert.IsType<ScriptControlSyntax>(ParseGoals.Script("with (obj) f()").Last).Statement);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("'use strict'; with (obj) f()"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Module("with (obj) f()"));
    }

    [Fact]
    public void CollectionLiteralsPreserveElisionsAndComputedProperties()
    {
        ArraySyntax array = Assert.IsType<ArraySyntax>(Parse<IExpressionSyntax>("[,1,,...items,]"));
        Assert.Collection(array.Elements, slot => Assert.Null(slot.Argument),
            slot => Assert.IsType<NumericLiteralSyntax>(slot.Argument?.Value),
            slot => Assert.Null(slot.Argument),
            slot => Assert.NotNull(slot.Argument?.Spread));
        Assert.True(array.TrailingComma);
        Assert.Empty(Assert.IsType<ArraySyntax>(Parse<IExpressionSyntax>("[]")).Elements);

        ObjectSyntax obj = Assert.IsType<ObjectSyntax>(Parse<IExpressionSyntax>("{class: 1, [key]: value, foo, ...others,}"));
        Assert.Equal("class", obj.Properties[0].Name?.Name?.Value);
        Assert.IsType<IdentifierSyntax>(obj.Properties[1].Name?.Expression);
        Assert.IsType<IdentifierSyntax>(obj.Properties[2].Value);
        Assert.NotNull(obj.Properties[3].Spread);
        Assert.True(obj.TrailingComma);
    }

    [Fact]
    public void PlainAssignmentAcceptsNestedDestructuringPatterns()
    {
        var assignment = Assert.IsType<AssignmentSyntax>(Parse<IExpressionSyntax>("[, {a: x = 1}, ...tail] = values"));
        Assert.IsType<ArraySyntax>(assignment.Left);
    }

    [Theory]
    [InlineData("[...rest,] = items")]
    [InlineData("[...rest,, last] = items")]
    [InlineData("({ ...rest, x } = obj)")]
    [InlineData("({ ...{x} } = obj)")]
    [InlineData("([a]) = source")]
    [InlineData("[a] += source")]
    [InlineData("[1] = source")]
    public void RejectsInvalidDestructuringAssignments(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => Parse<IExpressionSyntax>(source));

    [Fact]
    public void ScriptAndModuleChooseSeparateConstructorGrammars()
    {
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("return 1"));
        var declaration = Assert.IsType<FunctionDeclarationSyntax>(ParseGoals.Script("function f() { return 1 }").Last);
        Assert.IsType<ReturnStatementSyntax>(declaration.Body.Last);

        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("import 'example';"));
        var import = Assert.IsType<ModuleImportSyntax>(ParseGoals.Module("import 'example';").Last);
        Assert.Equal("example", import.Specifier.Value);

        Assert.IsType<ExpressionStatementSyntax>(ParseGoals.Script("010").Last);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Module("010"));
        Assert.Null(ParseGoals.Script("<!-- ignored").Last);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Module("<!-- ignored"));
    }

    [Fact]
    public void DynamicFunctionParsesParameterAndBodyFragmentsSeparately()
    {
        DynamicFunctionSyntax function = ParseGoals.DynamicFunction("value = 1, {key}, ...rest", "return value + key");
        Assert.Equal(3, function.Parameters.Items.Count);
        Assert.NotNull(function.Parameters.Items[0].DefaultValue);
        Assert.Equal("key", Assert.Single(function.Parameters.Items[1].Binding.Identifiers).Value);
        Assert.NotNull(function.Parameters.Items[2].Rest);
        Assert.IsType<AdditiveSyntax>(Assert.IsType<ReturnStatementSyntax>(function.Body.Last).Expression);

        Assert.Equal(2, ParseGoals.DynamicFunction("x, x", "return x").Parameters.Items.Count);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.DynamicFunction("/*", "*/ ) {"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.DynamicFunction("", "#!mellow\nreturn 1"));
    }

    [Theory]
    [InlineData("value = 1", "'use strict'; return value")]
    [InlineData("x, x", "'use strict'; return x")]
    [InlineData("eval", "'use strict'; return 1")]
    [InlineData("[x], x", "return x")]
    [InlineData("[obj.key]", "")]
    [InlineData("...rest,", "")]
    public void DynamicFunctionRejectsInvalidBindingsAndStrictDirectives(string parameters, string body) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.DynamicFunction(parameters, body));

    [Fact]
    public void EvalAcceptsStrictnessFromItsCallerOrDirective()
    {
        Assert.IsType<ExpressionStatementSyntax>(ParseGoals.Eval("010", strictCaller: false).Last);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Eval("010", strictCaller: true));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Eval("'intro'; 'use strict'; 010", strictCaller: false));
        Assert.IsType<ExpressionStatementSyntax>(ParseGoals.Eval("'use stri\\x63t'; 010", strictCaller: false).Last);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Eval("return 1", strictCaller: false));
    }

    [Fact]
    public void DeclarationsUseBindingPatternsAndKeepTheirInitializers()
    {
        var script = ParseGoals.Script("let [first, ...rest] = values; var optional; const { key } = source");
        var declaration = Assert.IsType<VariableDeclarationSyntax>(script.Last);
        Assert.Equal("const", declaration.Keyword.Value);
        Assert.Equal("key", Assert.Single(Assert.Single(declaration.Declarations).Binding.Identifiers).Value);
        Assert.Null(Assert.Single(Assert.IsType<VariableDeclarationSyntax>(script.Previous?.Last).Declarations).Initializer);
    }

    [Theory]
    [InlineData("const missing")]
    [InlineData("var [name]")]
    [InlineData("let a, a")]
    [InlineData("let let")]
    [InlineData("'use strict'; var eval")]
    [InlineData("throw /* \u2028 */ value")]
    public void DeclarationsAndThrowCheckTheirEarlyConstraints(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Fact]
    public void UnicodeNamesAndTokenLocationsRetainOriginalSourceOffsets()
    {
        const string text = "#!mellow\r\n𐐀\\u{200d};\u2028";
        SourceText source = new SourceText(text, "example.js");
        var read = EcmaLexicalGrammar.Bind(source, annexB: false);
        Mellow.EcmaScript.Syntax.Token identifier = read(0, 0);
        Assert.Equal("𐐀\u200d", identifier.Value);
        Assert.True(identifier.ContainsEscape);
        Assert.True(identifier.LineBreakBefore);
        Assert.Equal(new SourcePosition(10, 2, 1), source.Span(identifier.Start, identifier.End).Start);
        Assert.Equal(TokenKind.Punctuator, read(identifier.End, 0).Kind);
        Assert.Equal(new SourcePosition(text.Length, 3, 1), source.Span(text.Length, text.Length).Start);
    }

    [Theory]
    [InlineData("08.5", false)]
    [InlineData("1.", false)]
    [InlineData("0x10n", true)]
    [InlineData("1_000", false)]
    public void NumbersConsumeTheirFullSpelling(string source, bool bigInt)
    {
        var token = EcmaLexicalGrammar.Bind(new SourceText(source, null), annexB: false)(0, 0);
        Assert.Equal(bigInt ? TokenKind.BigInt : TokenKind.Number, token.Kind);
        Assert.Equal(source.Length, token.End);
    }

    [Theory]
    [InlineData("0_1")]
    [InlineData("0b102")]
    [InlineData("1e_2")]
    [InlineData("0x_n")]
    [InlineData("1nvalue")]
    public void RejectsInvalidNumericSpelling(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => EcmaLexicalGrammar.Bind(new SourceText(source, null), annexB: false)(0, 0));

    [Theory]
    [InlineData("class C extends B { #x = 1; get #y(){ return this.#x } set #y(v){ this.#x = v } constructor(){ super() } read(o){ return #x in o } static { this.ready = true } }")]
    [InlineData("class C { #x; m() { return class D { m(o) { return o.#x } } } }")]
    [InlineData("function* g(){ yield 1; yield* values; return 3 }")]
    [InlineData("async function f(){ return await value }")]
    [InlineData("async function* f(){ yield await value }")]
    [InlineData("async function await() { return 1 }")]
    [InlineData("function* yield() {}")]
    [InlineData("async function* await() {}")]
    [InlineData("function* g() { (function yield() {}); (async function yield() {}) }")]
    [InlineData("async function f() { (function await() {}); (function* await() {}) }")]
    [InlineData("var yield = 1; yield")]
    [InlineData("class C { *items(){ yield 1 } static async *#values(){ yield await p } async read(){ return await super.read() } static async constructor(){} }")]
    [InlineData("({ *items(){ yield 1 }, async *values(){ yield await p }, async read(){ return await super.read() } })")]
    [InlineData("const f = async (x, {y}) => await x + y; const g = async value => { return await value }")]
    [InlineData("for (const [key, value] of entries) { print(key, value) }")]
    [InlineData("for ({ key: target.key } in first, second) {}")]
    [InlineData("async function process(){ for await (const x of source) { await use(x) } }")]
    [InlineData("async function process(){ for await (async of source) {} }")]
    [InlineData("for (var key = initial in source) {}")]
    [InlineData("class C { async *method({ arrow = () => {} } = {}) { yield arrow } }")]
    [InlineData("let [{ x = 1 }] = source; ({ x = 1 } = obj); for ({ x = 1 } of source) {}")]
    [InlineData("({ __proto__: first, '__proto__': second } = obj)")]
    public void ConstructorGrammarAcceptsClassesAndContextualFunctionOperators(string source) =>
        Assert.NotNull(ParseGoals.Script(source).Last);

    [Theory]
    [InlineData("class C { m(o) { if (false) o.#missing } }")]
    [InlineData("class C { #x; #x; }")]
    [InlineData("class C { get #x() {} static set #x(v) {} }")]
    [InlineData("class C extends (obj.#x) { #x; }")]
    [InlineData("class C { #x; m() { delete this.#x } }")]
    [InlineData("class C { value = () => arguments }")]
    [InlineData("class C { value = 010 }")]
    [InlineData("class C { static { return 1 } }")]
    [InlineData("class C { constructor() { super() } }")]
    [InlineData("class C extends B { method() { super() } }")]
    [InlineData("class C extends B { static constructor() { super() } }")]
    [InlineData("function* f(yield) {}")]
    [InlineData("(function* yield() {})")]
    [InlineData("(async function await() {})")]
    [InlineData("async function f() { async function await() {} }")]
    [InlineData("function* f() { yield\n*x }")]
    [InlineData("async function f() { function g() { return await x } }")]
    [InlineData("class C { async constructor(){} }")]
    [InlineData("class C { *constructor(){} }")]
    [InlineData("class C extends B { *items(){ super() } }")]
    [InlineData("({ async *values(x = await p){ yield x } })")]
    [InlineData("const f = async (await) => 1")]
    [InlineData("const f = (async\n x => x)")]
    [InlineData("const f = async (x, x) => x")]
    [InlineData("for await (const x of source) {}")]
    [InlineData("async function f(){ for await (let x in source) {} }")]
    [InlineData("for (async of source) {}")]
    [InlineData("for (const [x, x] of source) {}")]
    [InlineData("for (obj?.key of source) {}")]
    [InlineData("for (let x = 1 of source) {}")]
    [InlineData("'use strict'; for (var x = 1 in source) {}")]
    [InlineData("const o = { x = 1 }")]
    [InlineData("let { x = { y = 2 } } = obj")]
    [InlineData("({ [{ x = 1 }]: y } = obj)")]
    [InlineData("({ __proto__: null, '__proto__': null })")]
    [InlineData("({ get value() { 'use strict'; return { private }; } })")]
    [InlineData("function outer(){ 'use strict'; function inner(){ return 010 } }")]
    [InlineData("function outer(){ 'use strict'; with (value) {} }")]
    [InlineData("function outer(){ 'use strict'; delete value }")]
    [InlineData("import.meta")]
    public void ConstructorGrammarRejectsInvalidClassAndFunctionContexts(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Fact]
    public void ParseGoalsApplyModuleEvalAndDynamicFunctionContexts()
    {
        Assert.IsType<ImportMetaSyntax>(Assert.IsType<ExpressionStatementSyntax>(ParseGoals.Module("import.meta").Last).Expression);
        Assert.IsType<AwaitSyntax>(Assert.IsType<ExpressionStatementSyntax>(ParseGoals.Module("await f()").Last).Expression);
        Assert.NotNull(ParseGoals.Eval("obj.#x", new EvalSyntaxContext(PrivateNames: new[] { "x" })).Last);
        Assert.NotNull(ParseGoals.Eval("new.target", new EvalSyntaxContext(InFunction: true)).Last);
        Assert.NotNull(ParseGoals.Eval("super()", new EvalSyntaxContext(InDerivedConstructor: true)).Last);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Eval("arguments", new EvalSyntaxContext(InFieldInitializer: true)));

        var function = ParseGoals.DynamicFunction("x", "yield await x", FunctionFlavor.AsyncGenerator);
        Assert.Equal(FunctionFlavor.AsyncGenerator, function.Flavor);
        Assert.IsType<YieldSyntax>(Assert.IsType<ExpressionStatementSyntax>(function.Body.Last).Expression);
    }

    [Theory]
    [InlineData("outer: inner: while (check) { switch (key) { case 1: continue outer; default: break inner } }")]
    [InlineData("block: { if (condition) break block }")]
    [InlineData("switch (key) { case 0: default: break; case 1: value; }")]
    [InlineData("label: function f() {}")]
    [InlineData("while (true) { continue\nnext }")]
    [InlineData("if (false) { L: let\n x = 1; }")]
    [InlineData("switch (key) { case 1: function f() {} default: function f() {} }")]
    public void ConstructorGrammarAcceptsSwitchesAndJumpTargets(string source) =>
        Assert.NotNull(ParseGoals.Script(source).Last);

    [Theory]
    [InlineData("break;")]
    [InlineData("switch (key) { default: continue }")]
    [InlineData("switch (key) { default: break; default: break }")]
    [InlineData("outer: { continue outer }")]
    [InlineData("outer: while (true) { outer: break }")]
    [InlineData("outer: while (true) { function f() { break outer } }")]
    [InlineData("while (true) { class C { static { break } } }")]
    [InlineData("'use strict'; label: function f() {}")]
    [InlineData("while (true) label: function f() {}")]
    [InlineData("label: class C {}")]
    [InlineData("switch (key) { case 1: async function f(){} default: let f }")]
    [InlineData("switch (key) { case 1: let x; default: { var x; } }")]
    [InlineData("'use strict'; switch (key) { case 1: function f() {} default: function f() {} }")]
    [InlineData("let x; if (true) { var x; }")]
    [InlineData("function f(x) { let x; }")]
    [InlineData("for (let x of source) { if (true) { var x; } }")]
    public void ConstructorGrammarRejectsInvalidJumpTargetsAndLabels(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Fact]
    public void ModuleDeclarationsPreserveLocalBindingsExportsAndImportAttributes()
    {
        var module = ParseGoals.Module("""
            import fallback, { default as named, "remote-name" as local, } from "library" with { type: "json", };
            export { local as "public-name", fallback };
            export * as tools from "utilities" with { "mode": "test" };
            export default async function* stream() { yield await named; }
            export { stream };
            """).ToArray();

        var import = Assert.IsType<ModuleImportSyntax>(module[0]);
        Assert.Equal(new[] { "fallback", "named", "local" }, import.Bindings.Select(item => item.LocalName.Value));
        Assert.Equal("remote-name", import.Bindings[2].SourceName?.Value);
        Assert.Equal("json", Assert.Single(import.Request.Attributes).Value.Value);

        var exports = Assert.IsType<ModuleExportSyntax>(module[1]);
        Assert.Equal(new[] { "public-name", "fallback" }, exports.ExportedNames.Select(item => item.Value));
        Assert.Null(exports.Request);
        var reexport = Assert.IsType<ModuleExportSyntax>(module[2]);
        Assert.True(reexport.ExportAll);
        Assert.Equal("tools", Assert.Single(reexport.ExportedNames).Value);
        Assert.Equal("utilities", reexport.Request?.Specifier.Value);
        var defaultExport = Assert.IsType<ModuleExportSyntax>(module[3]);
        Assert.IsType<AsyncGeneratorFunctionExpressionSyntax>(defaultExport.DefaultDeclaration);
    }

    [Theory]
    [InlineData("import * as namespace from 'library'; export { namespace };")]
    [InlineData("export { value }; if (condition) { var value; }")]
    [InlineData("export { 'remote-name' as 'local-name', return as default } from 'remote';")]
    [InlineData("export default class Example {} export { Example };")]
    [InlineData("export default function () {}")]
    [InlineData("export default await import('external', { with: { type: 'json' } },);")]
    [InlineData("export default (function inner() {});")]
    [InlineData("import 'side-effects' with {}; export {} from 'empty'; export * from 'reexport';")]
    public void ConstructorGrammarAcceptsModuleDeclarations(string source) =>
        Assert.NotNull(ParseGoals.Module(source).Last);

    [Theory]
    [InlineData("import { item, item } from 'library';")]
    [InlineData("import item from 'library'; let item;")]
    [InlineData("import { default } from 'library';")]
    [InlineData("import * as arguments from 'library';")]
    [InlineData("import await from 'library';")]
    [InlineData("import 'library' with { type: 'json', 'type': 'json' };")]
    [InlineData("export * from 'library' with { type: true };")]
    [InlineData("export { missing };")]
    [InlineData("export { 'local' };")]
    [InlineData("export { return as value };")]
    [InlineData("export { '\\ud800' as name } from 'library';")]
    [InlineData("export * as duplicate from 'one'; export { item as 'duplicate' } from 'two';")]
    [InlineData("export default class {} export default 1;")]
    [InlineData("export default (function internalName() {}); export { internalName };")]
    [InlineData("export default 1, 2;")]
    [InlineData("if (true) { export default 1; }")]
    public void ConstructorGrammarRejectsInvalidModuleDeclarations(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Module(source));

    [Fact]
    public void ImportCallsAreExpressionsInScriptsAndModules()
    {
        var expression = Assert.IsType<ExpressionStatementSyntax>(ParseGoals.Script("import(specifier, options,)").Last);
        var import = Assert.IsType<ImportCallSyntax>(expression.Expression);
        Assert.Equal("specifier", Assert.IsType<IdentifierSyntax>(import.Specifier).Token.Value);
        Assert.Equal("options", Assert.IsType<IdentifierSyntax>(import.Options).Token.Value);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("import()"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("import(...arguments)"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("new import('module')"));
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script("export default 1;"));
    }

    [Theory]
    [InlineData("async\n(value) => value")]
    [InlineData("callback\n(value) => value")]
    [InlineData("value\n[0] => value")]
    public void AutomaticSemicolonInsertionCannotRewindAConsumedContinuation(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Fact]
    public void AutomaticSemicolonInsertionUsesTheOffendingTokenAndRestrictedProductions()
    {
        var call = Assert.IsType<ExpressionStatementSyntax>(Assert.Single(ParseGoals.Script("async\n(value)").ToArray()));
        Assert.IsType<DirectInvocationSyntax>(call.Expression);
        Assert.Equal(2, ParseGoals.Script("value\n++next").ToArray().Length);
        Assert.Equal(2, ParseGoals.Script("do {} while (false) call()").ToArray().Length);
    }

    [Theory]
    [InlineData("make() = 1")]
    [InlineData("++make()")]
    [InlineData("for (make() of items) {}")]
    public void AnnexBAllowsDirectCallTargetsInSloppyScripts(string source)
    {
        Assert.NotNull(ParseGoals.Script(source).Last);
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Module(source));
    }

    [Theory]
    [InlineData("make() &&= 1")]
    [InlineData("make?.() = 1")]
    [InlineData("({ value: make() = 1 } = obj)")]
    [InlineData("function f() { 'use strict'; make() = 1 }")]
    [InlineData("function f() { 'use strict'; ++arguments }")]
    public void CallTargetExtensionRespectsTargetKindAndStrictDirectives(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Theory]
    [InlineData(@"/(?<name>a)|(?<name>b)\k<name>/u")]
    [InlineData(@"/\k<\u{10400}>(?<𐐀>.)/")]
    [InlineData(@"/(?im-s:[a-z]{2,12}?)/")]
    [InlineData(@"/(?=a)*\x\k[\d-z]/")]
    [InlineData(@"/\p{Script_Extensions=Old_Persian}\p{Letter}\p{AHex}/u")]
    [InlineData(@"/[[\p{Script=Grek}]--[Α-Ω]]/v")]
    [InlineData(@"/[^\q{a|b}]/v")]
    [InlineData(@"/[^[\q{ab}]&&[a]]/v")]
    [InlineData(@"/\p{RGI_Emoji}/v")]
    public void RegExpLiteralGrammarAcceptsPatternProductions(string source) =>
        Assert.IsType<RegexLiteralSyntax>(Assert.IsType<ExpressionStatementSyntax>(ParseGoals.Script(source).Last).Expression);

    [Theory]
    [InlineData(@"/(missing/")]
    [InlineData(@"/a{123456789012345678901,123456789012345678900}/")]
    [InlineData(@"/(?i-i:a)/")]
    [InlineData(@"/(?=a)+/u")]
    [InlineData(@"/\2(a)/u")]
    [InlineData(@"/(?<name>a)(?<name>b)/")]
    [InlineData(@"/(?<name>a)\k<missing>/")]
    [InlineData(@"/\p{sc=old_persian}/u")]
    [InlineData(@"/\p{Alphabetic=True}/u")]
    [InlineData(@"/\p{RGI_Emoji}/u")]
    [InlineData(@"/\P{RGI_Emoji}/v")]
    [InlineData(@"/[z-a]/")]
    [InlineData(@"/[\d-z]/u")]
    [InlineData(@"/[^a\q{ab}]/v")]
    [InlineData(@"/[a&&b--c]/v")]
    [InlineData(@"/[a&&&b]/v")]
    public void RegExpLiteralGrammarReportsInvalidPatterns(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Theory]
    [InlineData("debugger\nnext()")]
    [InlineData("for (const item of items) let\n{ marker(); }")]
    [InlineData("while (active) let\nvalue = 1")]
    [InlineData("try {} catch (item) { var item; }")]
    [InlineData("function* g(){ for (yield ('item' in items); ; ) ; }")]
    public void StatementGrammarDistinguishesEmbeddedStatementsFromDeclarations(string source) =>
        Assert.NotNull(ParseGoals.Script(source).Last);

    [Theory]
    [InlineData("async function f(){ let\nawait 0; }")]
    [InlineData("function* f(){ let\nyield 0; }")]
    [InlineData("function* g(){ for (yield 'item' in items; ; ) ; }")]
    [InlineData("try {} catch (item) { let item; }")]
    [InlineData("try {} catch ({ item }) { if (active) { var item; } }")]
    public void StatementGrammarRejectsInvalidDeclarationsAndForHeads(string source) =>
        Assert.Throws<EcmaSyntaxException>(() => ParseGoals.Script(source));

    [Fact]
    public void PublicFrontendRetainsOriginalSourceSpansForEachParseGoal()
    {
        const string source = " \r\n  const item = 1; \n";
        EcmaSyntaxTree script = Mellow.Compilers.Parser.Parse<ScriptRoot>(source,
            new Mellow.Compilers.ParseOptions("example.js")).Tree;
        Assert.Equal(source.Length, script.Span.End.Offset);
        var declaration = script.Root.Children[^1];
        Assert.IsType<VariableDeclarationSyntax>(declaration.Value);
        Assert.Equal(new SourceSpan(new SourcePosition(5, 2, 3), new SourcePosition(20, 2, 18), "example.js"),
            script.SpanOf(declaration));

        EcmaSyntaxTree module = Mellow.Compilers.Parser.Parse<ModuleRoot>("export const item = 1;",
            new Mellow.Compilers.ParseOptions("example.mjs")).Tree;
        Assert.Equal("example.mjs", module.SpanOf(module.Root.Children[^1]).SourceName);
        Assert.Throws<ArgumentException>(() => module.SpanOf(declaration));

        EcmaSyntaxTree eval = EcmaScriptParser.ParseEval("'use strict'; let item;", sourceName: "eval");
        Assert.Equal(14, eval.SpanOf(eval.Root.Children[^1]).Start.Offset);
        Assert.Throws<EcmaSyntaxException>(() => EcmaScriptParser.ParseEval("010", strictCaller: true));
        Assert.Throws<EcmaSyntaxException>(() => Mellow.Compilers.Parser.Parse<EvalRoot>("010", new EvalParseOptions(true)));
        Assert.Throws<EcmaSyntaxException>(() => Mellow.Compilers.Parser.Parse<ScriptRoot>("'use strict'; 010"));
        Assert.Throws<EcmaSyntaxException>(() => Mellow.Compilers.Parser.Parse<ModuleRoot>("export { missing };"));

        var dynamic = EcmaScriptParser.ParseDynamicFunction("  x", "\n yield x", FunctionFlavor.Generator, "generator");
        Assert.Equal(3, dynamic.Parameters.Span.End.Offset);
        Assert.Equal(new SourcePosition(2, 2, 2), dynamic.Body.SpanOf(dynamic.Body.Root.Children[^1]).Start);
    }

    private static T Parse<T>(string text) => ParseGoals.Parse<T>(new SourceText(text, null), annexB: false);
}
