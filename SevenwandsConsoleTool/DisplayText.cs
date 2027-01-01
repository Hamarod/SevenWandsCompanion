namespace SevenwandsConsoleTool
{
    public static class DisplayText
    {
        /// <summary>Réunit des détails sur une ligne, en ignorant ceux qui sont vides.</summary>
        public static string Dotted(params string?[] parts) =>
            string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

        private static readonly string[] NameProperties = { "HeaderText", "CustomerName", "Name", "Nom", "DisplayName" };

        /// <summary>
        /// Nom d'une ligne de liste pour un lecteur d'écran : le titre de l'élément affiché,
        /// sans la flèche de repli, ou « Élément » s'il n'en a pas.
        /// </summary>
        public static string AccessibleName(object? item)
        {
            // Une ligne de recette n'a pas de titre propre : l'ingrédient choisi la nomme.
            string? name = Title(item) ?? Title(Property(item, "SelectedIngredient"));
            return name?.TrimStart('▶', '▼', ' ') ?? "Élément";
        }

        private static string? Title(object? item)
        {
            IEnumerable<string?> candidates = item is string text
                ? new[] { text }
                : NameProperties.Select(p => Property(item, p) as string);

            return candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
        }

        private static object? Property(object? item, string name) =>
            item?.GetType().GetProperty(name)?.GetValue(item);
    }
}
