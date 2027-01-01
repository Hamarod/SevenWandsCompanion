namespace SevenwandsConsoleTool.Tests;

/// <summary>Une écriture de stock qui échoue est retentée, sans perdre ni doubler la récolte.</summary>
public sealed class PendingHarvestsTests
{
    private readonly PendingHarvests _pending = new();
    private readonly List<HarvestEvent> _written = new();

    private Task Write(HarvestEvent harvest)
    {
        _written.Add(harvest);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Flush_WritesInOrderOnce()
    {
        _pending.Add(new HarvestEvent(1, 1));
        _pending.Add(new HarvestEvent(2, 1));

        await _pending.FlushAsync(Write);
        await _pending.FlushAsync(Write);

        Assert.Equal([new HarvestEvent(1, 1), new HarvestEvent(2, 1)], _written);
    }

    [Fact]
    public async Task AFailedWrite_IsKeptForTheNextFlush()
    {
        _pending.Add(new HarvestEvent(1, 1));

        await Assert.ThrowsAsync<IOException>(() => _pending.FlushAsync(_ => throw new IOException()));
        await _pending.FlushAsync(Write);

        Assert.Equal([new HarvestEvent(1, 1)], _written);
    }
}
