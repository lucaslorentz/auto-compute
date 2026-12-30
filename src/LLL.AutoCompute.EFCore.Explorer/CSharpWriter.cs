using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace LLL.AutoCompute.EFCore.Explorer;

/// <summary>
/// Writes an expression tree as indented C#, for people to read. Kinds of node it does not know are written by
/// <see cref="object.ToString"/>.
/// </summary>
internal sealed class CSharpWriter
{
    private const int Width = 80;

    // How tightly each form binds, from C#: an operand binding less than its operator needs parentheses
    private const int Lambda = 0, Conditional = 1, Coalesce = 2, Or = 3, And = 4, BitOr = 5, BitXor = 6, BitAnd = 7,
        Equality = 8, Relational = 9, Shift = 10, Additive = 11, Multiplicative = 12, Unary = 13, Primary = 14;

    // Characters of the private use area, which stay around a marked name while the code is laid out
    private const char MarkStart = '\uE000', MarkEnd = '\uE001', FirstMark = '\uE100';

    private readonly IReadOnlyDictionary<Expression, int> _marks;

    private readonly Expression _root;

    private CSharpWriter(IReadOnlyDictionary<Expression, int> marks, Expression root) => (_marks, _root) = (marks, root);

    public static string Write(Expression expression) => Write(expression, new Dictionary<Expression, int>()).Text;

