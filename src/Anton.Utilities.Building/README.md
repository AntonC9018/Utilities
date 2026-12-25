# Anton.Utilities.Building

Turns a class whose values can be missing into one whose values are final: checked, with defaults
filled in, and read-only. A source generator writes the second class and the code between
them.

```csharp
using Anton.Utilities.Building;

[Built]
public sealed class Order
{
    public string? Customer { get; set; }
    [Default(1)] public int? Priority { get; set; }
    [Optional] public string? Comment { get; set; }
}

BuiltOrder order = new Order { Customer = "Ana" }.Build();
string customer = order.Customer;
int priority = order.Priority;
```

- A value that is still missing throws `RequiredValueMissingException`, which names the class and
  the property. `[Optional]` lets it stay null, and `[Default(value)]` and
  `[DefaultMethod(nameof(Method))]` fill it in.
- Attributes from `System.ComponentModel.DataAnnotations`, such as `[Range]`, are checked.
- `[Validate]` marks a static method that takes the built class, and throws or returns the problems
  as `IEnumerable<string>`. All the problems end up in one `InvalidValuesException`.
- A nested class or list item gets its own built class when it has `[Built]`. Otherwise the built
  class holds it as it is.
- Lists and other collections are shared with the source object and only shown as read-only, so
  don't change the source after building it. A config from `ConstructValue` is a new object.
- When the result has to look different, write a class that implements `IDataMapper<TFrom, TTo>`,
  and the generated code uses it wherever a `TFrom` is built. `OrderMapper.Instance` is the
  generated one.
