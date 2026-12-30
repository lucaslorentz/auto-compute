using System.Linq.Expressions;
using System.Reflection;
using LLL.AutoCompute.EFCore.Explorer.Internal.Models;
using LLL.AutoCompute.EFCore.Metadata.Internal;

namespace LLL.AutoCompute.EFCore.Explorer;

/// <summary>The text of an expression for people to read. Never to be compiled or compared.</summary>
internal static class ExpressionText
{
    /// <summary>
    /// The text, with what is written in it that can be opened on demand: the computeds, and the methods and properties
    /// <paramref name="memberBody"/> has a body for, one level at a time.
    /// </summary>
    public static ExpressionPartModel Describe(LambdaExpression expression, IReadOnlyCollection<ComputedMember> computeds,
        Func<MemberInfo, Type, LambdaExpression?>? memberBody = null)
        => Describe(expression, computeds, memberBody, [], self: null);

    private static ExpressionPartModel Describe(LambdaExpression expression, IReadOnlyCollection<ComputedMember> computeds,
        Func<MemberInfo, Type, LambdaExpression?>? memberBody, HashSet<MemberInfo> inside, Type? self)
    {
        var finder = new UsageFinder(expression.Parameters.FirstOrDefault(), self);
        finder.Visit(expression.Body);

        var members = new List<ExpressionMemberModel>();
        // What each name in the text opens
        var targets = new List<string>();
        var marks = new Dictionary<Expression, int>(ReferenceEqualityComparer.Instance);
        foreach (var usage in finder.Usages.GroupBy(u => (u.Member, u.Type)))
        {
            var (member, type) = usage.Key;
            var computed = member is MethodInfo ? null : computeds.FirstOrDefault(c => c.Property.Name == member.Name
                && c.EntityType.ClrType.IsAssignableFrom(type));
            if (computed is not null)
            {
                Link($"{computed.EntityType.Name}.{computed.Property.Name}");
                continue;
            }

            // What uses itself is opened only once along the way
            if (!inside.Add(member))
                continue;

            ExpressionPartModel? opened = null;
            var owner = member.DeclaringType!;
            try
            {
                if (memberBody?.Invoke(member, type) is { } body)
                {
                    opened = Describe(body, computeds, memberBody, inside, type);
                    // An override is written in the class that has it, not in the one the call names
                    if (member is not MethodInfo { IsStatic: true } && body.Parameters.Count > 0)
                        owner = body.Parameters[0].Type;
                }
            }
            catch (InvalidOperationException ex)
            {
                // Shown in place of the body, the rest can still be read
                opened = new ExpressionPartModel($"Could not be opened: {ex.Message}", [], []);
            }

            if (opened is not null)
            {
                var model = new ExpressionMemberModel(NameOf(owner, member), opened);
                members.Add(model);
                Link(model.Name);
            }
            inside.Remove(member);

            void Link(string id)
            {
                foreach (var (_, _, node) in usage)
                    marks[node] = targets.Count;
                targets.Add(id);
            }
        }

        var (text, names) = CSharpWriter.Write(expression, marks);

        // The same body can be reached through more than one type
        return new ExpressionPartModel(text, [.. members.DistinctBy(m => m.Name)],
            [.. names.Select(n => new ExpressionLinkModel(n.Start, n.Length, targets[n.Mark]))]);
    }

    // With the types of the parameters, which is what tells overloads apart
    private static string NameOf(Type owner, MemberInfo member)
    {
        var parameters = member is MethodInfo method
            ? $"({string.Join(", ", method.GetParameters().Select(p => CSharpWriter.Name(p.ParameterType)))})"
            : "";

        // Type.Name of a generic type ends with its arity, like Price`2
        return $"{owner.Name.Split('`')[0]}.{member.Name}{parameters}";
    }

    // The methods called and the members read, each with the type it is used on, in the order they are written
    private sealed class UsageFinder(ParameterExpression? parameter, Type? self) : ExpressionVisitor
    {
        public List<(MemberInfo Member, Type Type, Expression Node)> Usages { get; } = [];

        protected override Expression VisitMember(MemberExpression node)
        {
            // Captured variables are members of a constant, not of what is computed over
            if (node.Expression is not (null or ConstantExpression))
                Usages.Add((node.Member, TypeOf(node.Expression), node));
            return base.VisitMember(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            Usages.Add((node.Method, node.Object is null ? node.Method.DeclaringType! : TypeOf(node.Object), node));
            return base.VisitMethodCall(node);
        }

        // Inside a body "this" is typed as the class the body is written in, while the object may be of a subclass
        private Type TypeOf(Expression instance)
            => instance == parameter && self is not null && instance.Type.IsAssignableFrom(self) ? self : instance.Type;
    }
}
