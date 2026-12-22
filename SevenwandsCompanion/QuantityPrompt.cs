using SevenwandsConsoleTool;

namespace SevenwandsCompanion
{
    // Fenêtre « Combien ? » ouverte par les boutons + et −.
    public static class QuantityPrompt
    {
        private static bool _isOpen;

        // Renvoie null si l'action est annulée ou la saisie refusée : ne rien modifier.
        // Le champ part vide pour que taper "25" ne donne pas "125" ; vide vaut 1.
        public static async Task<int?> AskQuantityAsync(this Page page, string itemName, bool adding)
        {
            if (_isOpen) return null;
            _isOpen = true;
            try
            {
                string? text = await page.DisplayPromptAsync(
                    itemName,
                    adding ? "Combien ajouter ? (vide = 1)" : "Combien retirer ? (vide = 1)",
                    accept: "OK",
                    cancel: "Annuler",
                    placeholder: "1",
                    maxLength: 9,
                    keyboard: Keyboard.Numeric);

                if (text == null) return null;
                if (QuantityInput.TryParse(text, out int quantity)) return quantity;

                await page.DisplayAlertAsync("Quantité invalide",
                    $"Saisissez un nombre entier entre 1 et {GallyonsFormat.Format0(QuantityInput.Max)}.", "OK");
                return null;
            }
            finally
            {
                _isOpen = false;
            }
        }
    }
}
