using System.ComponentModel.DataAnnotations;

namespace Anton.Utilities.Building.Tests;

public sealed class BuildingTests
{
    [Fact]
    public void DefaultsFillWhatIsMissing()
    {
        var order = new Order
        {
            Customer = "Ana",
            Lines =
            [
                new()
                {
                    Product = "Tea",
                },
            ],
        };

        var built = order.Build();

        Assert.Equal(expected: "Ana", actual: built.Customer);
        Assert.Equal(expected: 3, actual: built.Priority);
        Assert.Null(built.Comment);
        var line = Assert.Single(built.Lines);
        Assert.Equal(expected: 1, actual: line.Count);
    }

    [Fact]
    public void AMissingValueIsNamed()
    {
        var order = new Order();

        var exception = Assert.Throws<RequiredValueMissingException>(() => order.Build());

        Assert.Equal(expected: typeof(Order), actual: exception.Type);
        Assert.Equal(expected: nameof(Order.Customer), actual: exception.PropertyName);
    }

    [Fact]
    public void EveryFailedCheckIsReported()
    {
        var order = new Order
        {
            Customer = "",
            Priority = 9,
        };

        var exception = Assert.Throws<InvalidValuesException>(() => order.Build());

        Assert.Equal(expected: 2, actual: exception.Failures.Length);
        Assert.Contains(expectedSubstring: "somebody", actualString: exception.Failures[^1]);
    }

    [Fact]
    public void ObjectsThatPointAtEachOtherAreRefused()
    {
        var category = new Category();
        category.Categories.Add(category);

        Assert.Throws<InsufficientExecutionStackException>(() => category.Build());
    }

    [Fact]
    public void TheMapperCanBePassedAround()
    {
        IDataMapper<OrderLine, BuiltOrderLine> mapper = OrderLineMapper.Instance;

        var line = new OrderLine
        {
            Product = "Tea",
            Count = 2,
        };
        var built = mapper.Map(line);

        Assert.Equal(expected: 2, actual: built.Count);
    }
}

[Built]
public sealed class Category
{
    public List<Category> Categories { get; set; } = [];
}

[Built]
public sealed class Order
{
    public string? Customer { get; set; }
    [Default(3)] [Range(minimum: 1, maximum: 5)] public int? Priority { get; set; }
    [Optional] public string? Comment { get; set; }
    public List<OrderLine> Lines { get; set; } = [];

    [Validate]
    internal static IEnumerable<string> Validate(BuiltOrder order)
    {
        if (order.Customer.Length == 0)
        {
            yield return "The order has to be for somebody.";
        }
    }
}

[Built]
public sealed class OrderLine
{
    public string? Product { get; set; }
    [Default(1)] public int? Count { get; set; }
}