    /// <summary>
    /// The text, and where in it are the names of the members read or called by the nodes in <paramref name="marks"/>.
    /// </summary>
    public static (string Text, IReadOnlyList<(int Start, int Length, int Mark)> Names) Write(
        Expression expression, IReadOnlyDictionary<Expression, int> marks)
    {
        // Numbers are written as in C#, whatever the culture of the server: 1,5 would read as two arguments
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            return Unmarked(new CSharpWriter(marks, expression).Of(expression).At(0));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private string Marked(Expression node, string name)
        => _marks.TryGetValue(node, out var mark) ? $"{MarkStart}{(char)(FirstMark + mark)}{name}{MarkEnd}" : name;

    private static (string, IReadOnlyList<(int, int, int)>) Unmarked(string marked)
    {
        var text = new StringBuilder(marked.Length);
        var names = new List<(int, int, int)>();
        var (start, mark) = (0, 0);
        for (var i = 0; i < marked.Length; i++)
        {
            if (marked[i] == MarkStart)
                (start, mark) = (text.Length, marked[++i] - FirstMark);
            else if (marked[i] == MarkEnd)
                names.Add((start, text.Length - start, mark));
            else
                text.Append(marked[i]);
        }

        return (text.ToString(), names);
    }

    // The marks take no room on the screen
    private static int Length(ReadOnlySpan<char> code)
    {
        var length = 0;
        foreach (var c in code)
        {
            if (c is < MarkStart or >= (char)0xF900)
                length++;
        }

        return length;
    }

    /// <summary>
    /// A piece of code: on one line, and split into several for when that does not fit. The lines after the first carry
    /// their indentation.
    /// </summary>
    private sealed record Code(string Line, int Precedence, Func<int, string>? Split = null)
    {
        public string At(int indent, int used = 0)
            => Split is null || indent + used + Length(Line) <= Width ? Line : Split(indent);

        public Code Within(int precedence) => Precedence >= precedence ? this : Around("(", this, ")", Primary);
    }

    private static Code Leaf(string text) => new(text, Primary);

    private static Code Around(string before, Code code, string after, int precedence)
        => new(before + code.Line + after, precedence, code.Split is null
            ? null
            : indent => before + code.Split(indent + 2) + after);

    private static string NewLine(int indent) => "\n" + new string(' ', indent);

    // Items between brackets, one per line when they do not fit
    private static Code List(Code? head, string open, IReadOnlyList<Code> items, string close)
    {
        var line = head?.Line + open + string.Join(", ", items.Select(i => i.Line)) + close;
        if (items.Count == 0)
            return new Code(line, Primary, head?.Split is null ? null : indent => head.At(indent) + open + close);

        return new Code(line, Primary, indent =>
        {
            var start = (head?.At(indent) ?? "") + open;
            // A lambda alone reads better starting on the line of the call
            if (items is [{ Precedence: Lambda } lambda])
                return start + lambda.At(indent, Length(start.AsSpan(start.LastIndexOf('\n') + 1))) + close;

            return start
                + string.Join(",", items.Select(i => NewLine(indent + 2) + i.At(indent + 2)))
                + NewLine(indent) + close.TrimStart();
        });
    }

    private Code Of(Expression node) => node switch
    {
        LambdaExpression lambda => LambdaOf(lambda),
        ConditionalExpression conditional => ConditionalOf(conditional),
        BinaryExpression binary => BinaryOf(binary),
        UnaryExpression unary => UnaryOf(unary),
        MethodCallExpression call => CallOf(call),
        MemberExpression member => MemberOf(member),
        ParameterExpression parameter => Leaf(parameter.Name ?? Name(parameter.Type)),
        ConstantExpression constant => Leaf(Literal(constant.Value, constant.Type)),
        TypeBinaryExpression { NodeType: ExpressionType.TypeIs } test
            => Around("", Of(test.Expression).Within(Relational), $" is {Name(test.TypeOperand)}", Relational),
        NewExpression created => NewOf(created),
        NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array
            => List(null, "new[] { ", [.. array.Expressions.Select(Of)], " }"),
        NewArrayExpression array => List(Leaf($"new {Name(array.Type.GetElementType()!)}"), "[", [.. array.Expressions.Select(Of)], "]"),
        MemberInitExpression init => List(Leaf($"new {Name(init.Type)}"), " { ", [.. init.Bindings.Select(BindingOf)], " }"),
        ListInitExpression list => List(Leaf($"new {Name(list.Type)}"), " { ", [.. list.Initializers.Select(ElementOf)], " }"),
        IndexExpression index => List(Of(index.Object!).Within(Primary), "[", [.. index.Arguments.Select(Of)], "]"),
        InvocationExpression invocation => List(Of(invocation.Expression).Within(Primary), "(", [.. invocation.Arguments.Select(Of)], ")"),
        DefaultExpression => Leaf("default"),
        _ => Leaf(node.ToString())
    };

    private Code LambdaOf(LambdaExpression lambda)
    {
        var parameters = lambda.Parameters is [var single]
            ? Of(single).Line
            : $"({string.Join(", ", lambda.Parameters.Select(p => Of(p).Line))})";
        // Inside another expression, what a lambda returns decides which method is called: (int?) has to stay
        var body = lambda != _root
            && lambda.Body is UnaryExpression { NodeType: ExpressionType.Convert, Operand: not (ConstantExpression or UnaryExpression) } lifted
            && Nullable.GetUnderlyingType(lifted.Type) == lifted.Operand.Type
                ? Around($"({Name(lifted.Type)})", Of(lifted.Operand).Within(Unary), "", Unary)
                : Of(lambda.Body);

        return new Code($"{parameters} => {body.Line}", Lambda,
            indent => $"{parameters} =>{NewLine(indent + 2)}{body.At(indent + 2)}");
    }

    // A chain of conditionals reads as a list of cases, not as a staircase
    private Code ConditionalOf(ConditionalExpression conditional)
    {
        var cases = new List<(Code Test, Code Then)>();
        Expression rest = conditional;
        while (rest is ConditionalExpression next)
        {
            cases.Add((Of(next.Test).Within(Coalesce), Of(next.IfTrue).Within(Coalesce)));
            rest = next.IfFalse;
        }
        var otherwise = Of(rest).Within(Coalesce);

        var line = string.Concat(cases.Select(c => $"{c.Test.Line} ? {c.Then.Line} : ")) + otherwise.Line;

        // Each ? lines up with the : it goes with
        return new Code(line, Conditional, indent =>
            cases[0].Test.At(indent)
            + string.Concat(cases.Select((c, i) =>
                $"{NewLine(indent + 2)}? {c.Then.At(indent + 4)}"
                + $"{NewLine(indent + 2)}: {(i + 1 < cases.Count ? cases[i + 1].Test : otherwise).At(indent + 4)}")));
    }

    private Code BinaryOf(BinaryExpression binary)
    {
        if (binary.NodeType == ExpressionType.ArrayIndex)
            return List(Of(binary.Left).Within(Primary), "[", [Of(binary.Right)], "]");

        if (Operator(binary.NodeType) is not var (symbol, precedence))
            return Leaf(binary.ToString());

        // The operands of a chain like a && b && c, in the order written
        var operands = new List<Code>();
        var left = (Expression)binary;
        while (left is BinaryExpression same && same.NodeType == binary.NodeType)
        {
            var associative = precedence is And or Or or Coalesce;
            operands.Insert(0, OperandOf(same.Right, same.Left).Within(associative ? precedence : precedence + 1));
            if (same.Left is not BinaryExpression { NodeType: var type } || type != binary.NodeType)
            {
                operands.Insert(0, OperandOf(same.Left, same.Right).Within(precedence));
                break;
            }
            left = same.Left;
        }

        return new Code(string.Join($" {symbol} ", operands.Select(o => o.Line)), precedence, indent =>
            operands[0].At(indent)
            + string.Concat(operands.Skip(1).Select(o => $"{NewLine(indent + 2)}{symbol} {o.At(indent + 2, symbol.Length + 1)}")));
    }

    private static (string Symbol, int Precedence)? Operator(ExpressionType type) => type switch
    {
        ExpressionType.Coalesce => ("??", Coalesce),
        ExpressionType.OrElse => ("||", Or),
        ExpressionType.AndAlso => ("&&", And),
        ExpressionType.Or => ("|", BitOr),
        ExpressionType.ExclusiveOr => ("^", BitXor),
        ExpressionType.And => ("&", BitAnd),
        ExpressionType.Equal => ("==", Equality),
        ExpressionType.NotEqual => ("!=", Equality),
        ExpressionType.LessThan => ("<", Relational),
        ExpressionType.LessThanOrEqual => ("<=", Relational),
        ExpressionType.GreaterThan => (">", Relational),
        ExpressionType.GreaterThanOrEqual => (">=", Relational),
        ExpressionType.LeftShift => ("<<", Shift),
        ExpressionType.RightShift => (">>", Shift),
        ExpressionType.Add or ExpressionType.AddChecked => ("+", Additive),
        ExpressionType.Subtract or ExpressionType.SubtractChecked => ("-", Additive),
        ExpressionType.Multiply or ExpressionType.MultiplyChecked => ("*", Multiplicative),
        ExpressionType.Divide => ("/", Multiplicative),
        ExpressionType.Modulo => ("%", Multiplicative),
        _ => null
    };

    // The compiler compares enums and chars as numbers: the other side tells what the number stands for
    private Code OperandOf(Expression operand, Expression other)
    {
        var constant = operand is UnaryExpression { NodeType: ExpressionType.Convert } wrapped ? wrapped.Operand : operand;
        if (constant is ConstantExpression { Value: sbyte or byte or short or ushort or int or uint or long or ulong or char } number
            && other is UnaryExpression { NodeType: ExpressionType.Convert } converted)
        {
            var compared = Nullable.GetUnderlyingType(converted.Operand.Type) ?? converted.Operand.Type;
            if (compared.IsEnum)
                return Leaf(Literal(Enum.ToObject(compared, number.Value!), compared));
            if (compared == typeof(char))
                return Leaf(Literal(Convert.ToChar(number.Value), compared));
        }

        return Of(operand);
    }

    private Code UnaryOf(UnaryExpression unary)
    {
        // A cast such as (int?) on a short is two conversions for the compiler: to int, then to its nullable
        if (unary is { NodeType: ExpressionType.Convert, Operand: UnaryExpression { NodeType: ExpressionType.Convert } inner }
            && Nullable.GetUnderlyingType(unary.Type) == inner.Type && WasWritten(inner))
        {
            return Around($"({Name(unary.Type)})", Of(inner.Operand).Within(Unary), "", Unary);
        }

        var operand = Of(unary.Operand);
        // Two minus signs together would read as a decrement
        Code Prefixed(string prefix) => Around(prefix,
            prefix == "-" && operand.Line.StartsWith('-') ? operand.Within(Primary + 1) : operand.Within(Unary), "", Unary);

        return unary.NodeType switch
        {
            ExpressionType.Not => Prefixed(unary.Type == typeof(bool) || unary.Type == typeof(bool?) ? "!" : "~"),
            ExpressionType.Negate or ExpressionType.NegateChecked => Prefixed("-"),
            ExpressionType.UnaryPlus => Prefixed("+"),
            ExpressionType.ArrayLength => Around("", operand.Within(Primary), ".Length", Primary),
            ExpressionType.TypeAs => Around("", operand.Within(Relational), $" as {Name(unary.Type)}", Relational),
            ExpressionType.Quote => operand,
            ExpressionType.Convert or ExpressionType.ConvertChecked
                => WasWritten(unary) ? Prefixed($"({Name(unary.Type)})") : operand,
            _ => Leaf(unary.ToString())
        };
    }

    // The compiler adds conversions of its own: only those that change what is computed, or name a subtype, are shown
    private static bool WasWritten(UnaryExpression conversion)
    {
        var from = conversion.Operand.Type;
        var to = conversion.Type;

        if (conversion.Operand is ConstantExpression)
            return false;

        if (Numeric(from) is { } source && Numeric(to) is { } target)
            return source != target;

        return from != to && from.IsAssignableFrom(to)
            && Nullable.GetUnderlyingType(from) is null && Nullable.GetUnderlyingType(to) is null;

        static TypeCode? Numeric(Type type)
        {
            var value = Nullable.GetUnderlyingType(type) ?? type;
            var code = Type.GetTypeCode(value);
            return !value.IsEnum && code is >= TypeCode.SByte and <= TypeCode.Decimal ? code : null;
        }
    }

    private Code CallOf(MethodCallExpression call)
    {
        var method = call.Method;

        // Not written either, like the one of an array into a span to call Contains on it
        if (method is { IsSpecialName: true, Name: "op_Implicit" } && call.Arguments is [var converted])
            return Of(converted);

        var target = TargetOf(call);
        var arguments = ArgumentsOf(call);

        // An indexer: get_Item, or get_Chars of a string
        if (method.IsSpecialName && method.Name.StartsWith("get_") && arguments.Length > 0)
            return List(Of(target!).Within(Primary), "[", arguments, "]");

        if (target is null)
            return List(Leaf($"{Qualifier(method.DeclaringType!)}.{Marked(call, NameOf(method))}"), "(", arguments, ")");

        // Calls on what other calls return, like in LINQ, go one per line under what they start from
        var links = new List<Code>();
        Expression head = call;
        // The call itself is always a link, whatever its name: it would otherwise be written from itself, forever
        while (head is MethodCallExpression link && (link == call || !link.Method.IsSpecialName) && TargetOf(link) is { } next)
        {
            links.Insert(0, List(Leaf($".{Marked(link, NameOf(link.Method))}"), "(", ArgumentsOf(link), ")"));
            head = next;
        }
        var start = Of(head).Within(Primary);

        return new Code(start.Line + string.Concat(links.Select(l => l.Line)), Primary, indent =>
            links is [var only] && arguments.Length > 0
                ? start.At(indent) + only.At(indent)
                : start.At(indent) + string.Concat(links.Select(l => NewLine(indent + 2) + l.At(indent + 2))));
    }

    // What a method is called on: the first argument of an extension method, as it is written
    private static Expression? TargetOf(MethodCallExpression call)
        => call.Method.IsDefined(typeof(ExtensionAttribute), inherit: false) ? call.Arguments[0] : call.Object;

    private Code[] ArgumentsOf(MethodCallExpression call)
        => [.. call.Arguments.Skip(call.Method.IsDefined(typeof(ExtensionAttribute), inherit: false) ? 1 : 0).Select(Of)];

    private static string NameOf(MethodInfo method) => method.Name + (NeedsTypeArguments(method)
        ? $"<{string.Join(", ", method.GetGenericArguments().Select(Name))}>"
        : "");

    private Code MemberOf(MemberExpression member)
    {
        // A captured variable is a member of the class the compiler keeps it in: only its name was written
        if (member.Expression is ConstantExpression)
            return Leaf(member.Member.Name);

        var on = member.Expression is null
            ? Leaf(Qualifier(member.Member.DeclaringType!))
            : Of(member.Expression).Within(Primary);

        return Around("", on, $".{Marked(member, member.Member.Name)}", Primary);
    }

    private Code NewOf(NewExpression created)
    {
        var arguments = created.Arguments.Select(Of).ToArray();

        // An anonymous type has no name to be written
        if (created.Members is not null && created.Type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        {
            return List(Leaf("new"), " { ",
                [.. created.Members.Zip(arguments, (member, value) => Around($"{member.Name} = ", value, "", Lambda + 1))], " }");
        }

        return List(Leaf($"new {Name(created.Type)}"), "(", arguments, ")");
    }

    private Code BindingOf(MemberBinding binding) => binding switch
    {
        MemberAssignment assignment => Around($"{binding.Member.Name} = ", Of(assignment.Expression), "", Lambda + 1),
        _ => Leaf(binding.ToString())
    };

    private Code ElementOf(ElementInit element) => element.Arguments is [var single]
        ? Of(single)
        : List(null, "{ ", [.. element.Arguments.Select(Of)], " }");

    private static string Literal(object? value, Type type) => value switch
    {
        null => "null",
        bool flag => flag ? "true" : "false",
        string text => $"\"{Escaped(text)}\"",
        char letter => $"'{Escaped(letter.ToString())}'",
        Enum member => $"{member.GetType().Name}.{member}",
        decimal number => $"{number}m",
        float number => $"{number}f",
        long number => $"{number}L",
        // Without it a whole double would read as an int
        double number when double.IsInteger(number) => $"{number}d",
        Type named => $"typeof({Name(named)})",
        _ => value.ToString() ?? Name(type)
    };

    private static string Escaped(string text) => text
        .Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

    private static string Unqualified(Type type) => type.Name.Split('`')[0];

    // What a static member is written after: string.Empty, Math.Round
    private static string Qualifier(Type type) => Keywords.GetValueOrDefault(type) ?? Unqualified(type);

    internal static string Name(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } value)
            return Name(value) + "?";

        if (Keywords.TryGetValue(type, out var keyword))
            return keyword;

        return type.IsGenericType
            ? $"{Unqualified(type)}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
            : type.Name;
    }

    private static readonly ReadOnlyDictionary<Type, string> Keywords = new Dictionary<Type, string>
    {
        [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte", [typeof(char)] = "char",
        [typeof(short)] = "short", [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint",
        [typeof(long)] = "long", [typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double",
        [typeof(decimal)] = "decimal", [typeof(string)] = "string", [typeof(object)] = "object"
    }.AsReadOnly();

    // Type arguments that no parameter mentions cannot be told from the arguments, as in OfType<T>()
    private static bool NeedsTypeArguments(MethodInfo method)
    {
        if (!method.IsGenericMethod)
            return false;

        var definition = method.GetGenericMethodDefinition();
        return definition.GetGenericArguments().Any(t => !definition.GetParameters().Any(p => Mentions(p.ParameterType, t)));
    }

    private static bool Mentions(Type type, Type argument) => type == argument
        || type.HasElementType && Mentions(type.GetElementType()!, argument)
        || type.IsGenericType && type.GetGenericArguments().Any(a => Mentions(a, argument));
}
