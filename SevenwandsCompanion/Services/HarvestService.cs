using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using SevenwandsConsoleTool;

namespace SevenwandsCompanion.Services;

/// <summary>Stock modifié par la détection (quantité négative pour une annulation).</summary>
public sealed record HarvestStockChange(int IngredientId, int Delta, long Sequence);

/// <summary>Une récolte ajoutée au stock, telle qu'affichée dans le journal.</summary>
public sealed record HarvestEntry(int IngredientId, string Name, int Quantity, DateTime Time)
{
    public string Display => $"{Time:HH:mm:ss}  +{Quantity} {Name}";
    public string UndoDescription => $"Annuler +{Quantity} {Name}";
}

/// <summary>
/// Surveille l'écran pendant le jeu et ajoute au stock les ressources récoltées. Tourne tant que
/// l'application est ouverte, quelle que soit la page affichée. Toutes les méthodes publiques sont
/// appelées depuis l'interface ; seule la lecture de l'écran part en arrière-plan.
/// </summary>
public sealed class HarvestService : INotifyPropertyChanged
{
    private const string ZonesKey = "harvest.zones";
    private const int JournalLimit = 200;
    private static readonly TimeSpan CalibrationDuration = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PauseBetweenReadings = TimeSpan.FromMilliseconds(80);

    private const string CalibrationFailure =
        "Repérage sans résultat : les zones actuelles restent utilisées. Mets le jeu en fenêtré sans " +
        "bordure et vérifie que la ressource récoltée existe dans tes ressources.";

    private const string WatchingStatus = "Surveillance en cours.";
    private static readonly TimeSpan PauseAfterError = TimeSpan.FromSeconds(2);

    private readonly IScreenTextReader? _reader;
    private readonly PendingHarvests _pending = new();
    private CancellationTokenSource? _cancellation;
    private Dictionary<int, string> _names = new();

