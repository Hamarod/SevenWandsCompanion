using System.Globalization;

namespace SevenwandsConsoleTool
{
    // Format unique des Gallyons dans toute l'application : milliers séparés par un espace,
    // virgule décimale (2 chiffres max) et unité "G" (ex: 9495000 -> "9 495 000 G").
    public static class GallyonsFormat
    {
        public const string Unknown = "—";

        private static readonly NumberFormatInfo Format = new()
        {
            NumberGroupSeparator = " ",
            NumberDecimalSeparator = ",",
            NumberGroupSizes = new[] { 3 },
            NumberDecimalDigits = 0
        };

        // Nombre entier sans unité (quantités en stock, champs de saisie).
        public static string Format0(float value) => value.ToString("N0", Format);

        public static string FormatSigned(float value) => Sign(value) + Number(Math.Abs(value));

        // Montant sans unité (fourchettes, marges), même précision que Amount.
        public static string Number(float value) => value.ToString("#,0.##", Format);

        // Montant avec unité ; zéro reste un montant (cagnotte vide, marge nulle).
        public static string Amount(float value) => $"{Number(value)} G";

        // Prix d'un article : zéro ou moins signifie "pas de prix renseigné".
        public static string Price(float value) => value > 0 ? Amount(value) : Unknown;

        public static string Signed(float value) => Sign(value) + Amount(Math.Abs(value));

        private static string Sign(float value) => value > 0 ? "+" : value < 0 ? "-" : "";
    }
}
