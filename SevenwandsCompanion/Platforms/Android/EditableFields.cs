using Microsoft.Maui.Handlers;

namespace SevenwandsCompanion
{
    // Sous Android, une description sur un champ de saisie empêche TalkBack d'agir dessus
    // (documentation .NET MAUI sur l'accessibilité) : les champs n'y gardent que leur texte
    // d'invite. Les descriptions servent aux autres plateformes.
    internal static class EditableFields
    {
        public static void Register()
        {
            EntryHandler.Mapper.AppendToMapping(nameof(IView.Semantics),
                (handler, _) => handler.PlatformView.ContentDescription = null);
            EditorHandler.Mapper.AppendToMapping(nameof(IView.Semantics),
                (handler, _) => handler.PlatformView.ContentDescription = null);
        }
    }
}
