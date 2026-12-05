using ShouTech.App.Views;
using Xunit;

namespace Kern.Tests;

public sealed class MaterialDirectoryTreeTests
{
    [Fact]
    public void DirectoryParentCode_PrefersSelectedCategoryOverOperationalGroup()
    {
        var item = new MatDirListItem
        {
            Category = "CAT-10",
            GroupCode = "GRP-01"
        };

        Assert.Equal("CAT-10", item.DirectoryParentCode);
    }

    [Fact]
    public void DirectoryParentCode_UsesLegacyGroupWhenCategoryIsMissing()
    {
        var item = new MatDirListItem
        {
            Category = " ",
            GroupCode = "GRP-01"
        };

        Assert.Equal("GRP-01", item.DirectoryParentCode);
    }

    [Fact]
    public void DirectoryParentCode_IsNullWhenNoParentWasAssigned()
    {
        var item = new MatDirListItem
        {
            Category = null,
            GroupCode = null
        };

        Assert.Null(item.DirectoryParentCode);
    }
}
