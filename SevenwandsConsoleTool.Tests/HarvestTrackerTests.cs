namespace SevenwandsConsoleTool.Tests;

/// <summary>Une apparition de l'encart compte une récolte, seulement pendant qu'un nom est affiché.</summary>
public sealed class HarvestTrackerTests
{
    private static readonly string[] Label = ["Baies de Mandragore"];
    private static readonly string[] Popup = ["1x Ajouté"];
    private static readonly string[] Nothing = [];

    private readonly HarvestTracker _tracker = new(new ResourceNameMatcher([(1, "Baie de mandragore"), (2, "Baie de luminelle")]));
    private DateTimeOffset _now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private HarvestEvent? Frame(string[] name, string[] popup, double seconds = 0.15)
    {
        _now = _now.AddSeconds(seconds);
        return _tracker.Observe(_now, name, popup);
    }

    [Fact]
    public void PopupDuringAHarvest_CountsOnce()
    {
        Assert.Null(Frame(Label, Nothing));

        Assert.Equal(new HarvestEvent(1, 1), Frame(Label, Popup));
        Assert.Null(Frame(Label, Popup));
        Assert.Null(Frame(Label, Popup));
    }

    [Fact]
    public void PopupGoneThenBack_CountsAgain()
    {
        Frame(Label, Popup);
        Frame(Label, Nothing);
        Frame(Label, Nothing);

        Assert.Equal(new HarvestEvent(1, 1), Frame(Label, Popup));
    }

    [Fact]
    public void PopupMissedOnASingleFrame_DoesNotCountTwice()
    {
        Frame(Label, Popup);
        Frame(Label, Nothing);

        Assert.Null(Frame(Label, Popup));
    }

    [Fact]
    public void PopupWithoutLabel_IsIgnored()
    {
        Assert.Null(Frame(Nothing, Popup));
        Assert.Null(Frame(Nothing, Popup));
    }

    [Fact]
    public void PopupShortlyAfterTheLabelLeft_StillCounts()
    {
        Frame(Label, Nothing);

        Assert.Equal(new HarvestEvent(1, 1), Frame(Nothing, Popup, seconds: 1.9));
    }

    [Fact]
    public void PopupLongAfterTheLabelLeft_IsIgnored()
    {
        Frame(Label, Nothing);

        Assert.Null(Frame(Nothing, Popup, seconds: 2.1));
    }

    [Fact]
    public void PartialReadings_KeepTheCurrentHarvestAlive()
    {
        Frame(Label, Nothing);
        Frame(["Baies de | dra"], Nothing, seconds: 1.5);

        Assert.Equal(new HarvestEvent(1, 1), Frame(["Baies de | dra"], Popup, seconds: 1.5));
    }

    [Fact]
    public void ANewLabel_ReplacesThePreviousResource()
    {
        Frame(Label, Nothing);

        Assert.Equal(new HarvestEvent(2, 1), Frame(["Baies de luminelle"], Popup));
    }

    [Fact]
    public void Quantity_IsTakenFromThePopup() => Assert.Equal(new HarvestEvent(1, 3), Frame(Label, ["3x", "Ajouté"]));

    [Fact]
    public void AnotherSimilarName_DoesNotKeepTheHarvestAlive()
    {
        Frame(Label, Nothing);
        Frame(["Baies de sorbier"], Nothing, seconds: 1.5);

        Assert.Null(Frame(["Baies de sorbier"], Popup, seconds: 1.5));
    }

    [Fact]
    public void PurchasePopupStillShown_WhenAHarvestStarts_IsIgnored()
    {
        Frame(Nothing, Popup);
        Frame(Nothing, Popup, seconds: 1);

        Assert.Null(Frame(Label, Popup));
    }

    [Fact]
    public void QuantityMissedOnTheFirstFrame_IsReadOnTheNext()
    {
        Assert.Null(Frame(Label, ["Ajouté"]));

        Assert.Equal(new HarvestEvent(1, 5), Frame(Label, ["5x Ajouté"]));
        Assert.Null(Frame(Label, ["5x Ajouté"]));
    }

    [Fact]
    public void UnreadableQuantity_CountsOneOnTheSecondFrame()
    {
        Frame(Label, ["Ajouté"]);

        Assert.Equal(new HarvestEvent(1, 1), Frame(Label, ["Ajouté"]));
        Assert.Null(Frame(Label, ["Ajouté"]));
    }

    [Fact]
    public void UnreadableQuantity_CountsOneWhenThePopupLeaves()
    {
        Frame(Label, ["Ajouté"]);

        Assert.Equal(new HarvestEvent(1, 1), Frame(Label, Nothing));
        Assert.Null(Frame(Label, Nothing));
    }

    [Fact]
    public void LabelReadJustAfterThePopup_StillCounts()
    {
        Assert.Null(Frame(Nothing, Popup));

        Assert.Equal(new HarvestEvent(1, 1), Frame(Label, Popup));
    }
}
