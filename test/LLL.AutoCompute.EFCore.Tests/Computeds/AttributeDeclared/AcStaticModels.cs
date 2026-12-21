using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

/// <summary>The three static flavours: they need no resolver at all.</summary>
public class AcStaticFlavours
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int N { get; set; }

    [AutoCompute(FromMember = nameof(FromField))] public int A { get; protected set; }
    private static readonly Expression<Func<AcStaticFlavours, int>> FromField = e => e.N * 2;

    [AutoCompute(FromMember = nameof(FromProperty))] public int B { get; protected set; }
    private static Expression<Func<AcStaticFlavours, int>> FromProperty => e => e.N + 1;

    [AutoCompute(FromMember = nameof(FromMethod))] public int C { get; protected set; }
    private static Expression<Func<AcStaticFlavours, int>> FromMethod() => e => e.Name.Length;
}

/// <summary>Computation declared with the attribute, rewritten by an expression modifier.</summary>
public class AcModified
{
    public int Id { get; set; }
    public int N { get; set; }

    [AutoCompute(FromMember = nameof(Plain))] public int V { get; protected set; }
    private static readonly Expression<Func<AcModified, int>> Plain = e => e.N;
}

public class AcCustomExpanded
{
    public int Id { get; set; }
    public int Seed { get; set; }

    [AutoCompute(FromMember = nameof(Magic))] public int V { get; protected set; }
    private int Magic() => 0;   // never evaluated: an expression modifier replaces the call
}

/// <summary>An expression modifier written from scratch, as an in-house generator integration would be.</summary>
public static class MagicExpander
{
    public static Expression Expand(Expression expression) => new Visitor().Visit(expression);

    private sealed class Visitor : ExpressionVisitor
    {
        // The computation must read something the lib can observe: Seed + 40.
        protected override Expression VisitMethodCall(MethodCallExpression node)
            => node.Method.Name == "Magic"
                ? Expression.Add(Expression.Property(node.Object!, nameof(AcCustomExpanded.Seed)), Expression.Constant(40))
                : base.VisitMethodCall(node);
    }
}

public class AcStaticNotExpression
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(Calc))] public int Value { get; protected set; }
    private static int Calc => 7;
}

public class AcStaticNull
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(Calc))] public int Value { get; protected set; }
    private static readonly Expression<Func<AcStaticNull, int>>? Calc = null;
}

public class AcOtherTypeInstance
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(AcOtherTypeInstanceCalcs.Calc), FromType = typeof(AcOtherTypeInstanceCalcs))]
    public int Value { get; protected set; }
}

public class AcOtherTypeInstanceCalcs
{
    public int Calc() => 1;
}

public class AcMissingMember
{
    public int Id { get; set; }
    [AutoCompute(FromMember = "DoesNotExist")] public int Value { get; protected set; }
}

public class AcWrongStaticType
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(Calc))] public int Value { get; protected set; }
    private static Expression<Func<AcWrongStaticType, long>> Calc => e => 1L;
}

/// <summary>No generator marked the member: an instance method, no [Expressive].</summary>
public class AcNotExpressive
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    [AutoCompute(FromMember = nameof(Calc))] public int Value { get; protected set; }
    private int Calc() => Name.Length;   // missing [Expressive]
}

public class AcSingleEntityContext<TEntity>(DbContextOptions options, Action<ModelBuilder>? configure = null)
    : DbContext(options) where TEntity : class
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TEntity>();
        configure?.Invoke(modelBuilder);
    }
}

/// <summary>The computation lives in another class, pointed to by <c>DeclaringType</c>.</summary>
public class AcOtherType
{
    public int Id { get; set; }
    public int N { get; set; }

    [AutoCompute(FromMember = nameof(AcOtherTypeCalcs.Tripled), FromType = typeof(AcOtherTypeCalcs))]
    public int V { get; protected set; }
}

public static class AcOtherTypeCalcs
{
    public static readonly Expression<Func<AcOtherType, int>> Tripled = e => e.N * 3;
}

/// <summary>Declared in another class that has no such member.</summary>
public class AcOtherTypeMissing
{
    public int Id { get; set; }

    [AutoCompute(FromMember = "Missing", FromType = typeof(AcOtherTypeCalcs))]
    public int V { get; protected set; }
}

/// <summary>Declared with the attribute and with the fluent API: the fluent one wins.</summary>
public class AcPrecedence
{
    public int Id { get; set; }
    public int N { get; set; }

    [AutoCompute(FromMember = nameof(FromAttribute))] public int V { get; protected set; }
    private static readonly Expression<Func<AcPrecedence, int>> FromAttribute = e => e.N * 2;
}
