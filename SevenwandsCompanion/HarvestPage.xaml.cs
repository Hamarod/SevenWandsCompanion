using SevenwandsCompanion.Services;

namespace SevenwandsCompanion;

public partial class HarvestPage : ContentPage
{
    private readonly HarvestService _harvest;

    public HarvestPage()
    {
        InitializeComponent();
        _harvest = IPlatformApplication.Current!.Services.GetRequiredService<HarvestService>();
        BindingContext = _harvest;
    }

    // Les méthodes du service signalent elles-mêmes leurs erreurs dans Status.
    private async void OnCalibrateClicked(object? sender, EventArgs e) => await _harvest.ToggleCalibrationAsync();

    private async void OnWatchClicked(object? sender, EventArgs e) => await _harvest.ToggleWatchingAsync();

    private async void OnUndoClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: HarvestEntry entry })
            await _harvest.UndoAsync(entry);
    }
}
