namespace SevenwandsCompanion
{
    // Couleurs du thème pour le code : mêmes ressources que le XAML, donc mêmes contrastes.
    internal static class AppColors
    {
        public static Color Danger => (Color)Application.Current!.Resources["DangerColor"];

        public static Color Muted => (Color)Application.Current!.Resources["TextSecondary"];
    }
}
