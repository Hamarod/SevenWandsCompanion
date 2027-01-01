namespace SevenwandsConsoleTool.Tests;

/// <summary>Une récolte ne doit pas être effacée par une page qui enregistre des données lues avant elle.</summary>
public sealed class BusinessDataStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("harvest-tests-").FullName;
    private readonly BusinessDataStore _store = new();

    private string FilePath => Path.Combine(_folder, "Business.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Task Seed(int quantity) =>
        _store.SaveAsync(FilePath, new BusinessData { IngredientStocks = [new IngredientStock(1, quantity)] });

    private async Task<int> Owned(int ingredientId = 1) =>
        (await _store.LoadAsync(FilePath)).IngredientStocks.Single(s => s.IngredientId == ingredientId).QuantityOwned;

    [Fact]
    public async Task AddToStock_Increments()
    {
        await Seed(10);

        await _store.AddToStockAsync(FilePath, 1, 2);

        Assert.Equal(12, await Owned());
    }

    [Fact]
    public async Task AddToStock_CreatesAMissingFileWithTheStartingCategories()
    {
        await _store.AddToStockAsync(FilePath, 1, 2);

        Assert.Equal(2, await Owned());
        Assert.Equal(BusinessData.CreateDefault().Categories, (await _store.LoadAsync(FilePath)).Categories);
    }

    [Fact]
    public async Task AddToStock_CreatesTheStockLine()
    {
        await Seed(10);

        await _store.AddToStockAsync(FilePath, 7, 1);

        Assert.Equal(1, await Owned(7));
    }

    [Fact]
    public async Task AddToStock_NeverGoesBelowZero()
    {
        await Seed(1);

        await _store.AddToStockAsync(FilePath, 1, -5);

        Assert.Equal(0, await Owned());
    }

    [Fact]
    public async Task SavingDataLoadedBeforeAHarvest_KeepsTheHarvest()
    {
        await Seed(10);
        var stale = await _store.LoadAsync(FilePath);
        await _store.AddToStockAsync(FilePath, 1, 2);
        stale.Treasury = 50;

        await _store.SaveAsync(FilePath, stale);

        Assert.Equal(12, await Owned());
        Assert.Equal(50, (await _store.LoadAsync(FilePath)).Treasury);
    }

    [Fact]
    public async Task SavingTheSameDataTwice_CountsTheHarvestOnce()
    {
        await Seed(10);
        var stale = await _store.LoadAsync(FilePath);
        await _store.AddToStockAsync(FilePath, 1, 2);

        await _store.SaveAsync(FilePath, stale);
        await _store.SaveAsync(FilePath, stale);

        Assert.Equal(12, await Owned());
    }

    [Fact]
    public async Task RebuiltDataCarryingItsSequence_KeepsTheHarvest()
    {
        await Seed(10);
        long sequence = (await _store.LoadAsync(FilePath)).HarvestSequence;
        await _store.AddToStockAsync(FilePath, 1, 2);

        // Cas de la page Business : un nouvel objet, reconstruit depuis des valeurs d'avant la récolte.
        var rebuilt = new BusinessData { IngredientStocks = [new IngredientStock(1, 10)], HarvestSequence = sequence };
        await _store.SaveAsync(FilePath, rebuilt);

        Assert.Equal(12, await Owned());
    }

    [Fact]
    public async Task ConcurrentHarvests_AreAllKept()
    {
        await Seed(0);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _store.AddToStockAsync(FilePath, 1, 1)));

        Assert.Equal(20, await Owned());
    }

    [Fact]
    public async Task TheSequence_IsNotWrittenToTheFile()
    {
        await Seed(1);
        await _store.AddToStockAsync(FilePath, 1, 1);

        Assert.DoesNotContain("HarvestSequence", await File.ReadAllTextAsync(FilePath), StringComparison.OrdinalIgnoreCase);
    }
}
