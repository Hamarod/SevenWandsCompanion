namespace SevenwandsConsoleTool;

public sealed record HarvestEvent(int ResourceId, int Quantity);

/// <summary>
/// Transforme les lectures successives de l'écran en récoltes : le nom sous le cercle dit quelle
/// ressource, chaque apparition de l'encart « Ajouté » compte une fois.
/// </summary>
public sealed class HarvestTracker(ResourceNameMatcher matcher)
{
    // L'encart de la dernière ressource peut rester un instant après la disparition du nom.
    private static readonly TimeSpan LabelGrace = TimeSpan.FromSeconds(2);

    // Un nom lu plus tard que cela après l'apparition de l'encart n'est pas le sien : c'est un
    // achat encore affiché au moment où une récolte commence.
    private static readonly TimeSpan LateLabel = TimeSpan.FromMilliseconds(500);

    // Une lecture ratée isolée ne doit pas faire compter deux fois le même encart.
    private const int MissesBeforeNextPopup = 2;

    private int? _resourceId;
    private DateTimeOffset _labelSeenAt;

    // Encart affiché en ce moment : depuis quand, déjà traité, et récolte dont on attend la quantité.
    private DateTimeOffset? _popupSince;
    private bool _popupHandled;
    private int? _awaitingQuantity;
    private int _popupMisses;

    public HarvestEvent? Observe(DateTimeOffset now, IReadOnlyList<string> nameLines, IReadOnlyList<string> popupLines)
    {
        ObserveLabel(now, nameLines);

        string popup = string.Join(' ', popupLines);
        if (!HarvestText.IsAddedPopup(popup)) return ObserveNoPopup();

        _popupMisses = 0;
        _popupSince ??= now;
        if (_popupHandled) return null;

        int? quantity = HarvestText.TryReadQuantity(popup);
        if (_awaitingQuantity is int waiting) return Count(waiting, quantity ?? 1);

        if (_resourceId is not int id || now - _labelSeenAt > LabelGrace)
        {
            if (now - _popupSince >= LateLabel) _popupHandled = true;
            return null;
        }

        if (quantity is int read) return Count(id, read);

        // Quantité illisible (encart encore en fondu) : une image de plus avant de compter 1.
        _awaitingQuantity = id;
        return null;
    }

    private HarvestEvent? ObserveNoPopup()
    {
        var pending = _awaitingQuantity is int id ? Count(id, 1) : null;
        if (++_popupMisses >= MissesBeforeNextPopup)
        {
            _popupSince = null;
            _popupHandled = false;
        }
        return pending;
    }

    private HarvestEvent Count(int resourceId, int quantity)
    {
        _popupHandled = true;
        _awaitingQuantity = null;
        return new HarvestEvent(resourceId, quantity);
    }

    private void ObserveLabel(DateTimeOffset now, IReadOnlyList<string> nameLines)
    {
        if (matcher.BestOf(nameLines) is { } match)
        {
            _resourceId = match.Id;
            _labelSeenAt = now;
        }
        else if (_resourceId is int id && now - _labelSeenAt <= LabelGrace
            && nameLines.Any(line => matcher.LooksLikePartOf(line, id)))
        {
            _labelSeenAt = now;
        }
    }
}
