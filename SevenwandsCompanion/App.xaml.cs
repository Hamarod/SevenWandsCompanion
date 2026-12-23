using System.Globalization;
using SevenwandsCompanion.Services;
using SevenwandsConsoleTool;

namespace SevenwandsCompanion
{
    public partial class App : Application
    {
        // Lecture de la maison enregistrée ; le démarrage l'attend avant de choisir la page.
        private readonly Task<string> _houseLoading;

        public App()
        {
            InitializeComponent();
            // Tous les thèmes sont sombres : sans cela, un Windows en mode clair donne aux
            // contrôles natifs (listes déroulantes, cases, contour de focus) des couleurs claires.
            UserAppTheme = AppTheme.Dark;
            _houseLoading = ThemeService.Instance.LoadSavedHouseAsync();
            _ = InitializeAppAsync();
        }

        private async Task InitializeAppAsync()
        {
            string savedHouse = await _houseLoading;

            if (!string.IsNullOrEmpty(savedHouse))
            {
                // Appliquer le thème de la maison
                ThemeService.Instance.ApplyTheme(savedHouse);
                System.Diagnostics.Debug.WriteLine($"✅ Theme loaded and applied: {savedHouse}");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("❌ No house selected, will redirect to selection");
            }

            // Charger les compétences du personnage au démarrage de l'app
            await CompetenceService.Instance.ChargerCompetencesAsync();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var shell = new AppShell();

            // Vérifier si une maison est sélectionnée pour déterminer la page de démarrage
            _ = Task.Run(async () =>
            {
                await _houseLoading;

                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    var currentHouse = ThemeService.Instance.CurrentHouse;

                    if (string.IsNullOrEmpty(currentHouse))
                    {
                        // Pas de maison sélectionnée, aller à la sélection
                        System.Diagnostics.Debug.WriteLine("🏰 Navigating to HouseSelection");
                        await shell.GoToAsync("//HouseSelection");
                    }
                    else
                    {
                        // Maison déjà sélectionnée : on choisit la page d'arrivée avant de
                        // naviguer, pour ne pas afficher brièvement les jetons.
                        string startRoute = await AppShell.GetStartRouteAsync();
                        System.Diagnostics.Debug.WriteLine($"📊 Navigating to {startRoute} with house: {currentHouse}");
                        await shell.GoToAsync(startRoute);
                    }

                    // Vérifie s'il existe une version plus récente sur GitHub (et rapporte un
                    // éventuel échec de la tentative de mise à jour précédente).
                    await UpdateService.CheckAtStartupAsync(shell);
                });
            });

            var window = new Window(shell);
            RestoreWindowBounds(window);

            // Mémorise taille et position à chaque changement de taille (après une courte pause
            // pour ne pas écrire à chaque pixel) et à la fermeture/perte de focus.
            window.SizeChanged += (_, _) => ScheduleSaveWindowBounds(window);
            window.Deactivated += (_, _) => SaveWindowBounds(window);
            window.Stopped += (_, _) => SaveWindowBounds(window);
            window.Destroying += (_, _) => SaveWindowBounds(window);

            return window;
        }

        private const string WindowWidthKey = "WindowWidth";
        private const string WindowHeightKey = "WindowHeight";
        private const string WindowXKey = "WindowX";
        private const string WindowYKey = "WindowY";
        private CancellationTokenSource? _saveBoundsCts;

        private static void RestoreWindowBounds(Window window)
        {
            try
            {
                if (!Preferences.ContainsKey(WindowWidthKey) || !Preferences.ContainsKey(WindowHeightKey)) return;

                var display = DeviceDisplay.Current.MainDisplayInfo;
                double screenWidth = display.Width / display.Density;
                double screenHeight = display.Height / display.Density;

                double width = Preferences.Get(WindowWidthKey, 0d);
                double height = Preferences.Get(WindowHeightKey, 0d);
                if (width < 400 || height < 300) return;

                window.Width = Math.Min(width, screenWidth);
                window.Height = Math.Min(height, screenHeight);

                // Position restaurée seulement si la fenêtre reste visible sur l'écran principal
                // (écran débranché/résolution changée : on garde la taille, Windows replace la fenêtre).
                double x = Preferences.Get(WindowXKey, double.NaN);
                double y = Preferences.Get(WindowYKey, double.NaN);
                if (!double.IsNaN(x) && !double.IsNaN(y)
                    && x > -50 && y > -50
                    && x < screenWidth - 150 && y < screenHeight - 100)
                {
                    window.X = x;
                    window.Y = y;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RestoreWindowBounds error: {ex.Message}");
            }
        }

        private void ScheduleSaveWindowBounds(Window window)
        {
            _saveBoundsCts?.Cancel();
            var cts = new CancellationTokenSource();
            _saveBoundsCts = cts;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(500, cts.Token);
                }
                catch (TaskCanceledException)
                {
                    return;
                }

                MainThread.BeginInvokeOnMainThread(() => SaveWindowBounds(window));
            });
        }

        private static void SaveWindowBounds(Window window)
        {
            try
            {
                // Ignore les valeurs d'une fenêtre minimisée/non initialisée.
                if (window.Width < 400 || window.Height < 300 || double.IsNaN(window.Width) || double.IsNaN(window.Height)) return;

                Preferences.Set(WindowWidthKey, window.Width);
                Preferences.Set(WindowHeightKey, window.Height);
                if (!double.IsNaN(window.X) && !double.IsNaN(window.Y) && window.X > -10000 && window.Y > -10000)
                {
                    Preferences.Set(WindowXKey, window.X);
                    Preferences.Set(WindowYKey, window.Y);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SaveWindowBounds error: {ex.Message}");
            }
        }
    }

    // Affiche un type de ressource en français dans le XAML.
    public class IngredientTypeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is IngredientType type ? IngredientTypeLabels.Of(type) : string.Empty;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    // Affiche un montant en Gallyons dans le XAML avec le même format que le code.
    public class GallyonsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not float amount) return GallyonsFormat.Unknown;
            return parameter as string == "price" ? GallyonsFormat.Price(amount) : GallyonsFormat.Amount(amount);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    // Converter pour vérifier si un objet est non-null
    public class IsNotNullConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value != null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}