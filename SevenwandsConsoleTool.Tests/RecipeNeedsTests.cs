namespace SevenwandsConsoleTool.Tests;

/// <summary>Un composant présent sur plusieurs lignes d'une recette compte en une seule fois.</summary>
public sealed class RecipeNeedsTests
{
    private static RecipeIngredient Ingredient(int id, int quantity) => new() { IngredientId = id, Quantity = quantity };

    private static RecipeIngredient Potion(int id, int quantity) => new() { PotionId = id, Quantity = quantity };

    private static (int? PotionId, int IngredientId, long Needed)[] Total(int units, params RecipeIngredient[] recipe) =>
        RecipeNeeds.Total(recipe, units).ToArray();

    [Fact]
    public void Total_MultipliesByUnits() =>
        Assert.Equal([(null, 1, 30L)], Total(10, Ingredient(1, 3)));

    [Fact]
    public void Total_AddsDuplicateIngredientLines() =>
        Assert.Equal([(null, 1, 20L)], Total(10, Ingredient(1, 1), Ingredient(1, 1)));

    [Fact]
    public void Total_AddsDuplicatePotionLines() =>
        Assert.Equal([(7, 0, 50L)], Total(10, Potion(7, 2), Potion(7, 3)));

    [Fact]
    public void Total_KeepsIngredientAndPotionWithSameIdApart() =>
        Assert.Equal([(null, 7, 1L), (7, 0, 1L)], Total(1, Ingredient(7, 1), Potion(7, 1)));

    [Fact]
    public void Total_IgnoresZeroQuantityLines() =>
        Assert.Equal([(null, 2, 5L)], Total(5, Ingredient(1, 0), Ingredient(2, 1)));

    [Fact]
    public void Total_DoesNotOverflowOnLargeVolumes() =>
        Assert.Equal([(null, 1, 5_000_000_000L)], Total(1_000_000, Ingredient(1, 5000)));
}
