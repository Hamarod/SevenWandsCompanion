namespace SevenwandsConsoleTool;

public sealed record ResourceMatch(int Id, string Name, double Score);

/// <summary>Retrouve la ressource dont le nom ressemble le plus à un texte lu à l'écran.</summary>
public sealed class ResourceNameMatcher
{
    private const double MinimumScore = 0.75;

    // En dessous de cet écart entre les deux meilleurs noms, la lecture est ambiguë.
    private const double MinimumLead = 0.05;

    // Part des caractères lus qui doivent se retrouver, dans l'ordre, dans le nom : une lecture
    // incomplète les a tous, un autre nom qui ressemble (« Mousse » / « Poudre ») non.
    private const double MinimumOverlap = 0.85;

    // En dessous, un fragment est commun à trop de noms pour désigner la récolte en cours.
    private const double MinimumFragment = 0.55;

    private const int MinimumLength = 3;

    private List<(int Id, string Name, string Key)> _resources = new();

    public ResourceNameMatcher(IEnumerable<(int Id, string Name)> resources) => Update(resources);

    /// <summary>Remplace la liste des ressources connues, sans interrompre une surveillance.</summary>
    public void Update(IEnumerable<(int Id, string Name)> resources) =>
        _resources = resources.Select(r => (r.Id, r.Name, Key: HarvestText.Normalize(r.Name))).ToList();

    public ResourceMatch? Match(string text)
    {
        string key = HarvestText.Normalize(text);
        if (key.Length < MinimumLength) return null;

        var ranked = _resources
            .Select(r => (Match: new ResourceMatch(r.Id, r.Name, Score(key, r.Key)), r.Key))
            .OrderByDescending(m => m.Match.Score)
            .Take(2)
            .ToList();

        if (ranked.Count == 0) return null;
        var (best, bestKey) = ranked[0];
        if (best.Score < MinimumScore || Overlap(key, bestKey) < MinimumOverlap) return null;
        if (ranked.Count > 1 && best.Score - ranked[1].Match.Score < MinimumLead) return null;
        return best;
    }

    /// <summary>Meilleure correspondance parmi plusieurs lignes lues.</summary>
    public ResourceMatch? BestOf(IEnumerable<string> lines) =>
        lines.Select(Match).OfType<ResourceMatch>().MaxBy(m => m.Score);

    /// <summary>Vrai si le texte ressemble à une lecture incomplète du nom de cette ressource.</summary>
    public bool LooksLikePartOf(string text, int resourceId)
    {
        var resource = _resources.FirstOrDefault(r => r.Id == resourceId);
        if (resource.Key is null) return false;

        string key = HarvestText.Normalize(text);
        return key.Length >= MinimumFragment * resource.Key.Length && Overlap(key, resource.Key) >= MinimumOverlap;
    }

    private static double Score(string read, string expected)
    {
        int longest = Math.Max(read.Length, expected.Length);
        return longest == 0 ? 0 : 1 - (double)Distance(read, expected) / longest;
    }

    private static double Overlap(string read, string expected) =>
        read.Length == 0 ? 0 : (double)CommonLength(read, expected) / read.Length;

    // Distance de Levenshtein, sur deux lignes de la matrice.
    private static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }

    // Plus longue suite de caractères communs, dans l'ordre (pas forcément contigus).
    private static int CommonLength(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];

        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                current[j] = a[i - 1] == b[j - 1]
                    ? previous[j - 1] + 1
                    : Math.Max(previous[j], current[j - 1]);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
