using System.Text.Json;
using SevenwandsConsoleTool;

namespace SevenwandsCompanion.Services
{
    public class ThemeService
    {
        /// <summary>
        /// Récupère la couleur primaire d'une maison
        /// </summary>
        public Color GetHousePrimaryColor(string maisonNom)
        {
            var house = GetAvailableHouses().FirstOrDefault(h => h.Name == maisonNom);
            if (house != null && !string.IsNullOrEmpty(house.PrimaryColor))
            {
                return Color.FromArgb(house.PrimaryColor);
            }
            // Couleur par défaut si non trouvée
            return Colors.Gray;
        }

        /// <summary>
        /// Récupère la couleur secondaire d'une maison
        /// </summary>
        public Color GetHouseSecondaryColor(string maisonNom)
        {
            var house = GetAvailableHouses().FirstOrDefault(h => h.Name == maisonNom);
            if (house != null && !string.IsNullOrEmpty(house.SecondaryColor))
            {
                return Color.FromArgb(house.SecondaryColor);
            }
            // Couleur par défaut si non trouvée
            return Colors.White;
        }
        private const string SettingsFileName = "UserSettings.json";
        private static ThemeService _instance;
        private string _currentHouse;

        public static ThemeService Instance => _instance ??= new ThemeService();

        public string CurrentHouse
        {
            get => _currentHouse;
            private set
            {
                if (_currentHouse != value)
                {
                    _currentHouse = value;
                    OnThemeChanged?.Invoke(value);
                }
            }
        }

        public event Action<string> OnThemeChanged;

        private ThemeService()
        {
            _currentHouse = string.Empty;
            InitializeDefaultColors();
        }

        /// <summary>
        /// Initialise les couleurs par défaut de l'application
        /// </summary>
        private void InitializeDefaultColors()
        {
            var app = Application.Current;
            if (app == null)
                return;

            // Couleurs par défaut (style neutre)
            foreach (var (key, color) in HousePalettes.Default.ToResources())
            {
                if (!app.Resources.ContainsKey(key))
                {
                    app.Resources.Add(key, Color.FromArgb(color));
                }
            }
        }

        /// <summary>
        /// Charge la maison sauvegardée depuis les préférences
        /// </summary>
        public async Task<string> LoadSavedHouseAsync()
        {
            try
            {
                var settingsPath = Path.Combine(FileSystem.AppDataDirectory, SettingsFileName);
                System.Diagnostics.Debug.WriteLine($"📁 Loading house from: {settingsPath}");

                if (File.Exists(settingsPath))
                {
                    var json = await File.ReadAllTextAsync(settingsPath);

                    // Vérifier que le JSON n'est pas vide
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        System.Diagnostics.Debug.WriteLine($"📄 JSON content: {json}");

                        var settings = JsonSerializer.Deserialize<UserSettings>(json);
                        CurrentHouse = settings?.SelectedHouse ?? string.Empty;

                        System.Diagnostics.Debug.WriteLine($"✅ House loaded: '{CurrentHouse}'");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Settings file is empty");
                        CurrentHouse = string.Empty;
                    }
                }
                else
                {
                    // Premier lancement ou réinitialisation : la maison reste vide pour que
                    // l'application ouvre l'écran de sélection.
                    System.Diagnostics.Debug.WriteLine($"📝 Aucune maison enregistrée");
                    CurrentHouse = string.Empty;
                }

                return CurrentHouse;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error loading house: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"❌ Stack trace: {ex.StackTrace}");
                CurrentHouse = string.Empty;
                return string.Empty;
            }
        }

        /// <summary>
        /// Sauvegarde le choix de la maison
        /// </summary>
        public async Task SaveHouseAsync(string house)
        {
            try
            {
                var settingsPath = Path.Combine(FileSystem.AppDataDirectory, SettingsFileName);
                System.Diagnostics.Debug.WriteLine($"💾 Saving house '{house}' to: {settingsPath}");

                var settings = new UserSettings { SelectedHouse = house };
                var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });

                System.Diagnostics.Debug.WriteLine($"📄 JSON to save: {json}");

                await File.WriteAllTextAsync(settingsPath, json);
                CurrentHouse = house;

                // Vérifier que le fichier a bien été créé
                if (File.Exists(settingsPath))
                {
                    System.Diagnostics.Debug.WriteLine($"✅ House saved successfully: {house}");
                    var savedContent = await File.ReadAllTextAsync(settingsPath);
                    System.Diagnostics.Debug.WriteLine($"✅ Verified saved content: {savedContent}");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"❌ File was not created!");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error saving house: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"❌ Stack trace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Applique le thème correspondant à la maison
        /// </summary>
        public void ApplyTheme(string house)
        {
            if (string.IsNullOrEmpty(house))
                return;

            var app = Application.Current;
            if (app == null)
                return;

            try
            {
                // Obtenir les couleurs de la maison
                var houseColors = GetHouseColors(house);
                if (houseColors == null)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Unknown house: {house}");
                    return;
                }

                // Appliquer directement les couleurs dans les ressources de l'application
                foreach (var kvp in houseColors)
                {
                    if (app.Resources.ContainsKey(kvp.Key))
                    {
                        app.Resources[kvp.Key] = kvp.Value;
                    }
                    else
                    {
                        app.Resources.Add(kvp.Key, kvp.Value);
                    }
                }

                System.Diagnostics.Debug.WriteLine($"✅ Theme applied: {house}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error loading theme: {ex.Message}");
            }
        }

        /// <summary>
        /// Obtient les couleurs d'une maison (voir HousePalettes), null si elle est inconnue
        /// </summary>
        private static Dictionary<string, Color>? GetHouseColors(string house) =>
            HousePalettes.Houses.TryGetValue(house, out var palette)
                ? palette.ToResources().ToDictionary(c => c.Key, c => Color.FromArgb(c.Value))
                : null;

        public List<HouseInfo> GetAvailableHouses()
        {
            return new List<HouseInfo>
            {
                new HouseInfo 
                { 
                    Name = "Lombrasier", 
                    Icon = "🔥", 
                    Symbol = "Phoenix",
                    Description = "Rouge et noir avec or",
                    PrimaryColor = "#8B0000",
                    SecondaryColor = "#D4AF37"
                },
                new HouseInfo 
                { 
                    Name = "Vervenin", 
                    Icon = "🐍", 
                    Symbol = "Serpent",
                    Description = "Vert et noir avec argent",
                    PrimaryColor = "#2F5233",
                    SecondaryColor = "#C0C0C0"
                },
                new HouseInfo 
                { 
                    Name = "Briselune", 
                    Icon = "🦉", 
                    Symbol = "Hibou",
                    Description = "Bleu et argent",
                    PrimaryColor = "#1E3A8A",
                    SecondaryColor = "#C0C0C0"
                },
                new HouseInfo 
                { 
                    Name = "Rongebois", 
                    Icon = "🦫", 
                    Symbol = "Castor",
                    Description = "Jaune et marron",
                    PrimaryColor = "#92400E",
                    SecondaryColor = "#FCD34D"
                }
            };
        }
    }

    public class UserSettings
    {
        public string SelectedHouse { get; set; } = string.Empty;
    }

    public class HouseInfo
    {
        public string Name { get; set; }
        public string Icon { get; set; }
        public string Symbol { get; set; }
        public string Description { get; set; }
        public string PrimaryColor { get; set; }
        public string SecondaryColor { get; set; }
        public string DisplayName => $"{Icon} {Name}";
    }
}
