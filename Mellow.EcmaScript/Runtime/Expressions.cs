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
                string literalText = frame.Source[regex.Start..regex.End];
                int delimiter = literalText.LastIndexOf('/');
                return new RegexValue(literalText[1..delimiter], literalText[(delimiter + 1)..]);
            case NewTargetSyntax:
                return frame.NewTarget;
            case SuperPropertySyntax super:
                IValue receiver = frame.GetThis();
                IValue parent = PropertyAccess.PrototypeOf(frame.HomeObject!);
                return Reference.Property(parent, MemberKey(super.Name, super.Key, frame), strict: true, receiver);
            case SuperInvocationSyntax super:
                return frame.Construction!.Super(EvaluateArguments(super.Arguments, frame));
            case PrivateInSyntax brand:
                IValue privateTarget = Evaluate(brand.Target, frame);
                if (!PropertyAccess.IsObject(privateTarget))
                    throw EnvironmentRecord.Error("TypeError", "The right operand of 'in' must be an object");
                return BooleanValue.From(PrivateElements.Has(privateTarget, PrivateName(brand.Name, frame)));
            case MemberSyntax member:
                object result = EvaluateReference(member.Target, frame);
                if (ReferenceEquals(result, shortCircuit)) return shortCircuit;
                IValue owner = GetValue(result);
                if (member.Optional && Operations.IsNullish(owner)) return shortCircuit;
                return Reference.Property(owner, MemberKey(member.Name, member.Key, frame), frame.Strict);
            case InvocationSyntax invocation:
                return Invoke(invocation, frame);
            case NewSyntax construct:
                IValue constructor = Evaluate(construct.Callee, frame);
                IReadOnlyList<IValue> arguments = EvaluateArguments(construct.Arguments, frame);
                IFunction target = CallOperations.RequireConstructor(constructor);
                return CallOperations.Construct(target, arguments, target);
            case FunctionExpressionSyntax function:
                return CreateFunctionExpression(function.Name, function.Parameters, function.FunctionBody,
                    frame.Source[function.Start..function.End], FunctionFlavor.Ordinary, frame);
            case SpecialFunctionSyntax special:
                return CreateFunctionExpression(special.Name, special.Parameters, special.FunctionBody,
                    frame.Source[special.Start..special.End], special.Flavor, frame);
            case ClassExpressionSyntax @class:
                return DefineClass(@class.Definition, @class.Name?.Value, @class.Name?.Value ?? "", frame, @class.Start);
            case ArrowSyntax arrow:
                return CreateFunction(arrow.Parameters.Parameters, arrow.Body, frame, "", arrow: true, expression: arrow.Expression,
                    sourceText: frame.Source[arrow.Start..arrow.End],
                    flavor: arrow.AsyncKeyword is null ? FunctionFlavor.Ordinary : FunctionFlavor.Async);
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
            default:
                throw Unsupported(expression);
        }
    }

    private Reference Resolve(string name, Frame frame) => EnvironmentRecord.Resolve(frame.Lexical, name, GlobalObject, frame.Strict);

    private IValue MemberKey(Token? name, IExpressionSyntax? expression, Frame frame) => name is Token token
        ? token.Kind == TokenKind.PrivateIdentifier ? PrivateName(token, frame) : new StringValue(token.Value!)
        : Evaluate(expression!, frame);

    private PrivateName PrivateName(Token name, Frame frame) => (PrivateName)Resolve("#" + name.Value, frame).Get();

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
            IValue value = EvaluateNamed(assignment.Right, frame, reference.Name);
            reference.Set(value);
            return value;
        }
        IValue previous = reference.Get();
        if (ShouldShortCircuit(operation[..^1], previous)) return previous;
        IValue right = Evaluate(assignment.Right, frame);
        IValue assigned = ApplyBinary(operation[..^1], previous, right);
        reference.Set(assigned);
        return assigned;
    }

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

    private IValue EvaluateUnary(UnarySyntax unary, Frame frame)
    {
        object target = EvaluateReference(unary.Argument, frame);
        string operation = unary.Operator.Value!;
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

    private IValue EvaluateUpdate(UpdateSyntax update, Frame frame)
    {
        Reference reference = RequireReference(update.Argument, frame);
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
                IFunction function = CreateFunction(method.Parameters, method.Body, frame, NameForKey(key), homeObject: result,
                    method: true, namePrefix: method.Accessor?.Value, sourceText: frame.Source[method.Start..method.Body.End],
                    flavor: method.Flavor);
                if (method.Accessor is Token accessor)
                    result.DefineAccessor(key, accessor.Value == "get" ? function : null, accessor.Value == "set" ? function : null);
                else
                    result.DefineOwn(key, function);
                continue;
            }
            IValue value = EvaluateNamed(property.Value!, frame, NameForKey(key));
            if (property.IsDataProperty && property.Name!.Name is not null && key is StringValue { Value: "__proto__" })
            {
                if (value is NullValue || PropertyAccess.IsObject(value)) result.Prototype = value;
            }
            else result.DefineOwn(key, value);
        }
        return result;
    }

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
        if (parts.Substitution is not null) text.Append(Evaluate(parts.Substitution, frame).AsString());
        for (TemplateRest? rest = parts.Rest; rest is not null; rest = rest.Rest)
        {
            text.Append(rest.Part.Value);
            if (rest.Substitution is not null) text.Append(Evaluate(rest.Substitution, frame).AsString());
        }
        return new StringValue(text.ToString());
    }

    private void Bind(IExpressionSyntax pattern, IValue value, Frame frame, EnvironmentRecord? environment)
    {
        if (pattern is AssignmentSyntax { Operator.Value: "=" } assignment)
        {
            if (value is UndefinedValue) value = Evaluate(assignment.Right, frame);
            Bind(assignment.Left, value, frame, environment);
        }
        else if (pattern is ObjectSyntax obj)
        {
            if (Operations.IsNullish(value)) throw EnvironmentRecord.Error("TypeError", "Cannot destructure null or undefined");
            HashSet<IValue> keys = [];
            foreach (ObjectPropertySyntax property in obj.Properties)
            {
                if (property.Spread is not null)
                {
                    ObjectValue rest = Realm.NewObject();
                    CopyProperties(rest, value, keys);
                    Bind(property.Value!, rest, frame, environment);
                    continue;
                }
                IValue key = PropertyKey(property.Name!, frame);
                keys.Add(key);
                IValue item = PropertyAccess.Get(value, key, value);
                if (property.InitializedName is IdentifierSyntax name)
                    Bind(name, item is UndefinedValue ? Evaluate(property.Value!, frame) : item, frame, environment);
                else Bind(property.Value!, item, frame, environment);
            }
        }
        else if (pattern is ArraySyntax array)
        {
            using IEnumerator<IValue> iterator = Iteration.Values(value, "destructuring", "destructuring").GetEnumerator();
            bool finished = false;
            IValue Next()
            {
                if (!finished && iterator.MoveNext()) return iterator.Current;
                finished = true;
                return UndefinedValue.Instance;
            }
            foreach (ArrayElementSyntax element in array.Elements)
            {
                if (element.Argument is { Spread: not null } rest)
                {
                    List<IValue> remaining = [];
                    for (IValue item = Next(); !finished; item = Next()) remaining.Add(item);
                    Bind(rest.Value, new ListValue(remaining), frame, environment);
                }
                else
                {
                    IValue item = Next();
                    if (element.Argument is ArgumentSyntax argument) Bind(argument.Value, item, frame, environment);
                }
            }
        }
        else if (environment is not null && pattern is IdentifierSyntax name)
            environment.Initialize(name.Token.Value!, value);
        else
            RequireReference(pattern, frame).Set(value);
    }

    private Reference RequireReference(IExpressionSyntax expression, Frame frame) =>
        EvaluateReference(expression, frame) as Reference ??
        throw EnvironmentRecord.Error("ReferenceError", "Invalid assignment target");
}
