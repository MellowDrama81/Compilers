using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    private Completion ExecuteFunctionDeclaration(FunctionDeclarationSyntax declaration, Frame frame)
    {
        if (frame.LegacyBlockFunctions?.Contains(declaration) == true)
        {
            string name = declaration.Name.Value!;
            frame.Variable.Set(name, frame.Lexical.Get(name), strict: false);
        }
        return default;
    }

    private Frame InstantiateLegacyBlockFunctions(object[] statements, Frame frame, bool eval,
        IReadOnlyCollection<string>? parameters, IEnumerable<string> regularDeclarations)
    {
        if (frame.Strict) return frame with { LegacyBlockFunctions = null };
        HashSet<string> blocked = LexicalNames(statements).Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        if (parameters is not null) blocked.UnionWith(parameters);
        if (eval)
            for (EnvironmentRecord? scope = frame.Lexical; !ReferenceEquals(scope, frame.Variable); scope = scope!.Outer)
                if (scope is not null && !scope.IsCatchEnvironment)
                    blocked.UnionWith(scope.OwnBindingNames);

        HashSet<string> declared = regularDeclarations.ToHashSet(StringComparer.Ordinal);
        HashSet<FunctionDeclarationSyntax> copies = [];
        foreach (FunctionDeclarationSyntax function in FindNestedFunctions(statements, blocked, block: false))
        {
            string name = function.Name.Value!;
            if (frame.Variable is GlobalEnvironment global && !global.CanCreateVar(name)) continue;
            if (declared.Add(name) && (parameters is null || name != "arguments"))
                frame.Variable.CreateVar(name, UndefinedValue.Instance, deletable: eval);
            copies.Add(function);
        }
        return frame with { LegacyBlockFunctions = copies };
    }

    private static IEnumerable<FunctionDeclarationSyntax> FindNestedFunctions(object[] statements, HashSet<string> outer, bool block)
    {
        StackGuard.Check();
        FunctionDeclarationSyntax[] functions = block ? HoistedFunctions(statements).ToArray() : [];
        HashSet<string> local = WithNames(outer, LexicalNames(statements).Select(declaration => declaration.Name));
        foreach (FunctionDeclarationSyntax function in functions)
            if (!local.Contains(function.Name.Value!) && functions.Count(item => item.Name.Value == function.Name.Value) == 1)
                yield return function;

        HashSet<string> nested = block ? WithNames(local, HoistedDeclarations(statements).Select(function => function.Name.Value!)) : local;
        foreach (object statement in statements)
            foreach (FunctionDeclarationSyntax function in FindInStatement(statement, nested))
                yield return function;
    }

    private static IEnumerable<FunctionDeclarationSyntax> FindInStatement(object statement, HashSet<string> blocked)
    {
        StackGuard.Check();
        return EmbeddedStatement.Unwrap(statement) switch
        {
            LabelledSyntax label => FindInStatement(label.Statement, blocked),
            IControlSyntax control => FindInControl<IScriptStatementSyntax>(control, blocked) ??
                FindInControl<IStatementSyntax>(control, blocked) ?? [],
            _ => [],
        };
    }

    private static IEnumerable<FunctionDeclarationSyntax>? FindInControl<T>(IControlSyntax control, HashSet<string> blocked)
        where T : class => control switch
    {
        BlockSyntax<T> block => FindNestedFunctions(block.Statements.ToArray(), blocked, block: true),
        SwitchSyntax<T> selection => FindNestedFunctions(selection.Clauses.SelectMany(clause => clause.Statements.ToArray())
            .Cast<object>().ToArray(), blocked, block: true),
        TrySyntax<T> attempt => FindInStatement(attempt.Body, blocked).Concat(attempt.Handler is { } handler
            ? FindInStatement(handler.Body, WithNames(blocked, handler.Binding is { Pattern: not IdentifierSyntax } binding
                ? binding.Identifiers.Select(name => name.Value!) : [])) : []).Concat(attempt.Finalizer is { } finalizer
            ? FindInStatement(finalizer, blocked) : []),
        IfSyntax<T> branch => FindInBranch(branch.Consequent, blocked).Concat(FindInBranch(branch.Alternate, blocked)),
        ForSyntax<T> loop => FindInStatement(loop.Body, WithNames(blocked, loop.Initializer.Declaration is { Keyword.Value: not "var" } declaration
            ? declaration.Declarations.SelectMany(item => item.Binding.Identifiers).Select(name => name.Value!) : [])),
        ForEachSyntax<T> loop => FindInStatement(loop.Body, WithNames(blocked, loop.Binding is { Keyword.Value: not "var" } binding
            ? binding.Binding.Identifiers.Select(name => name.Value!) : [])),
        WhileSyntax<T> loop => FindInStatement(loop.Body, blocked),
        WithSyntax<T> with => FindInStatement(with.Body, blocked),
        _ => null,
    };

    private static IEnumerable<FunctionDeclarationSyntax> FindInBranch(object? branch, HashSet<string> blocked) =>
        branch is FunctionDeclarationSyntax function ? FindNestedFunctions([function], blocked, block: true)
            : branch is null ? [] : FindInStatement(branch, blocked);

    private static HashSet<string> WithNames(HashSet<string> outer, IEnumerable<string> names)
    {
        HashSet<string> result = new(outer, StringComparer.Ordinal);
        result.UnionWith(names);
        return result;
    }
}
