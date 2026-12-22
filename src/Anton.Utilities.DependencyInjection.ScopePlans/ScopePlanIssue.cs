using System.Collections.Immutable;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

public enum ScopePlanIssueKind
{
    MissingRegistration,
    Cycle,
    DisposableValue,

    /// <summary>Several constructors can be satisfied, and Microsoft DI refuses to choose between them.</summary>
    AmbiguousConstructor,

    /// <summary>An interface, an abstract class or a class without a public constructor.</summary>
    NoConstructor,

    /// <summary>The service is registered as an open generic whose constraints its type arguments break.</summary>
    BrokenConstraint,

    /// <summary>A <c>[ServiceKey]</c> parameter has another type than the key the service is resolved with.</summary>
    ServiceKeyType,

    /// <summary>
    /// An external consumer needs a seed or an initialized value, which only planned scopes have.
    /// </summary>
    OutsidePlannedScope,

    /// <summary><c>AddHiddenNeeds</c> names a service, or a scope value, instead of the class behind it.</summary>
    MisplacedHiddenNeeds,

    ServiceLocator,
    LambdaRegistration,
}

/// <summary>
/// Errors reject the scope before any work; warnings mark spots where a missing value can only
/// fail at run time.
/// </summary>
/// <param name="Subject">The node that has the problem, usually the consumer.</param>
/// <param name="Related">
/// The dependency involved, or the cycle path. Empty when the subject itself is the problem, such as a
/// handler that a lambda registration builds.
/// </param>
public sealed record ScopePlanIssue(ScopePlanIssueKind Kind, ScopeNode Subject, ImmutableArray<ScopeNode> Related)
{
    public bool IsError
    {
        get
        {
            return Kind is not (ScopePlanIssueKind.ServiceLocator or ScopePlanIssueKind.LambdaRegistration);
        }
    }

    /// <summary>Issues are equal by content, so the same problem found twice is reported once.</summary>
    public bool Equals(ScopePlanIssue? other)
    {
        if (other is null)
        {
            return false;
        }
        if (Kind != other.Kind || Subject != other.Subject)
        {
            return false;
        }
        if (!Related.SequenceEqual(other.Related))
        {
            return false;
        }
        return true;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(Subject);
        foreach (var node in Related)
        {
            hash.Add(node);
        }
        return hash.ToHashCode();
    }

    public override string ToString()
    {
        return Kind switch
        {
            ScopePlanIssueKind.MissingRegistration => $"{Subject} needs {Related[0]}, which is not registered",
            ScopePlanIssueKind.Cycle => $"cycle: {string.Join(" -> ", Related)}",
            ScopePlanIssueKind.DisposableValue =>
                $"{Subject} is disposable; register its resource with ScopeResources instead",
            ScopePlanIssueKind.AmbiguousConstructor =>
                $"{Subject} has several constructors that can be satisfied, and none of them is the clear choice",
            ScopePlanIssueKind.NoConstructor => $"{Subject} cannot be created: it has no public constructor",
            ScopePlanIssueKind.BrokenConstraint =>
                $"{Subject} cannot be created: its type arguments break a constraint of the registered open generic",
            ScopePlanIssueKind.ServiceKeyType =>
                $"{Subject} cannot be created: its [ServiceKey] parameter has another type than the key",
            ScopePlanIssueKind.OutsidePlannedScope =>
                $"{Subject} needs {Related[0]}, which only handlers opened in a planned scope can take",
            ScopePlanIssueKind.MisplacedHiddenNeeds when Related.IsEmpty =>
                $"AddHiddenNeeds names {Subject}, which is supplied from outside, so it needs nothing",
            ScopePlanIssueKind.MisplacedHiddenNeeds =>
                $"AddHiddenNeeds names {Subject}, which {Related[0]} provides; name {Related[0]} instead",
            ScopePlanIssueKind.ServiceLocator when Related.IsEmpty =>
                $"{Subject} is opened as a handler: what it resolves is invisible to the plan",
            ScopePlanIssueKind.LambdaRegistration when Related.IsEmpty =>
                $"{Subject} is built by a lambda registration: what it needs is invisible to the plan",
            ScopePlanIssueKind.ServiceLocator =>
                $"{Subject} injects {Related[0]}: what it resolves is invisible to the plan",
            ScopePlanIssueKind.LambdaRegistration =>
                $"{Subject} needs {Related[0]}, which a lambda registration builds",
            _ => throw new ArgumentOutOfRangeException(paramName: nameof(Kind), actualValue: Kind, message: null),
        };
    }
}
