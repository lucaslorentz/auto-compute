using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using ExpressiveSharp;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

// ---- Fluent API precedence and Ignore ------------------------------------------------------

public class AcOverrideContext(DbContextOptions options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AcPet>();
        modelBuilder.Entity<AcPerson>().Ignore(p => p.Description);
        modelBuilder.Entity<AcPerson>().ComputedProperty(p => p.NumberOfCats, p => p.Name.Length + 100);
    }
}

// ---- Inheritance ---------------------------------------------------------------------------

public class AcBase
{
    public int Id { get; set; }
    public int Value { get; set; }

    [AutoCompute(FromMember = nameof(CalculateDoubled))]
    public int Doubled { get; protected set; }

    [Expressive]
    private int CalculateDoubled() => Value * 2;
}

public class AcDerived : AcBase
{
    public string? Extra { get; set; }
}

public class AcInheritanceContext(DbContextOptions options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AcBase>();
        modelBuilder.Entity<AcDerived>();
    }
}

// ---- [NotMapped] ---------------------------------------------------------------------------

public class AcNotMapped
{
    public int Id { get; set; }
    public string Name { get; set; } = "";

    [NotMapped, AutoCompute(FromMember = nameof(CalculateLength))]
    public int Length { get; protected set; }

    [Expressive]
    private int CalculateLength() => Name.Length;
}

// ---- Invalid declarations: each one is its own entity so the model fails in isolation -------

// Overloaded name: the parameterless overload is the computation, the others are unrelated members.
public class AcOverloaded
{
    public int Id { get; set; }
    public int Source { get; set; }
    public string Text { get; set; } = "";

    [AutoCompute(FromMember = nameof(Calc))] public int Value { get; protected set; }

    [Expressive] private int Calc() => Source * 2;
    [Expressive] private int Calc(int x) => Source + x;
    [Expressive] private int Calc(string s) => s.Length + 1000;
    [Expressive] private long Calc(long x) => x;
    [Expressive] private int Calc<T>(T x) where T : class => 5000;
}

public class AcWrongReturnType
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(Calc))] public int Value { get; protected set; }
    [Expressive] private long Calc() => 1;
}

public class AcHasParameters
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(Calc))] public int Value { get; protected set; }
    [Expressive] private int Calc(int x) => x;
}

public class AcNoSetter
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(Calc))] public int Value => 1;
    [Expressive] private int Calc() => 1;
}

public class AcCyclic
{
    public int Id { get; set; }
    [AutoCompute(FromMember = nameof(Calc))] public int Count { get; protected set; }
    [Expressive] private int Calc() => Count + 1;
}

// ---- Change tracking strategy without original values --------------------------------------

// ---- TPH with a virtual [Expressive] computation overridden by the subclasses ----------------

public class AcShape
{
    public int Id { get; set; }
    public int W { get; set; } = 2;
    public int H { get; set; } = 3;

    [AutoCompute(FromMember = nameof(Area))] public int AreaValue { get; protected set; }

    [Expressive] public virtual int Area() => W * H;
}

public class AcSquare : AcShape
{
    [Expressive] public override int Area() => W * W;
}

public class AcRound : AcShape
{
    public int R { get; set; } = 5;
    [Expressive] public override int Area() => R * R * 3;
}

public class AcShapeContext(DbContextOptions options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AcShape>();
        modelBuilder.Entity<AcSquare>();
        modelBuilder.Entity<AcRound>();
    }
}

/// <summary>A chain of members calling each other: the resolver must expand every level.</summary>
public class AcNestedExpressive
{
    public int Id { get; set; }
    public int N { get; set; }

    [AutoCompute(FromMember = nameof(Top))] public int V { get; protected set; }
    [Expressive] private int Top() => Mid() * 2;
    [Expressive] private int Mid() => Low() + 1;
    [Expressive] private int Low() => N + 10;
}
