using LLL.AutoCompute.EFCore.Explorer.Internal;
using System.Linq.Expressions;
using System.Reflection;
using AwesomeAssertions;
using LLL.AutoCompute.EFCore;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class ComputedDescriptionTests
{
    private class Item
    {
        public int Id { get; set; }
        public int Quantity { get; set; }

        [AutoCompute(FromMember = nameof(Double))]
        public int Kept { get; private set; }

        [AutoCompute(FromMember = nameof(Double))]
        public int Replaced { get; private set; }

        public static Expression<Func<Item, int>> Double => i => i.Quantity * 2;
    }

    private class ItemsContext(DbContextOptions<ItemsContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Item>().ComputedProperty(i => i.Replaced, i => i.Quantity * 3);
    }

    [Theory]
    [InlineData("Kept", "i => i.Quantity * 2")]
    [InlineData("Replaced", "i => i.Quantity * 3")]
    public async Task Shows_the_configuration_that_runs(string member, string expected)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        var builder = new DbContextOptionsBuilder<ItemsContext>();
        builder.UseSqlite(connection).UseAutoCompute();
        using var context = new ItemsContext(builder.Options);
        var computed = context.Model.GetAllComputedMembers().Single(c => c.Property.Name == member);

        var model = await AutoComputeExplorerHelper.MapComputed(computed, context);

        model.RawExpression.Text.Should().Be(expected);
    }

    [Fact]
    public async Task Members_with_a_body_can_be_opened_one_level_at_a_time()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        var builder = new DbContextOptionsBuilder<OrdersContext>();
        builder.UseSqlite(connection).UseAutoCompute(c =>
        {
            c.AddExpressionResolver(new BodiesResolver());
            c.ConfigureAnalyzer((_, analyzer) => analyzer.AddExpressionModifier(new ExpandTriple().Visit));
        });
        using var context = new OrdersContext(builder.Options);
        var computed = context.Model.GetAllComputedMembers().Single();

        var model = await AutoComputeExplorerHelper.MapComputed(computed, context);

        // Sum has no body, and what Triple calls stays a call until it is opened
        var method = model.RawExpression.Members.Should().ContainSingle().Subject;
        method.Name.Should().Be("Line.Triple()");
        // And its name in the text says it opens it
        var link = model.RawExpression.Links.Should().ContainSingle().Subject;
        model.RawExpression.Text.Substring(link.Start, link.Length).Should().Be("Triple");
        link.Id.Should().Be(method.Name);
        method.Body.Text.Should().Be("l => l.Twice() + l.Quantity");
        var inner = method.Body.Members.Should().ContainSingle().Subject;
        inner.Body.Text.Should().Be("l => l.Base * 2");
        var property = inner.Body.Members.Should().ContainSingle().Subject;
        property.Name.Should().Be("Line.Base");
        property.Body.Text.Should().Be("l => l.Quantity");
    }

    [Fact]
    public void A_subclass_stays_the_type_of_this_inside_the_bodies_of_its_base()
    {
        Expression<Func<GiftCart, int>> computed = c => c.Total();

        var model = ExpressionText.Describe(computed, [], (member, type) =>
        {
            Expression<Func<Cart, int>> total = c => c.Fee() + 1;
            Expression<Func<Cart, int>> fee = c => 1;
            Expression<Func<GiftCart, int>> giftFee = g => 2;

            return member.Name == nameof(Cart.Total) ? total : type == typeof(GiftCart) ? giftFee : fee;
        });

        var opened = model.Members.Should().ContainSingle().Which.Body.Members.Should().ContainSingle().Subject;
        opened.Name.Should().Be("GiftCart.Fee()");
        opened.Body.Text.Should().Be("g => 2");
    }

    private class Cart
    {
        public int Total() => Fee() + 1;
        public virtual int Fee() => 1;
    }

    private class GiftCart : Cart
    {
        public override int Fee() => 2;
    }

    [Fact]
    public void Shows_captured_variables_and_implicit_conversions_as_written()
    {
        var rate = 2;
        int[] sizes = [1, 2];
        Expression<Func<Line, bool>> expression = l => l.Quantity * rate > 0 && sizes.Contains(l.Quantity);

        var text = CSharpWriter.Write(expression);

        text.Should().Be("l => l.Quantity * rate > 0 && sizes.Contains(l.Quantity)");
    }

    [Fact]
    public void Writes_what_ToString_hides_or_changes()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new("nl-NL");
        try
        {
            Text(l => Math.Round(l.Quantity * 1.5m, 2)).Should().Be("l => Math.Round((decimal)l.Quantity * 1.5m, 2)");
            Text(l => l.Items.OfType<string>().Count()).Should().Be("l => l.Items.OfType<string>().Count()");
            Text(l => ((SpecialSample)l.Other).Extra).Should().Be("l => ((SpecialSample)l.Other).Extra");
            Text(l => l.Other is SpecialSample).Should().Be("l => l.Other is SpecialSample");
            Text(l => l.Items[0]).Should().Be("l => l.Items[0]");
            Text(l => new List<int> { l.Quantity, 2 }).Should().Be("l => new List<int> { l.Quantity, 2 }");
            Text(l => new { l.Quantity }).Should().Be("l => new { Quantity = l.Quantity }");
            Text(l => l.Initial == 'a').Should().Be("l => l.Initial == 'a'");
            Text(l => l.Note == "say \"hi\"\n").Should().Be("l => l.Note == \"say \\\"hi\\\"\\n\"");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }

        static string Text<T>(Expression<Func<Sample, T>> expression) => CSharpWriter.Write(expression);
    }

    [Fact]
    public void Breaks_long_expressions_the_way_they_are_written_by_hand()
    {
        Expression<Func<Sample, string>> cases = sample =>
            sample.Quantity > 1000 ? "a quantity that is very large indeed"
            : sample.Quantity > 100 && sample.Initial == 'a' ? "a quantity that is large"
            : "small";

        CSharpWriter.Write(cases).Should().Be("""
            sample =>
              sample.Quantity > 1000
                ? "a quantity that is very large indeed"
                : sample.Quantity > 100 && sample.Initial == 'a'
                ? "a quantity that is large"
                : "small"
            """.ReplaceLineEndings("\n"));

        Expression<Func<Sample, int>> chain = sample => sample.Items
            .OfType<string>().Where(text => text.Length > sample.Quantity).Select(text => text.Length).Sum();

        CSharpWriter.Write(chain).Should().Be("""
            sample =>
              sample.Items
                .OfType<string>()
                .Where(text => text.Length > sample.Quantity)
                .Select(text => text.Length)
                .Sum()
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Overloads_open_their_own_bodies()
    {
        Expression<Func<Sample, int>> computed = s => s.Total() + s.Total(2);

        var model = ExpressionText.Describe(computed, [], (member, _) =>
        {
            Expression<Func<Sample, int>> alone = s => 1;
            Expression<Func<Sample, int, int>> times = (s, factor) => factor;

            return ((MethodInfo)member).GetParameters().Length == 0 ? alone : times;
        });

        model.Members.Select(m => m.Body.Text).Should().Equal("s => 1", "(s, factor) => factor");
        model.Links.Select(l => l.Id).Should().Equal("Sample.Total()", "Sample.Total(int)");
    }

    private class Sample
    {
        public int Total() => Total(1);
        public int Total(int factor) => Quantity * factor;
        public int Quantity { get; set; }
        public Sample Other { get; set; } = null!;
        public List<object> Items { get; set; } = [];
        public char Initial { get; set; }
        public string Note { get; set; } = "";
    }

    private class SpecialSample : Sample
    {
        public int Extra { get; set; }
    }

    private class Order
    {
        public int Id { get; set; }
        public int Total { get; private set; }
        public List<Line> Lines { get; set; } = [];
    }

    private class Line
    {
        public int Id { get; set; }
        public int Quantity { get; set; }
        public Order Order { get; set; } = null!;

        public int Triple() => Twice() + Quantity;
        public int Twice() => Base * 2;
        public int Base => Quantity;
    }

    private class OrdersContext(DbContextOptions<OrdersContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Order>().ComputedProperty(o => o.Total, o => o.Lines.Sum(l => l.Triple()));
    }

    // What a generator would give for these members
    private class BodiesResolver : IExpressionResolver
    {
        public LambdaExpression? Resolve(MemberInfo member, Type type)
        {
            Expression<Func<Line, int>> triple = l => l.Twice() + l.Quantity;
            Expression<Func<Line, int>> twice = l => l.Base * 2;
            Expression<Func<Line, int>> based = l => l.Quantity;

            return member.Name switch
            {
                nameof(Line.Triple) => triple,
                nameof(Line.Twice) => twice,
                nameof(Line.Base) => based,
                _ => null,
            };
        }
    }

    private class ExpandTriple : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node)
            => node.Method.Name == nameof(Line.Triple)
                ? Expression.Multiply(Expression.Property(node.Object!, nameof(Line.Quantity)), Expression.Constant(3))
                : base.VisitMethodCall(node);
    }
}
