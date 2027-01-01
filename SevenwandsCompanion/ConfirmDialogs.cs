namespace SevenwandsCompanion
{
    public static class ConfirmDialogs
    {
        /// <summary>Demande avant de quitter un formulaire ; vrai si l'utilisateur quitte.</summary>
        public static Task<bool> ConfirmLeaveAsync(this Page page) => page.DisplayAlertAsync(
            "Quitter sans enregistrer ?",
            "Tes modifications seront perdues.",
            "Quitter",
            "Continuer l'édition");
    }
}
