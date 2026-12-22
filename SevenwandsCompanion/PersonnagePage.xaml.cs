using SevenwandsCompanion.Services;

namespace SevenwandsCompanion
{
    public partial class PersonnagePage : ContentPage
    {
        private readonly CompetenceService _competenceService;

        public PersonnagePage()
        {
            InitializeComponent();
            _competenceService = CompetenceService.Instance;
            BindingContext = _competenceService;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            await _competenceService.ChargerCompetencesAsync();
        }

        private async void OnAugmenterClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: CompetenceViewModel competence }) return;
            if (await this.AskQuantityAsync(competence.Nom, adding: true) is int quantity)
            {
                competence.Valeur += quantity;
                await _competenceService.SauvegarderCompetencesAsync();
            }
        }

        private async void OnAugmenter10Clicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is CompetenceViewModel competence)
            {
                competence.Valeur += 10;
                await _competenceService.SauvegarderCompetencesAsync();
            }
        }

        private async void OnAugmenter100Clicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is CompetenceViewModel competence)
            {
                competence.Valeur += 100;
                await _competenceService.SauvegarderCompetencesAsync();
            }
        }

        private async void OnDiminuerClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: CompetenceViewModel competence } || competence.Valeur <= 0) return;
            if (await this.AskQuantityAsync(competence.Nom, adding: false) is int quantity)
            {
                competence.Valeur = Math.Max(competence.Valeur - quantity, 0);
                await _competenceService.SauvegarderCompetencesAsync();
            }
        }

        private async void OnDiminuer10Clicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is CompetenceViewModel competence)
            {
                competence.Valeur = Math.Max(competence.Valeur - 10, 0);
                await _competenceService.SauvegarderCompetencesAsync();
            }
        }

        private async void OnIdentiteChanged(object sender, TextChangedEventArgs e)
        {
            await _competenceService.SauvegarderCompetencesAsync();
        }
    }
}
