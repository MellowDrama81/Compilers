using System.Runtime.CompilerServices;
using System.Globalization;
using System.Numerics;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    private static readonly object shortCircuit = new();

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private IValue Evaluate(IExpressionSyntax expression, Frame frame) => GetValue(EvaluateReference(expression, frame));

    private IValue EvaluateNamed(IExpressionSyntax expression, Frame frame, string? name)
    {
        while (expression is ParenthesizedSyntax group) expression = group.Inner;
        if (name is not null && expression is ClassExpressionSyntax { Name: null } @class)
            return DefineClass(@class.Definition, null, name, frame, @class.Start);
        IValue value = Evaluate(expression, frame);
        if (name is not null && expression is (FunctionExpressionSyntax { Name: null } or SpecialFunctionSyntax { Name: null } or ArrowSyntax)
            && value is ScriptFunction function)
            function.SetName(name);
        return value;
    }

    private static IValue GetValue(object result) => result switch
    {
        Reference reference => reference.Get(),
        IValue value => value,
        _ => UndefinedValue.Instance,
    };

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private object EvaluateReference(IExpressionSyntax expression, Frame frame)
    {
        StackGuard.Check();
        switch (expression)
        {
            case IdentifierSyntax identifier:
                return Resolve(identifier.Token.Value!, frame);
            case ParenthesizedSyntax group:
                object inner = EvaluateReference(group.Inner, frame);
                return ReferenceEquals(inner, shortCircuit) ? UndefinedValue.Instance : inner;
            case NumericLiteralSyntax number:
                return NumericLiteral(number.Token, frame.Source);
            case LiteralSyntax literal:
                return ReadLiteral(literal.Token, frame);
            case RegexLiteralSyntax regex:
                return RegexLiteral(regex, frame);
            case NewTargetSyntax:
                return frame.NewTarget;
            case SuperPropertySyntax super:
                return SuperProperty(super, frame);
            case SuperInvocationSyntax super:
                return SuperInvocation(super, frame);
            case PrivateInSyntax brand:
                return CheckPrivateBrand(brand, Evaluate(brand.Target, frame), frame);
            case MemberSyntax member:
                object result = EvaluateReference(member.Target, frame);
                if (ReferenceEquals(result, shortCircuit)) return shortCircuit;
                IValue owner = GetValue(result);
                if (member.Optional && Operations.IsNullish(owner)) return shortCircuit;
                return Reference.Property(owner, MemberKey(member.Name, member.Key, frame), frame.Strict);
            case InvocationSyntax invocation:
                return Invoke(invocation, frame);
            case ImportCallSyntax import:
                return ImportModule(import, frame);
            case ImportMetaSyntax:
                return frame.ImportMeta!;
            case NewSyntax construct:
                return Construct(construct, frame);
            case FunctionExpressionSyntax or SpecialFunctionSyntax or ClassExpressionSyntax or ArrowSyntax:
                return CreateClosure(expression, frame);
            case AssignmentSyntax assignment:
                return Assign(assignment, frame);
            case BinarySyntax binary:
                return EvaluateBinary(binary, frame);
            case UnarySyntax unary:
                return EvaluateUnary(unary, frame);
            case UpdateSyntax update:
                return EvaluateUpdate(update, frame);
            case ConditionalSyntax conditional:
                return Evaluate(Evaluate(conditional.Condition, frame).AsBool() ? conditional.Consequent : conditional.Alternate, frame);
            case ArraySyntax array:
                return ReadArray(array, frame);
            case ObjectSyntax obj:
                return ReadObject(obj, frame);
            case TemplateSyntax template:
                return ReadTemplate(template.Parts, frame);
            case TaggedTemplateSyntax tagged:
                return InvokeTag(tagged, frame);
            default:
                throw Unsupported(expression);
        }
    }

    // EvaluateReference is on the stack for every nested expression. These cases keep their locals in their own frames.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RegexValue RegexLiteral(RegexLiteralSyntax regex, Frame frame)
    {
        string literalText = frame.Source[regex.Start..regex.End];
        int delimiter = literalText.LastIndexOf('/');
        return new RegexValue(literalText[1..delimiter], literalText[(delimiter + 1)..]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Reference SuperProperty(SuperPropertySyntax super, Frame frame)
    {
        IValue receiver = frame.GetThis();
        IValue superKey = MemberKey(super.Name, super.Key, frame);
        return Reference.SuperProperty(PropertyAccess.PrototypeOf(frame.HomeObject!), superKey, receiver, frame.Strict);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IValue SuperInvocation(SuperInvocationSyntax super, Frame frame)
    {
        ClassConstruction construction = frame.Construction!;
        IValue superConstructor = construction.SuperConstructor;
        return construction.Super(superConstructor, EvaluateArguments(super.Arguments, frame));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IValue Construct(NewSyntax construct, Frame frame)
    {
        IValue constructor = Evaluate(construct.Callee, frame);
        IReadOnlyList<IValue> arguments = EvaluateArguments(construct.Arguments, frame);
        IFunction target = CallOperations.RequireConstructor(constructor);
        return CallOperations.Construct(target, arguments, target);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IValue CreateClosure(IExpressionSyntax expression, Frame frame) => expression switch
    {
        FunctionExpressionSyntax function => CreateFunctionExpression(function.Name, function.Parameters, function.FunctionBody,
            frame.Source[function.Start..function.End], FunctionFlavor.Ordinary, frame),
        SpecialFunctionSyntax special => CreateFunctionExpression(special.Name, special.Parameters, special.FunctionBody,
            frame.Source[special.Start..special.End], special.Flavor, frame),
        ClassExpressionSyntax @class => DefineClass(@class.Definition, @class.Name?.Value, @class.Name?.Value ?? "", frame, @class.Start),
        ArrowSyntax arrow => CreateFunction(arrow.Parameters.Parameters, arrow.Body, frame, "", arrow: true, expression: arrow.Expression,
            sourceText: frame.Source[arrow.Start..arrow.End],
            flavor: arrow.AsyncKeyword is null ? FunctionFlavor.Ordinary : FunctionFlavor.Async),
        _ => throw Unsupported(expression),
    };

    private Reference Resolve(string name, Frame frame) => EnvironmentRecord.Resolve(frame.Lexical, name, GlobalObject, frame.Strict);

    private IValue MemberKey(Token? name, IExpressionSyntax? expression, Frame frame) => name is Token token
        ? token.Kind == TokenKind.PrivateIdentifier ? PrivateName(token, frame) : new StringValue(token.Value!)
        : Evaluate(expression!, frame);

    private PrivateName PrivateName(Token name, Frame frame) => (PrivateName)Resolve("#" + name.Value, frame).Get();

    private IValue CheckPrivateBrand(PrivateInSyntax brand, IValue target, Frame frame)
    {
        if (!PropertyAccess.IsObject(target))
            throw EnvironmentRecord.Error("TypeError", "The right operand of 'in' must be an object");
        return BooleanValue.From(PrivateElements.Has(target, PrivateName(brand.Name, frame)));
    }

    private static IValue ReadLiteral(Token token, Frame frame) => token.Kind switch
    {
        TokenKind.String => new StringValue(token.Value!),
        TokenKind.BigInt => NumericLiteral(token, frame.Source),
        _ => token.Value switch
        {
            "true" => BooleanValue.True,
            "false" => BooleanValue.False,
            "null" => NullValue.Instance,
            "this" => frame.GetThis(),
            _ => throw Unsupported(token),
        },
    };

    private static IValue NumericLiteral(Token token, string source)
    {
        string text = source[token.Start..token.End].Replace("_", "", StringComparison.Ordinal);
        bool bigint = token.Kind == TokenKind.BigInt;
        if (bigint) text = text[..^1];
        int radix = (token.Flags & TokenFlags.LegacyOctalInteger) != 0 ? 8 : 10;
        if (text.Length > 2 && text[0] == '0')
        {
            int prefix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'o' => 8, 'b' => 2, _ => 0 };
            if (prefix != 0)
            {
                radix = prefix;
                text = text[2..];
            }
        }
        if (radix == 10 && !bigint) return Operations.FromDouble(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));
        BigInteger integer = BigInteger.Zero;
        foreach (char digit in text)
            integer = integer * radix + (char.IsAsciiDigit(digit) ? digit - '0' : char.ToLowerInvariant(digit) - 'a' + 10);
        return bigint ? new BigIntValue(integer) : Operations.FromDouble((double)integer);
    }

    private IValue Assign(AssignmentSyntax assignment, Frame frame)
    {
        string operation = assignment.Operator.Value!;
        if (operation == "=" && assignment.Left is ObjectSyntax or ArraySyntax)
        {
            IValue value = Evaluate(assignment.Right, frame);
            Bind(assignment.Left, value, frame, null);
            return value;
        }
        Reference reference = RequireReference(assignment.Left, frame);
        if (operation == "=")
        {
            IValue value = EvaluateNamed(assignment.Right, frame, AssignmentName(assignment));
            reference.Set(value);
            return value;
        }
        IValue previous = reference.Get();
        if (ShouldShortCircuit(operation[..^1], previous)) return previous;
        IValue right = EvaluateNamed(assignment.Right, frame, AssignmentName(assignment));
        IValue assigned = ApplyBinary(operation[..^1], previous, right);
        reference.Set(assigned);
        return assigned;
    }

    private static string? AssignmentName(AssignmentSyntax assignment) =>
        assignment.Operator.Value is "=" or "&&=" or "||=" or "??=" && assignment.Left is IdentifierSyntax identifier
            ? identifier.Token.Value : null;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private IValue EvaluateBinary(BinarySyntax binary, Frame frame)
    {
        IValue left = Evaluate(binary.Left, frame);
        string operation = binary.Operator.Value!;
        return ShouldShortCircuit(operation, left) ? left : ApplyBinary(operation, left, Evaluate(binary.Right, frame));
    }

    private static bool ShouldShortCircuit(string operation, IValue left) => operation switch
    {
        "&&" => !left.AsBool(),
        "||" => left.AsBool(),
        "??" => !Operations.IsNullish(left),
        _ => false,
    };

    private static IValue ApplyBinary(string operation, IValue left, IValue right) => operation switch
    {
        "," or "&&" or "||" or "??" => right,
        "+" => Operations.Add(left, right),
        "-" => Operations.Subtract(left, right),
        "*" => Operations.Multiply(left, right),
        "/" => Operations.Divide(left, right),
        "%" => Operations.Modulo(left, right),
        "**" => Operations.Power(left, right),
        "&" => Operations.BitwiseAnd(left, right),
        "|" => Operations.BitwiseOr(left, right),
        "^" => Operations.BitwiseXor(left, right),
        "<<" => Operations.ShiftLeft(left, right),
        ">>" => Operations.ShiftRight(left, right),
        ">>>" => Operations.UnsignedShiftRight(left, right),
        "==" => Operations.Equal(left, right),
        "!=" => Operations.NotEqual(left, right),
        "===" => Operations.StrictEqual(left, right),
        "!==" => Operations.StrictNotEqual(left, right),
        "<" => Operations.LessThan(left, right),
        "<=" => Operations.LessThanOrEqual(left, right),
        ">" => Operations.GreaterThan(left, right),
        ">=" => Operations.GreaterThanOrEqual(left, right),
        "in" when PropertyAccess.IsObject(right) => BooleanValue.From(Operations.In(ObjectOperations.ToPropertyKey(left), right)),
        "in" => throw EnvironmentRecord.Error("TypeError", "The right operand of 'in' must be an object"),
        "instanceof" => BooleanValue.From(Operations.InstanceOf(left, right)),
        _ => throw new InvalidOperationException($"Unknown binary operator '{operation}'."),
    };

    private IValue EvaluateUnary(UnarySyntax unary, Frame frame) =>
        ApplyUnary(unary.Operator.Value!, EvaluateReference(unary.Argument, frame));

    private static IValue ApplyUnary(string operation, object target)
    {
        if (operation == "delete") return BooleanValue.From(target is not Reference reference || reference.Delete());
        if (operation == "typeof" && target is Reference { IsUnresolvable: true }) return new StringValue("undefined");
        IValue value = GetValue(target);
        return operation switch
        {
            "typeof" => new StringValue(Operations.TypeOf(value)),
            "void" => UndefinedValue.Instance,
            "+" when value is BigIntValue => throw EnvironmentRecord.Error("TypeError", "Cannot convert a BigInt value to a number"),
            "+" => Operations.Positive(value),
            "-" => Operations.Negative(value),
            "!" => Operations.LogicalNot(value),
            "~" => Operations.BitwiseNot(value),
            _ => throw new InvalidOperationException($"Unknown unary operator '{operation}'."),
        };
    }

    private IValue EvaluateUpdate(UpdateSyntax update, Frame frame) =>
        ApplyUpdate(update, RequireReference(update.Argument, frame));

    private static IValue ApplyUpdate(UpdateSyntax update, Reference reference)
    {
        IValue previous = Operations.ToNumeric(reference.Get());
        IValue one = previous is BigIntValue ? new BigIntValue(BigInteger.One) : new IntegerValue(1);
        IValue value = update.Operator.Value == "++" ? Operations.Add(previous, one) : Operations.Subtract(previous, one);
        reference.Set(value);
        return update.Prefix ? value : previous;
    }

    private ListValue ReadArray(ArraySyntax array, Frame frame)
    {
        List<IValue> values = [];
        foreach (ArrayElementSyntax element in array.Elements)
        {
            if (element.Argument is null) values.Add(ListValue.Hole);
            else AppendArgument(values, element.Argument, frame);
        }
        return new ListValue(values);
    }

    private ObjectValue ReadObject(ObjectSyntax syntax, Frame frame)
    {
        ObjectValue result = Realm.NewObject();
        foreach (ObjectPropertySyntax property in syntax.Properties)
        {
            if (property.Spread is not null)
            {
                CopyProperties(result, Evaluate(property.Value!, frame));
                continue;
            }
            IValue key = PropertyKey(property.Name!, frame);
            if (property.Method is ObjectMethodSyntax method)
            {
                DefineObjectMethod(result, key, method, frame);
                continue;
            }
            IValue value = EvaluateNamed(property.Value!, frame, IsPrototypeSetter(property, key) ? null : NameForKey(key));
            DefineObjectProperty(result, key, property, value);
        }
        return result;
    }

    private void DefineObjectMethod(ObjectValue target, IValue key, ObjectMethodSyntax method, Frame frame)
    {
        IFunction function = CreateFunction(method.Parameters, method.Body, frame, NameForKey(key), homeObject: target,
            method: true, namePrefix: method.Accessor?.Value, sourceText: frame.Source[method.Start..method.Body.End],
            flavor: method.Flavor);
        if (method.Accessor is Token accessor)
            target.DefineAccessor(key, accessor.Value == "get" ? function : null, accessor.Value == "set" ? function : null);
        else
            target.DefineOwn(key, function);
    }

    private static void DefineObjectProperty(ObjectValue target, IValue key, ObjectPropertySyntax property, IValue value)
    {
        if (IsPrototypeSetter(property, key))
        {
            if (value is NullValue || PropertyAccess.IsObject(value)) target.Prototype = value;
        }
        else target.DefineOwn(key, value);
    }

    private static bool IsPrototypeSetter(ObjectPropertySyntax property, IValue key) =>
        property.IsDataProperty && property.Name!.Name is not null && key is StringValue { Value: "__proto__" };

    private IValue PropertyKey(PropertyNameSyntax name, Frame frame) => name.Name is not Token token
        ? ObjectOperations.ToPropertyKey(Evaluate(name.Expression!, frame))
        : token.Kind is TokenKind.Number or TokenKind.BigInt
            ? ObjectOperations.ToPropertyKey(NumericLiteral(token, frame.Source))
            : new StringValue(token.Value!);

    private static void CopyProperties(ObjectValue target, IValue value, HashSet<IValue>? excluded = null)
    {
        if (Operations.IsNullish(value)) return;
        IValue source = Conversions.ToObject(value);
        foreach (IValue key in Reflection.OwnKeys(source, includeHidden: true).ToArray())
            if (excluded?.Contains(key) != true && ObjectOperations.GetOwnDescriptor(source, key)?.Enumerable == true)
                target.DefineOwn(key, PropertyAccess.Get(source, key, source));
    }

    private IValue ReadTemplate(TemplatePartsSyntax parts, Frame frame)
    {
        System.Text.StringBuilder text = new(parts.Head.Value);
        if (parts.Substitution is not null) Operations.AppendChecked(text, Evaluate(parts.Substitution, frame).AsString());
        for (TemplateRest? rest = parts.Rest; rest is not null; rest = rest.Rest)
        {
            Operations.AppendChecked(text, rest.Part.Value!);
            if (rest.Substitution is not null) Operations.AppendChecked(text, Evaluate(rest.Substitution, frame).AsString());
        }
        return new StringValue(text.ToString());
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TemplatePartsSyntax, ListValue> templateObjects = new();

    private object InvokeTag(TaggedTemplateSyntax tagged, Frame frame, bool tail = false)
    {
        object tag = EvaluateReference(tagged.Tag, frame);
        IValue value = GetValue(tag);
        IValue receiver = (tag as Reference)?.ThisValue ?? UndefinedValue.Instance;
        TemplatePartsSyntax template = tagged.Template;
        List<IValue> arguments = [templateObjects.GetValue(template, parts => CreateTemplateObject(parts, frame.Source))];
        if (template.Substitution is not null) arguments.Add(Evaluate(template.Substitution, frame));
        for (TemplateRest? rest = template.Rest; rest?.Substitution is not null; rest = rest.Rest)
            arguments.Add(Evaluate(rest.Substitution, frame));
        return InvokeCallable(value, receiver, arguments, tail);
    }

    private static ListValue CreateTemplateObject(TemplatePartsSyntax template, string source)
    {
        Token[] parts = template.Tokens().ToArray();
        ListValue strings = new(parts.Select(part => part.Value is string text ? (IValue)new StringValue(text) : UndefinedValue.Instance));
        ListValue raw = new(parts.Select(part =>
        {
            int delimiterLength = part.Kind is TokenKind.TemplateHead or TokenKind.TemplateMiddle ? 2 : 1;
            return (IValue)new StringValue(source[(part.Start + 1)..(part.End - delimiterLength)]
                .Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
        }));
        ObjectOperations.SetIntegrityLevel(raw, ListIntegrity.Frozen);
        ObjectOperations.Define(strings, new StringValue("raw"), new PropertyDescriptor(false, false, raw, false));
        ObjectOperations.SetIntegrityLevel(strings, ListIntegrity.Frozen);
        return strings;
    }

    private Reference RequireReference(IExpressionSyntax expression, Frame frame) => RequireReference(EvaluateReference(expression, frame));

    private static Reference RequireReference(object target) => target as Reference ??
        throw EnvironmentRecord.Error("ReferenceError", "Invalid assignment target");
}