    public HarvestService(IScreenTextReader? reader = null)
    {
        _reader = reader;
        _status = "Prêt : démarre, puis récolte dans le jeu.";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<HarvestStockChange>? StockChanged;

    public ObservableCollection<HarvestEntry> Journal { get; } = new();

    public bool IsSupported => _reader is not null;

    private bool _isCalibrating;
    public bool IsCalibrating
    {
        get => _isCalibrating;
        private set { _isCalibrating = value; NotifyActivity(); }
    }

    private bool _isWatching;
    public bool IsWatching
    {
        get => _isWatching;
        private set { _isWatching = value; NotifyActivity(); }
    }

    public string CalibrateText => IsCalibrating ? "Annuler le repérage" : "Repérer les zones";
    public string WatchText => IsWatching ? "Arrêter" : "Démarrer";
    public bool CanCalibrate => IsSupported && !IsWatching;
    public bool CanWatch => IsSupported && !IsCalibrating;

    private string _status;
    public string Status
    {
        get => _status;
        private set { if (_status != value) { _status = value; Notify(); } }
    }

    private string _lastReading = "—";
    public string LastReading
    {
        get => _lastReading;
        private set { if (_lastReading != value) { _lastReading = value; Notify(); } }
    }

    private static string BusinessPath => Path.Combine(FileSystem.AppDataDirectory, "Business.json");
    private static string IngredientsPath => Path.Combine(FileSystem.AppDataDirectory, "Ingredients.json");

    public async Task ToggleCalibrationAsync()
    {
        if (IsCalibrating)
        {
            _cancellation?.Cancel();
            return;
        }
        if (_reader is null || IsWatching) return;

        using var cancellation = _cancellation = new CancellationTokenSource(CalibrationDuration);
        IsCalibrating = true;
        Status = "Passe dans le jeu et récolte : j'ai 60 secondes pour repérer le nom et l'encart.";
        try
        {
            var scanner = new HarvestScanner(_reader, await LoadMatcherAsync());
            while (!cancellation.IsCancellationRequested)
            {
                var zones = await Task.Run(scanner.CalibrateAsync);

                // Annulé pendant la passe en cours : les zones enregistrées restent.
                cancellation.Token.ThrowIfCancellationRequested();
                if (zones is not null)
                {
                    Preferences.Default.Set(ZonesKey, JsonSerializer.Serialize(zones));
                    Status = "Zones repérées : tu peux démarrer.";
                    return;
                }
                await Task.Delay(PauseBetweenReadings, cancellation.Token);
            }
            Status = CalibrationFailure;
        }
        catch (OperationCanceledException)
        {
            Status = CalibrationFailure;
        }
        catch (Exception ex)
        {
            Report("Repérage impossible", ex);
        }
        finally
        {
            _cancellation = null;
            IsCalibrating = false;
        }
    }

    public async Task ToggleWatchingAsync()
    {
        if (IsWatching)
        {
            _cancellation?.Cancel();
            return;
        }
        if (_reader is null || IsCalibrating) return;
        var zones = ZonesToWatch(_reader);

        using var cancellation = _cancellation = new CancellationTokenSource();
        IsWatching = true;
        Status = WatchingStatus;
        try
        {
            var matcher = await LoadMatcherAsync();
            var listReadAt = File.GetLastWriteTimeUtc(IngredientsPath);
            var scanner = new HarvestScanner(_reader, matcher);
            var tracker = new HarvestTracker(matcher);
            while (!cancellation.IsCancellationRequested)
            {
                TimeSpan pause = PauseBetweenReadings;
                try
                {
                    // Ressource créée, renommée ou supprimée pendant la surveillance.
                    var listWrittenAt = File.GetLastWriteTimeUtc(IngredientsPath);
                    if (listWrittenAt != listReadAt)
                    {
                        matcher.Update(await LoadResourcesAsync());
                        listReadAt = listWrittenAt;
                    }

                    var reading = await Task.Run(() => scanner.ReadAsync(zones));
                    Show(reading, matcher);
                    if (tracker.Observe(DateTimeOffset.UtcNow, reading.Name, reading.Popup) is { } harvest)
                        _pending.Add(harvest);
                    await _pending.FlushAsync(AddAsync);
                    Status = WatchingStatus;
                }
                catch (Exception ex)
                {
                    // Session verrouillée, fenêtre d'administrateur, fichier retenu : passager.
                    // La surveillance continue et les récoltes déjà vues restent en attente.
                    Report("Nouvel essai dans un instant", ex);
                    pause = PauseAfterError;
                }
                await Task.Delay(pause, cancellation.Token);
            }
            Status = "Surveillance arrêtée.";
        }
        catch (OperationCanceledException)
        {
            Status = "Surveillance arrêtée.";
        }
        catch (Exception ex)
        {
            Report("Surveillance interrompue", ex);
        }
        finally
        {
            _cancellation = null;
            IsWatching = false;
        }
    }

    /// <summary>Retire du stock une récolte comptée à tort.</summary>
    public async Task UndoAsync(HarvestEntry entry)
    {
        // Retiré avant l'écriture : un double clic n'annule pas deux fois.
        int index = Journal.IndexOf(entry);
        if (index < 0) return;
        Journal.RemoveAt(index);

        try
        {
            await ChangeStockAsync(entry.IngredientId, -entry.Quantity);
        }
        catch (Exception ex)
        {
            Journal.Insert(Math.Min(index, Journal.Count), entry);
            Report("Annulation impossible", ex);
        }
    }

    private async Task AddAsync(HarvestEvent harvest)
    {
        await ChangeStockAsync(harvest.ResourceId, harvest.Quantity);
        string name = _names.GetValueOrDefault(harvest.ResourceId, "?");
        Journal.Insert(0, new HarvestEntry(harvest.ResourceId, name, harvest.Quantity, DateTime.Now));
        if (Journal.Count > JournalLimit) Journal.RemoveAt(Journal.Count - 1);
    }

    private async Task ChangeStockAsync(int ingredientId, int delta)
    {
        long sequence = await BusinessDataStore.Shared.AddToStockAsync(BusinessPath, ingredientId, delta);
        try
        {
            StockChanged?.Invoke(this, new HarvestStockChange(ingredientId, delta, sequence));
        }
        catch (Exception ex)
        {
            // Le stock est déjà écrit : un défaut d'affichage ne doit pas le faire ajouter à nouveau.
            Debug.WriteLine($"Harvest display error: {ex}");
        }
    }

    private async Task<ResourceNameMatcher> LoadMatcherAsync() => new(await LoadResourcesAsync());

    private async Task<IEnumerable<(int Id, string Name)>> LoadResourcesAsync()
    {
        var ingredients = SevenwandsTools.DeserializeIngredients(await File.ReadAllTextAsync(IngredientsPath));
        _names = ingredients.Values
            .Where(i => i.Type.IsStockable())
            .ToDictionary(i => i.Id, i => i.Name ?? "");
        return _names.Select(n => (n.Key, n.Value));
    }

    // Aide au réglage pendant les essais. Le texte de l'encart n'est pas recopié : affiché dans une
    // zone surveillée, il serait compté comme une récolte.
    private void Show(HarvestReading reading, ResourceNameMatcher matcher)
    {
        string name = matcher.BestOf(reading.Name)?.Name ?? "—";
        string popup = HarvestText.IsAddedPopup(string.Join(' ', reading.Popup)) ? "visible" : "absent";
        LastReading = $"Nom reconnu : {name}  ·  Encart : {popup}";
    }

    // Les zones repérées priment tant qu'elles tiennent dans les écrans branchés ; sinon, celles
    // d'un jeu en plein écran sur l'écran principal.
    private static HarvestZones ZonesToWatch(IScreenTextReader reader) =>
        LoadZones() is { } saved && reader.Bounds.Contains(saved.Name) && reader.Bounds.Contains(saved.Popup)
            ? saved
            : HarvestZones.ForGameScreen(reader.PrimaryScreen);

    private static HarvestZones? LoadZones()
    {
        string json = Preferences.Default.Get(ZonesKey, "");
        if (json.Length == 0) return null;
        try
        {
            var zones = JsonSerializer.Deserialize<HarvestZones>(json);
            return zones is { Name.Width: > 0, Name.Height: > 0, Popup.Width: > 0, Popup.Height: > 0 }
                ? zones
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Report(string context, Exception ex)
    {
        Debug.WriteLine($"Harvest error: {ex}");
        Status = $"{context} : {ex.Message}";
    }

    private void NotifyActivity()
    {
        Notify(nameof(IsCalibrating));
        Notify(nameof(IsWatching));
        Notify(nameof(CalibrateText));
        Notify(nameof(WatchText));
        Notify(nameof(CanCalibrate));
        Notify(nameof(CanWatch));
    }

    private void Notify([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
