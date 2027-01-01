using SevenwandsCompanion.Services;

namespace SevenwandsCompanion
{
    public partial class SettingsPage : ContentPage
    {

        private readonly CarteService _carteService;

        public SettingsPage()
        {
            InitializeComponent();
            _carteService = new CarteService(ThemeService.Instance);
            LoadCurrentHouse();
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            LoadCurrentHouse();
        }

        private void LoadCurrentHouse()
        {
            string house = ThemeService.Instance.CurrentHouse;
            CurrentHouseLabel.Text = $"Maison actuelle : {(string.IsNullOrEmpty(house) ? "-" : house)}";
        }

        private async void OnChangeHouseClicked(object sender, EventArgs e)
        {
            await Shell.Current.GoToAsync("//HouseSelection");
        }

        private async void OnGererCompetencesClicked(object sender, EventArgs e)
        {
            await Shell.Current.GoToAsync("//Personnage");
        }

        private async void OnGenererCarteClicked(object sender, EventArgs e)
        {
            try
            {
                // Rafraîchir les données de jetons avant la génération
                await TokenService.Instance.RefreshTokenDataAsync();

                // Rafraîchir l'année du personnage depuis les jetons à jour
                await CompetenceService.Instance.RefreshAnneeFromTokensAsync();

                // Génération avec les données du personnage sauvegardées
                byte[] imageBytes = await _carteService.GenererCarteEtudiantAsync();

                // Sauvegarde et Partage
                await SauvegarderEtPartager(imageBytes);
            }
            catch (Exception ex)
            {
                await DisplayAlert("Erreur", $"Impossible de générer la carte : {ex.Message}", "OK");
            }
        }

        private async Task SauvegarderEtPartager(byte[] imageBytes)
        {
            // Chemin temporaire dans le cache de l'application
            string fileName = "MaCarteSevenWands.png";
            string filePath = Path.Combine(FileSystem.CacheDirectory, fileName);

            // Écriture du fichier sur le disque
            await File.WriteAllBytesAsync(filePath, imageBytes);

            // Ouverture de la fenêtre de partage native (Discord, Mail, Copier, etc.)
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Partager ma carte d'étudiant",
                File = new ShareFile(filePath)
            });
        }

        private async void OnResetDataClicked(object sender, EventArgs e)
        {
            bool confirm = await DisplayAlert(
                "⚠️ Confirmation",
                "Réinitialiser les jetons et la maison ?\n\nSera effacé :\n- la progression des jetons\n- le choix de la maison\n\nSera conservé : personnage, stock, commandes, cagnotte, produits et potions.\n\nCette action est irréversible.",
                "Oui, réinitialiser",
                "Annuler");

            if (confirm)
            {
                try
                {
                    // Supprimer le fichier de tracking
                    var trackingPath = Path.Combine(FileSystem.AppDataDirectory, "TokenTracking.json");
                    if (File.Exists(trackingPath))
                    {
                        File.Delete(trackingPath);
                    }

                    // Supprimer les paramètres
                    var settingsPath = Path.Combine(FileSystem.AppDataDirectory, "UserSettings.json");
                    if (File.Exists(settingsPath))
                    {
                        File.Delete(settingsPath);
                    }

                    await TokenService.Instance.RefreshTokenDataAsync();
                    await CompetenceService.Instance.RefreshAnneeFromTokensAsync();

                    await DisplayAlert("✅ Succès", "La progression des jetons et le choix de la maison ont été effacés.", "OK");

                    // Pages neuves : sinon la page des jetons déjà ouverte garderait l'ancienne
                    // progression en mémoire et la réécrirait au prochain clic.
                    var shell = new AppShell();
                    Application.Current!.Windows[0].Page = shell;
                    await shell.GoToAsync("//HouseSelection");
                }
                catch (Exception ex)
                {
                    await DisplayAlert("❌ Erreur", $"Impossible de réinitialiser : {ex.Message}", "OK");
                }
            }
        }
    }
}
