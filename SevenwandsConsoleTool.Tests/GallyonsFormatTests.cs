using System.Globalization;

namespace SevenwandsConsoleTool.Tests;

public sealed class GallyonsFormatTests
{
    // Le résultat ne doit pas dépendre de la langue de Windows.
    private static readonly string[] Cultures = ["fr-FR", "en-US"];

    private static TheoryData<string, float, string> InEveryCulture(params (float Value, string Expected)[] cases)
    {
        var data = new TheoryData<string, float, string>();
        foreach (var culture in Cultures)
            foreach (var (value, expected) in cases)
                data.Add(culture, value, expected);
        return data;
    }

    private static void AssertFormat(string culture, string expected, Func<string> format)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            Assert.Equal(expected, format());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    public static TheoryData<string, float, string> Format0Cases => InEveryCulture(
        (50000f, "50 000"),
        (383.6f, "384"));

    [Theory]
    [MemberData(nameof(Format0Cases))]
    public void Format0_GroupsThousandsAndRounds(string culture, float value, string expected) =>
        AssertFormat(culture, expected, () => GallyonsFormat.Format0(value));

    public static TheoryData<string, float, string> AmountCases => InEveryCulture(
        (9495000f, "9 495 000 G"),
        (0f, "0 G"),
        (12.5f, "12,5 G"),
        (1f / 3f, "0,33 G"),
        (-285f, "-285 G"));

    [Theory]
    [MemberData(nameof(AmountCases))]
    public void Amount_AddsUnitWithAtMostTwoDecimals(string culture, float value, string expected) =>
        AssertFormat(culture, expected, () => GallyonsFormat.Amount(value));

    public static TheoryData<string, float, string> PriceCases => InEveryCulture(
        (1533f, "1 533 G"),
        (0f, "—"),
        (-1f, "—"));

    [Theory]
    [MemberData(nameof(PriceCases))]
    public void Price_IsUnknownWhenZeroOrLess(string culture, float value, string expected) =>
        AssertFormat(culture, expected, () => GallyonsFormat.Price(value));

    public static TheoryData<string, float, string> FormatSignedCases => InEveryCulture(
        (22330f, "+22 330"),
        (-285f, "-285"),
        (0f, "0"));

    [Theory]
    [MemberData(nameof(FormatSignedCases))]
    public void FormatSigned_PrefixesTheSign(string culture, float value, string expected) =>
        AssertFormat(culture, expected, () => GallyonsFormat.FormatSigned(value));

    public static TheoryData<string, float, string> SignedCases => InEveryCulture(
        (22330f, "+22 330 G"));

    [Theory]
    [MemberData(nameof(SignedCases))]
    public void Signed_PrefixesTheSignAndAddsUnit(string culture, float value, string expected) =>
        AssertFormat(culture, expected, () => GallyonsFormat.Signed(value));

    // Même précision partout : les marges et fourchettes gardent jusqu'à 2 décimales.
    // Sous en-US (virgule = milliers), une fuite de la culture courante se verrait.
    [Fact]
    public void FormatSigned_KeepsDecimalsOfAMargin() =>
        AssertFormat("en-US", "+0,4", () => GallyonsFormat.FormatSigned(0.4f));

    [Theory]
    [InlineData(12.5f, "12,5")]
    [InlineData(1533f, "1 533")]
    public void Number_KeepsDecimalsOfAPriceRange(float value, string expected) =>
        AssertFormat("en-US", expected, () => GallyonsFormat.Number(value));
}
