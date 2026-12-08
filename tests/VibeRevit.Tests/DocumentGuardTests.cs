using VibeRevit.Contracts;
using VibeRevit.Logic;
using Xunit;

namespace VibeRevit.Tests;

public sealed class DocumentGuardTests
{
    private readonly DocumentGuard _guard = new();

    [Theory]
    [InlineData("Home_ARC", null, true)]
    [InlineData("Home_ARC.rvt", null, true)]
    [InlineData("Home_ARC", @"D:\Projects\VibeHome\ARCH\Model\Home_ARC.rvt", true)]
    [InlineData("Home_STR", @"D:\Projects\VibeHome\STR\Home_STR.rvt", true)]
    [InlineData("Home_MEP", null, true)]
    [InlineData("Home_ARC_detached", null, true)]
    [InlineData("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", false)]
    [InlineData("Home_STR_mcp-test.rvt.rvt", null, false)]
    [InlineData("Project1", "", false)]
    public void IsProtectedDocument_ClassifiesProductionVsScratch(string title, string? path, bool expectedProtected)
    {
        Assert.Equal(expectedProtected, _guard.IsProtectedDocument(title, path));
    }

    [Fact]
    public void GeometryWrite_OnProductionHomeArc_IsHardBlockedEvenInFullWrite()
    {
        var decision = _guard.Evaluate(
            "Home_ARC",
            @"D:\Projects\VibeHome\ARCH\Model\Home_ARC.rvt",
            WriteTier.GeometryNew,
            AccessMode.FullWrite,
            allowProtectedGeometry: false);

        Assert.False(decision.Allowed);
        Assert.True(decision.IsProtectedDocument);
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, decision.ErrorCode);
    }

    [Fact]
    public void GeometryWrite_OnProductionHomeStr_RequiresExplicitOverride()
    {
        var blocked = _guard.Evaluate("Home_STR.rvt", null, WriteTier.GeometryModify, AccessMode.FullWrite, allowProtectedGeometry: false);
        Assert.False(blocked.Allowed);
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, blocked.ErrorCode);

        var overridden = _guard.Evaluate("Home_STR.rvt", null, WriteTier.GeometryModify, AccessMode.FullWrite, allowProtectedGeometry: true);
        Assert.True(overridden.Allowed);
    }

    [Fact]
    public void InfoWrite_OnProductionHomeArc_IsAllowedInInfoWriteMode()
    {
        var decision = _guard.Evaluate("Home_ARC.rvt", null, WriteTier.InfoWrite, AccessMode.InfoWrite);
        Assert.True(decision.Allowed);
        Assert.True(decision.IsProtectedDocument);
    }

    [Fact]
    public void InfoWrite_BlockedInReadOnlyMode()
    {
        var decision = _guard.Evaluate("Home_ARC_mcp-test.rvt.rvt", null, WriteTier.InfoWrite, AccessMode.ReadOnly);
        Assert.False(decision.Allowed);
        Assert.Equal(ErrorCodes.ReadOnlyMode, decision.ErrorCode);
    }

    [Fact]
    public void GeometryWrite_OnScratchCopy_AllowedInFullWrite_BlockedInInfoWrite()
    {
        var inInfo = _guard.Evaluate("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", WriteTier.GeometryNew, AccessMode.InfoWrite);
        Assert.False(inInfo.Allowed);
        Assert.Equal(ErrorCodes.InsufficientWriteTier, inInfo.ErrorCode);

        var inFull = _guard.Evaluate("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", WriteTier.GeometryNew, AccessMode.FullWrite);
        Assert.True(inFull.Allowed);
        Assert.False(inFull.IsProtectedDocument);
    }

    [Fact]
    public void CombineAccessModes_AlwaysTakesMinimum()
    {
        Assert.Equal(AccessMode.ReadOnly, DocumentGuard.CombineAccessModes(AccessMode.FullWrite, AccessMode.ReadOnly));
        Assert.Equal(AccessMode.ReadOnly, DocumentGuard.CombineAccessModes(AccessMode.ReadOnly, AccessMode.FullWrite));
        Assert.Equal(AccessMode.InfoWrite, DocumentGuard.CombineAccessModes(AccessMode.FullWrite, AccessMode.InfoWrite));
        Assert.Equal(AccessMode.FullWrite, DocumentGuard.CombineAccessModes(AccessMode.FullWrite, AccessMode.FullWrite));
    }
}
