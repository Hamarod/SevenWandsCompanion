namespace SevenwandsConsoleTool;

/// <summary>
/// Seul accès au fichier Business.json. Les récoltes détectées pendant la session sont rejouées sur
/// toute sauvegarde de données lues avant elles : une page restée ouverte ne les efface pas.
/// </summary>
public sealed class BusinessDataStore
{
    public static BusinessDataStore Shared { get; } = new();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<(long Sequence, int IngredientId, int Delta)> _harvests = new();
    private long _sequence;

    public async Task<BusinessData> LoadAsync(string path)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { return await ReadAsync(path).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(string path, BusinessData data)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { await WriteAsync(path, data).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Ajoute (ou retire, si <paramref name="delta"/> est négatif) au stock d'une ressource et
    /// renvoie le numéro d'ordre de cette modification.
    /// </summary>
    public async Task<long> AddToStockAsync(string path, int ingredientId, int delta)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            BusinessData data;
            if (File.Exists(path))
            {
                data = await ReadAsync(path).ConfigureAwait(false);
            }
            else
            {
                data = BusinessData.CreateDefault();
                data.HarvestSequence = _sequence;
            }
            var harvest = (Sequence: ++_sequence, IngredientId: ingredientId, Delta: delta);
            _harvests.Add(harvest);
            try
            {
                await WriteAsync(path, data).ConfigureAwait(false);
            }
            catch
            {
                _harvests.Remove(harvest);
                throw;
            }
            return harvest.Sequence;
        }
        finally { _gate.Release(); }
    }

    private async Task<BusinessData> ReadAsync(string path)
    {
        var json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
        var data = SevenwandsTools.DeserializeBusinessData(json);
        data.HarvestSequence = _sequence;
        return data;
    }

    private async Task WriteAsync(string path, BusinessData data)
    {
        foreach (var harvest in _harvests.Where(h => h.Sequence > data.HarvestSequence))
            Apply(data, harvest.IngredientId, harvest.Delta);
        data.HarvestSequence = _sequence;

        // Fichier temporaire puis remplacement : une interruption ne laisse pas un fichier tronqué.
        string temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, SevenwandsTools.SerializeBusinessData(data)).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
    }

    private static void Apply(BusinessData data, int ingredientId, int delta)
    {
        var stock = data.IngredientStocks.FirstOrDefault(s => s.IngredientId == ingredientId);
        if (stock is null)
        {
            stock = new IngredientStock(ingredientId, 0);
            data.IngredientStocks.Add(stock);
        }
        stock.QuantityOwned = (int)Math.Clamp((long)stock.QuantityOwned + delta, 0, int.MaxValue);
    }
}
