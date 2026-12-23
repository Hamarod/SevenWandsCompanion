using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.UI.Xaml.Controls;
using SevenwandsConsoleTool;
// Maui a lui aussi un type AutomationProperties : on veut celui de WinUI.
using AutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;

namespace SevenwandsCompanion.WinUI
{
    // Sans cela, un lecteur d'écran lit chaque ligne de liste sous le nom du type technique
    // qui l'enveloppe (« Microsoft.Maui.Controls.Platform.ItemTemplateContext »).
    internal static class AccessibleRows
    {
        public static void Register() =>
            CollectionViewHandler.Mapper.AppendToMapping(nameof(AccessibleRows), (handler, _) =>
            {
                handler.PlatformView.ContainerContentChanging -= NameRow;
                handler.PlatformView.ContainerContentChanging += NameRow;
            });

        private static void NameRow(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            object? item = args.Item is ItemTemplateContext context ? context.Item : args.Item;
            AutomationProperties.SetName(args.ItemContainer, DisplayText.AccessibleName(item));
        }
    }
}
