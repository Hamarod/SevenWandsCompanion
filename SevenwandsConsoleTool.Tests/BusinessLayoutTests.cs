namespace SevenwandsConsoleTool.Tests;

/// <summary>Écran Business : rien n'est recouvert, une liste n'est jamais trop étroite.</summary>
public sealed class BusinessLayoutTests
{
    [Theory]
    [InlineData(1512, false, false, true, 0)]   // fenêtre large sans panier
    [InlineData(1512, true, false, true, 380)]  // fenêtre large avec panier
    [InlineData(842, false, false, true, 0)]    // fenêtre moyenne sans panier
    [InlineData(842, true, true, true, 361)]    // fenêtre moyenne avec panier
    [InlineData(820, false, false, true, 0)]    // limite deux listes sans panier
    [InlineData(819, false, true, true, 0)]     // juste sous la limite
    [InlineData(1220, true, false, true, 380)]  // limite deux listes avec panier
    [InlineData(1219, true, true, true, 380)]   // juste sous la limite avec panier
    [InlineData(660, true, true, true, 300)]    // fenêtre étroite avec panier
    [InlineData(600, true, true, false, 560)]   // trop étroite pour une liste et le panier
    public void For_ArrangesListsAndBasket(double width, bool basketOpen, bool singleList, bool showLists, double basketWidth)
    {
        var layout = BusinessLayout.For(width, basketOpen);

        Assert.Equal(showLists, layout.ShowLists);
        // Sans liste affichée, « une ou deux listes » n'a pas de sens.
        if (showLists) Assert.Equal(singleList, layout.SingleList);
        Assert.Equal(basketWidth, layout.BasketWidth, 0.5);
    }

    [Theory]
    [InlineData(842, false)]
    [InlineData(760, false)] // au seuil
    [InlineData(759, true)]
    public void SearchOnOwnRow_OnlyBelowTheThreshold(double width, bool expected) =>
        Assert.Equal(expected, BusinessLayout.SearchOnOwnRow(width));
}
