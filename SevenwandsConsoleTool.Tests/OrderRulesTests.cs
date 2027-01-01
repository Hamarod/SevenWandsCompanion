namespace SevenwandsConsoleTool.Tests;

/// <summary>En retard à partir du lendemain de la livraison, tant que la commande n'est pas terminée.</summary>
public sealed class OrderRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 22);

    [Theory]
    [InlineData(21, false, true)]  // livraison hier
    [InlineData(3, false, true)]   // livraison passée de longtemps
    [InlineData(22, false, false)] // livraison aujourd'hui
    [InlineData(23, false, false)] // livraison demain
    [InlineData(3, true, false)]   // terminée, date passée
    public void IsOverdue_DependsOnDeadlineAndCompletion(int day, bool completed, bool expected) =>
        Assert.Equal(expected, OrderRules.IsOverdue(new DateTime(2026, 12, day), completed, Today));

    [Fact]
    public void IsOverdue_IgnoresTheTimeOfDay() =>
        Assert.False(OrderRules.IsOverdue(Today, false, Today.AddHours(23)));
}
