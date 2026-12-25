using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers;

/// <summary>What an update can use besides the value.</summary>
public readonly struct UpdateContext(OperationContext operation, IServiceProvider? services = null)
{
    /// <summary>Where to note what the update changes. The operations and editors take it.</summary>
    public OperationContext Operation { get; } = operation;

    /// <summary>The services that the value is constructed with.</summary>
    public IServiceProvider Services => services ?? throw new UpdateServicesMissingException();

    public static implicit operator OperationContext(UpdateContext context) => context.Operation;
}
