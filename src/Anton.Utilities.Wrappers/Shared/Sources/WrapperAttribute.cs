using System;

namespace Anton.Utilities.Wrappers;

[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class WrapperAttribute : Attribute
{
    public Type? OptionalType { get; set; }

    public string? NullSentinelMember { get; set; }
}
