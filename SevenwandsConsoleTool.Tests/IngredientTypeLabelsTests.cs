namespace SevenwandsConsoleTool.Tests;

/// <summary>Les types de ressource sont affichés en français, jamais sous leur nom technique.</summary>
public sealed class IngredientTypeLabelsTests
{
    [Theory]
    [InlineData(IngredientType.ingredient, "🌿 Ingrédient")]
    [InlineData(IngredientType.ingredientAndResource, "🌿📦 Ingrédient + Ressource")]
    [InlineData(IngredientType.resourceAndProduct, "📦🧪 Ressource + Produit")]
    [InlineData(IngredientType.ingredientAndResourceAndProduct, "🌿📦🧪 Ingrédient + Ressource + Produit")]
    public void Of_ReturnsTheFrenchLabel(IngredientType type, string expected) =>
        Assert.Equal(expected, IngredientTypeLabels.Of(type));

    [Fact]
    public void Of_NeverShowsATechnicalName() =>
        Assert.DoesNotContain(
            Enum.GetValues<IngredientType>(),
            type => IngredientTypeLabels.Of(type).Contains(type.ToString()));
}
