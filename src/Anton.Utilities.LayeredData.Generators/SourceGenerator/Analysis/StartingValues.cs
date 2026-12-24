using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Tells whether the starting value of a property sets anything.</summary>
internal static class StartingValues
{
    public static bool IsNull(ExpressionSyntax expression)
    {
        var inner = expression;
        while (inner is PostfixUnaryExpressionSyntax { RawKind: (int) SyntaxKind.SuppressNullableWarningExpression } suppressed)
        {
            inner = suppressed.Operand;
        }

        return inner.Kind()
            is SyntaxKind.NullLiteralExpression
            or SyntaxKind.DefaultLiteralExpression
            or SyntaxKind.DefaultExpression;
    }

    /// <summary>Whether the value is <c>new()</c> without anything more.</summary>
    public static bool IsPlainNew(ExpressionSyntax expression)
    {
        if (expression is not BaseObjectCreationExpressionSyntax creation)
        {
            return false;
        }

        bool hasArguments = creation.ArgumentList is { Arguments.Count: > 0 };
        bool hasInitializer = creation.Initializer is { Expressions.Count: > 0 };
        if (!hasArguments && !hasInitializer)
        {
            return true;
        }

        return false;
    }

    /// <summary>Whether the value is a member with the name, like <c>OptionalDelay.Null</c>.</summary>
    public static bool IsNamed(ExpressionSyntax expression, string name)
    {
        var member = expression is InvocationExpressionSyntax call ? call.Expression : expression;
        return member is MemberAccessExpressionSyntax { Name.Identifier.ValueText: var actual } && actual == name;
    }

    /// <summary>Whether a collection starts with items, or could.</summary>
    public static bool HasItems(
        ExpressionSyntax expression,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        return expression switch
        {
            CollectionExpressionSyntax collection => collection.Elements.Count > 0,
            ArrayCreationExpressionSyntax array => !IsEmpty(array),
            BaseObjectCreationExpressionSyntax { Initializer.Expressions.Count: > 0 } => true,
            BaseObjectCreationExpressionSyntax creation => CopiesItems(
                creation: creation,
                compilation: compilation,
                cancellationToken: cancellationToken),
            _ => !IsNamed(expression: expression, name: "Empty"),
        };
    }

    private static bool IsEmpty(ArrayCreationExpressionSyntax array)
    {
        if (array.Initializer is { } initializer)
        {
            if (initializer.Expressions.Count == 0)
            {
                return true;
            }

            return false;
        }
        return array.Type.RankSpecifiers[0].Sizes is [LiteralExpressionSyntax { Token.Value: 0 }];
    }

    /// <summary>Tells <c>new(items)</c> from <c>new(comparer)</c> and <c>new(capacity)</c>.</summary>
    private static bool CopiesItems(
        BaseObjectCreationExpressionSyntax creation,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        var model = compilation.GetSemanticModel(creation.SyntaxTree);
        var info = model.GetSymbolInfo(expression: creation, cancellationToken: cancellationToken);
        return info.Symbol is IMethodSymbol constructor
            && constructor.Parameters.Any(x => Collections.Find(x.Type) is not null);
    }
}
