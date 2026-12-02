using Anton.Utilities.Parsing;

namespace Anton.Utilities.Parsing.Tests;

public sealed class LexerHelperTests
{
    [Fact]
    public void FindOffset_ReturnsOffsetForInteriorAndEndSlices()
    {
        var buffer = "abcdef".AsSpan();
        var tail = buffer[2..];

        var middleOffset = LexerHelper.FindOffset(a: tail[3..], b: tail);
        var startOffset = LexerHelper.FindOffset(a: tail, b: tail);
        var endOffset = LexerHelper.FindOffset(a: tail[tail.Length..], b: tail);

        Assert.Equal(expected: 3, actual: middleOffset);
        Assert.Equal(expected: 0, actual: startOffset);
        Assert.Equal(expected: tail.Length, actual: endOffset);
    }

    [Fact]
    public void FindOffset_ReturnsNullOutsideSpanBounds()
    {
        var buffer = "abcdef".AsSpan();
        var middle = buffer.Slice(start: 2, length: 2);

        var beforeOffset = LexerHelper.FindOffset(a: buffer[..1], b: middle);
        var afterOffset = LexerHelper.FindOffset(a: buffer[5..], b: middle);

        Assert.Null(beforeOffset);
        Assert.Null(afterOffset);
    }
}
