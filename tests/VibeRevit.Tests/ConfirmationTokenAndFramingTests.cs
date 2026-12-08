using VibeRevit.Contracts;
using VibeRevit.Logic;
using Xunit;

namespace VibeRevit.Tests;

public sealed class ConfirmationTokenAndFramingTests
{
    [Fact]
    public void ConfirmationToken_ValidatesAndRejectsTamperingOrExpiry()
    {
        var now = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
        var svc = new ConfirmationTokenService(ttl: TimeSpan.FromMinutes(10), clock: () => now);
        var hash = ConfirmationTokenService.HashArgs("{\"ids\":[1,2,3]}");

        var token = svc.Issue("delete_elements", "Home_ARC_mcp-test", hash);

        Assert.True(svc.Validate(token, "delete_elements", "Home_ARC_mcp-test", hash).Valid);
        Assert.False(svc.Validate(token, "delete_elements", "Home_ARC", hash).Valid);
        Assert.False(svc.Validate(token, "other_op", "Home_ARC_mcp-test", hash).Valid);
        Assert.False(svc.Validate(token + "x", "delete_elements", "Home_ARC_mcp-test", hash).Valid);

        // Advance past expiry
        now = now.AddMinutes(11);
        var expired = svc.Validate(token, "delete_elements", "Home_ARC_mcp-test", hash);
        Assert.False(expired.Valid);
        Assert.Contains("expired", expired.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PipeFraming_RoundTripsMultipleFramesWithUnicode()
    {
        using var ms = new MemoryStream();
        var req1 = new PipeRequest("r1", CommandNames.Ping, UnitSystem: "mm");
        var resp1 = new PipeResponse("r1", Ok: true, Warnings: ["Cốt sàn bê tông SSL +0.40 m"], UndoGroup: "MCP: test");

        await PipeFraming.WriteJsonAsync(ms, req1);
        await PipeFraming.WriteJsonAsync(ms, resp1);
        ms.Position = 0;

        var gotReq = await PipeFraming.ReadJsonAsync<PipeRequest>(ms);
        var gotResp = await PipeFraming.ReadJsonAsync<PipeResponse>(ms);
        var eof = await PipeFraming.ReadJsonAsync<PipeRequest>(ms);

        Assert.Equal("r1", gotReq?.Id);
        Assert.Equal(CommandNames.Ping, gotReq?.Method);
        Assert.Equal("Cốt sàn bê tông SSL +0.40 m", gotResp?.Warnings?[0]);
        Assert.Null(eof);
    }

    [Fact]
    public void Pagination_SlicesAndProducesCursor()
    {
        var items = Enumerable.Range(1, 120).ToList();
        var (page1, info1) = Pagination.Slice(items, offset: 0, limit: 50);
        Assert.Equal(50, page1.Count);
        Assert.Equal(120, info1.Total);
        Assert.Equal("50", info1.NextCursor);

        var (page3, info3) = Pagination.Slice(items, offset: 100, limit: 50);
        Assert.Equal(20, page3.Count);
        Assert.Null(info3.NextCursor);
    }
}
