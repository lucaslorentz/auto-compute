using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class CSharpWriterTests
{
    private enum Status { Pending, Done }

    private record Order(Status Status, Status? Previous, int Quantity);

    [Fact]
    public void Enum_comparisons_show_the_names()
    {
        Expression<Func<Order, bool>> expression =
            o => o.Status == Status.Done && o.Previous != Status.Pending && o.Status > Status.Pending && o.Quantity == 1;

        var text = CSharpWriter.Write(expression);

        text.Should().Contain("== Status.Done")
            .And.Contain("!= Status.Pending")
            .And.Contain("> Status.Pending")
            .And.Contain("o.Quantity == 1");
    }

    [Fact]
    public void Conversions_between_numbers_stay_written()
    {
        Expression<Func<Order, double>> expression = o => (double)o.Quantity / 3;

        CSharpWriter.Write(expression).Should().Contain("(double)o.Quantity");
    }

    [Fact]
    public void A_cast_to_a_nullable_number_keeps_the_question_mark()
    {
        Expression<Func<short[], int>> widened = values => values.Sum(v => (int?)v) ?? 0;
        Expression<Func<int[], int>> lifted = values => values.Sum(v => (int?)v) ?? 0;

        CSharpWriter.Write(widened).Should().Be("values => values.Sum(v => (int?)v) ?? 0");
        CSharpWriter.Write(lifted).Should().Be("values => values.Sum(v => (int?)v) ?? 0");
    }

    [Fact]
    public void A_result_that_only_becomes_nullable_has_no_cast()
    {
        Expression<Func<int, int?>> expression = value => value;

        CSharpWriter.Write(expression).Should().Be("value => value");
    }

    [Fact]
    public void An_enum_compared_with_a_fraction_keeps_the_numbers()
    {
        Expression<Func<Order, bool>> expression = o => (double)o.Status > 1.5;

        CSharpWriter.Write(expression).Should().Contain("> 1");
    }

    [Fact]
    public void Characters_of_a_string_are_read_by_index()
    {
        Expression<Func<string, char>> expression = text => text[0];

        CSharpWriter.Write(expression).Should().Be("text => text[0]");
    }

    [Fact]
    public void Literals_and_keyword_types_are_written_as_in_the_source()
    {
        Expression<Func<Order, bool>> expression = o =>
            o.Quantity * 1.5f > 0 && o.Quantity * 2.0 > 0 && o.Quantity + 5L > 0 && string.IsNullOrEmpty(string.Empty);

        CSharpWriter.Write(expression).Should()
            .Contain("* 1.5f").And.Contain("* 2d").And.Contain("+ 5L")
            .And.Contain("string.IsNullOrEmpty(string.Empty)");
    }

    [Fact]
    public void A_double_negation_is_not_a_decrement()
    {
        Expression<Func<Order, int>> expression = o => -(-o.Quantity);

        CSharpWriter.Write(expression).Should().Be("o => -(-o.Quantity)");
    }

}
