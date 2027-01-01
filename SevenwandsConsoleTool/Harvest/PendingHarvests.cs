namespace SevenwandsConsoleTool;

/// <summary>
/// Récoltes détectées mais pas encore écrites dans le stock. Une écriture qui échoue (fichier
/// retenu par un antivirus, une synchronisation…) laisse la récolte en attente.
/// </summary>
public sealed class PendingHarvests
{
    private readonly Queue<HarvestEvent> _queue = new();

    public void Add(HarvestEvent harvest) => _queue.Enqueue(harvest);

    /// <summary>Écrit les récoltes dans l'ordre ; s'arrête à la première erreur, qui remonte.</summary>
    public async Task FlushAsync(Func<HarvestEvent, Task> write)
    {
        while (_queue.TryPeek(out var harvest))
        {
            await write(harvest);
            _queue.Dequeue();
        }
    }
}
