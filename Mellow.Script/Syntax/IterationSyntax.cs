using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal sealed class ForSyntax<TStatement> : IIterationSyntax where TStatement : class
{
    [Nonterminal]
    public ForSyntax([Terminal("for")] Token keyword, [Terminal("(")] Token open,
        ForInitializerSyntax initializer, [Terminal(";")] Token firstSeparator,
        OptionalExpressionSyntax test, [Terminal(";")] Token secondSeparator,
        OptionalExpressionSyntax afterthought, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
    {
        EmbeddedStatement.Require(body);
        if (initializer.Declaration is { Keyword.Value: not "var" } declaration)
            DeclarationValidation.RequireNoVarConflicts(body, declaration.Declarations.SelectMany(item => item.Binding.Identifiers));
        Initializer = initializer;
        Test = test.Expression;
        Afterthought = afterthought.Expression;
        Body = body;
    }

    public ForInitializerSyntax Initializer { get; }
    public IExpressionSyntax? Test { get; }
    public IExpressionSyntax? Afterthought { get; }
    public TStatement Body { get; }
}

internal sealed class ForInitializerSyntax
{
    [Nonterminal]
    public ForInitializerSyntax() { }

    [Nonterminal]
    public ForInitializerSyntax([Terminal("for-expression-start")] Token start, IExpressionSyntax expression)
    {
        RequireNoIn(expression);
        Expression = expression;
    }

    [Nonterminal]
    public ForInitializerSyntax(DeclarationHeadSyntax declaration)
    {
        foreach (DeclaratorSyntax item in declaration.Declarations)
        {
            if (item.Initializer is not null) RequireNoIn(item.Initializer);
        }
        Declaration = declaration;
    }

    public IExpressionSyntax? Expression { get; }
    public DeclarationHeadSyntax? Declaration { get; }

    internal static void RequireNoIn(IExpressionSyntax expression)
    {
        switch (expression)
        {
            case PrivateInSyntax brand:
                throw new EarlySyntaxError("'in' requires parentheses in a classic for initializer",
                    brand.Operator.Start, brand.Operator.End);
            case BinarySyntax { Operator.Value: "in" } relationship:
                Token token = relationship.Operator;
                throw new EarlySyntaxError("'in' requires parentheses in a classic for initializer", token.Start, token.End);
            case BinarySyntax binary:
                RequireNoIn(binary.Left);
                RequireNoIn(binary.Right);
                break;
            case ConditionalSyntax conditional:
                // The consequent has its own +In grammar.
                RequireNoIn(conditional.Condition);
                RequireNoIn(conditional.Alternate);
                break;
            case ArrowSyntax { Expression: IAssignmentSyntax body }:
                RequireNoIn(body);
                break;
            case YieldSyntax { Value: IAssignmentSyntax value }:
                RequireNoIn(value);
                break;
        }
    }
}

internal interface IForEachSyntax : IIterationSyntax
{
    ICallSyntax? Target { get; }
}

internal sealed class ForEachSyntax<TStatement> : IForEachSyntax where TStatement : class
{
    [Nonterminal]
    public ForEachSyntax([Terminal("for")] Token keyword, [Terminal("(")] Token open,
        [Terminal("for-expression-start")] Token start, ICallSyntax target, [Terminal("in")] Token operation,
        IExpressionSyntax sequence, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
        : this(null, target, null, null, operation, sequence, body) { }

    [Nonterminal]
    public ForEachSyntax([Terminal("for")] Token keyword, [Terminal("(")] Token open,
        ForBindingSyntax binding, [Terminal("in")] Token operation, IExpressionSyntax sequence,
        [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
        : this(null, null, binding, null, operation, sequence, body) { }

    [Nonterminal]
    public ForEachSyntax([Terminal("for")] Token keyword, [Terminal("(")] Token open,
        [Terminal("annex-b-var")] Token declaration, IdentifierSyntax identifier, [Terminal("=")] Token equals,
        IAssignmentSyntax initializer, [Terminal("in")] Token operation, IExpressionSyntax sequence,
        [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
        : this(null, null, new ForBindingSyntax(declaration, new BindingSyntax(identifier)), initializer, operation, sequence, body)
        => ForInitializerSyntax.RequireNoIn(initializer);

    [Nonterminal]
    public ForEachSyntax([Terminal("for")] Token keyword, [Terminal("(")] Token open,
        [Terminal("for-of-expression-start")] Token start, ICallSyntax target, [Terminal("of")] Token operation,
        IAssignmentSyntax sequence, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
        : this(null, target, null, null, operation, sequence, body) { }

    [Nonterminal]
    public ForEachSyntax([Terminal("for")] Token keyword, [Terminal("(")] Token open,
        ForBindingSyntax binding, [Terminal("of")] Token operation, IAssignmentSyntax sequence,
        [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
        : this(null, null, binding, null, operation, sequence, body) { }

    [Nonterminal]
    public ForEachSyntax([Terminal("for")] Token keyword, [Terminal("await-keyword")] Token awaitKeyword,
        [Terminal("(")] Token open, [Terminal("for-await-expression-start")] Token start,
        ICallSyntax target, [Terminal("of")] Token operation, IAssignmentSyntax sequence,
        [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
        : this(awaitKeyword, target, null, null, operation, sequence, body) { }

    [Nonterminal]
    public ForEachSyntax([Terminal("for")] Token keyword, [Terminal("await-keyword")] Token awaitKeyword,
        [Terminal("(")] Token open, ForBindingSyntax binding, [Terminal("of")] Token operation,
        IAssignmentSyntax sequence, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
        : this(awaitKeyword, null, binding, null, operation, sequence, body) { }

    private ForEachSyntax(Token? awaitKeyword, ICallSyntax? target, ForBindingSyntax? binding,
        IAssignmentSyntax? initializer, Token operation, IExpressionSyntax sequence, TStatement body)
    {
        EmbeddedStatement.Require(body);
        if (target is not null) AssignmentTarget.RequireAssignment(target, allowCall: (operation.Flags & TokenFlags.AnnexB) != 0);
        if (binding is { Keyword.Value: not "var" })
            DeclarationValidation.RequireNoVarConflicts(body, binding.Binding.Identifiers);
        AwaitKeyword = awaitKeyword;
        Target = target;
        Binding = binding;
        Initializer = initializer;
        Operator = operation;
        Sequence = sequence;
        Body = body;
    }

    public Token? AwaitKeyword { get; }
    public ICallSyntax? Target { get; }
    public ForBindingSyntax? Binding { get; }
    public IAssignmentSyntax? Initializer { get; }
    public Token Operator { get; }
    public IExpressionSyntax Sequence { get; }
    public TStatement Body { get; }
}

internal sealed class ForBindingSyntax
{
    [Nonterminal]
    public ForBindingSyntax([Terminal("declaration-kind")] Token keyword, BindingSyntax binding)
    {
        Keyword = keyword;
        Binding = binding;
        bool lexical = keyword.Value != "var";
        bool strict = (keyword.Flags & TokenFlags.StrictContext) != 0;
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (Token identifier in binding.Identifiers)
        {
            if (strict) SyntaxDirectives.RequireStrictBinding(identifier);
            if (lexical && (identifier.Value == "let" || !names.Add(identifier.Value!)))
                throw new EarlySyntaxError("Invalid lexical declaration name", identifier.Start, identifier.End);
        }
    }

    public Token Keyword { get; }
    public BindingSyntax Binding { get; }
}

internal sealed class OptionalExpressionSyntax
{
    [Nonterminal]
    public OptionalExpressionSyntax() { }

    [Nonterminal]
    public OptionalExpressionSyntax(IExpressionSyntax expression) => Expression = expression;

    public IExpressionSyntax? Expression { get; }
}

internal sealed class WhileSyntax<TStatement> : IIterationSyntax where TStatement : class
{
    [Nonterminal]
    public WhileSyntax([Terminal("while")] Token keyword, [Terminal("(")] Token open, IExpressionSyntax test,
        [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body) : this(test, body, testAfterBody: false) { }

    [Nonterminal]
    public WhileSyntax([Terminal("do")] Token keyword,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body, [Terminal("while")] Token whileKeyword,
        [Terminal("(")] Token open, IExpressionSyntax test, [Terminal(")")] Token close,
        [Terminal("do-while-semicolon")] Token end) : this(test, body, testAfterBody: true) { }

    private WhileSyntax(IExpressionSyntax test, TStatement body, bool testAfterBody)
    {
        EmbeddedStatement.Require(body);
        Test = test;
        Body = body;
        TestAfterBody = testAfterBody;
    }

    public IExpressionSyntax Test { get; }
    public TStatement Body { get; }
    public bool TestAfterBody { get; }
}

internal interface IWithSyntax : IControlSyntax
{
    Token Keyword { get; }
}

internal sealed class WithSyntax<TStatement> : IWithSyntax where TStatement : class
{
    [Nonterminal]
    public WithSyntax([Terminal("with")] Token keyword, [Terminal("(")] Token open, IExpressionSyntax target,
        [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement body)
    {
        if ((keyword.Flags & TokenFlags.StrictContext) != 0)
            throw new EarlySyntaxError("'with' is forbidden in strict mode", keyword.Start, keyword.End);
        EmbeddedStatement.Require(body);
        Keyword = keyword;
        Target = target;
        Body = body;
    }

    public Token Keyword { get; }
    public IExpressionSyntax Target { get; }
    public TStatement Body { get; }
}
