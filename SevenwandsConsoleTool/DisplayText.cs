namespace SevenwandsConsoleTool
{
    public static class DisplayText
    {
        /// <summary>Réunit des détails sur une ligne, en ignorant ceux qui sont vides.</summary>
        public static string Dotted(params string?[] parts) =>
            string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }
}
