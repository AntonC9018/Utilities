namespace Anton.Utilities.BasicOperations.Tests;

public sealed class NestingTests
{
    [Fact]
    public void ObjectsThatPointAtEachOtherAreRefused()
    {
        var folder = new Folder();
        folder.Folders = [folder];

        Assert.Throws<InsufficientExecutionStackException>(() => FolderOperations.Instance.Copy(folder));
        Assert.Throws<InsufficientExecutionStackException>(() => FolderOperations.Instance.Merge(
            from: folder,
            into: null,
            context: default));
    }

    [Fact]
    public void AnImmutablePropertyCanPointBack()
    {
        var folder = new Folder();
        folder.Folders =
        [
            new()
            {
                Parent = folder,
            },
        ];

        var copy = FolderOperations.Instance.Copy(folder);

        Assert.Same(expected: folder, actual: copy.Folders![0].Parent);
    }

    [Fact]
    public void AListMergedIntoItselfStaysTheSame()
    {
        var folder = new Folder
        {
            Folders =
            [
                new()
                {
                    Name = "a",
                },
                new()
                {
                    Name = "b",
                },
            ],
        };

        FolderOperations.Instance.Merge(
            from: folder,
            into: folder,
            context: default);

        Assert.Equal(expected: ["a", "b"], actual: folder.Folders.Select(x => x.Name));
    }
}
