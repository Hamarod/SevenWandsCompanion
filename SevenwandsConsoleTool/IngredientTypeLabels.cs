namespace SevenwandsConsoleTool
{
    /// <summary>Nom affiché d'un type de ressource ; le nom de l'énumération reste interne.</summary>
    public static class IngredientTypeLabels
    {
        public static string Of(IngredientType type) => type switch
        {
            IngredientType.Fire => "🔥 Feu",
            IngredientType.ingredient => "🌿 Ingrédient",
            IngredientType.rotate => "🔄 Rotation",
            IngredientType.spell => "✨ Formule",
            IngredientType.resource => "📦 Ressource",
            IngredientType.ingredientAndResource => "🌿📦 Ingrédient + Ressource",
            IngredientType.resourceAndProduct => "📦🧪 Ressource + Produit",
            IngredientType.ingredientAndResourceAndProduct => "🌿📦🧪 Ingrédient + Ressource + Produit",
            _ => type.ToString()
        };
    }
}
