namespace SevenwandsConsoleTool
{
    /// <summary>
    /// Agencement de l'écran Business selon la largeur de la page : le panier ne recouvre
    /// jamais les listes, et une liste n'est jamais assez étroite pour couper les noms.
    /// </summary>
    /// <param name="SingleList">Une seule des deux listes (stock ou produits) est affichée.</param>
    /// <param name="BasketWidth">Largeur du panier, 0 s'il est fermé.</param>
    /// <param name="ShowLists">Faux quand le panier prend toute la place.</param>
    public readonly record struct BusinessLayout(bool SingleList, double BasketWidth, bool ShowLists)
    {
        public const double PagePadding = 20;
        public const double Gap = 20;

        private const double MinListWidth = 380;
        private const double MinSingleListWidth = 300;
        private const double MaxBasketWidth = 380;
        private const double MinBasketWidth = 300;
        private const double BasketShare = 0.45;
        private const double MinInlineSearchContent = 720;

        /// <summary>Vrai quand la barre de recherche serait écrasée à côté de la cagnotte.</summary>
        public static bool SearchOnOwnRow(double pageWidth) => pageWidth - 2 * PagePadding < MinInlineSearchContent;

        public static BusinessLayout For(double pageWidth, bool basketOpen)
        {
            double content = Math.Max(0, pageWidth - 2 * PagePadding);
            if (!basketOpen) return new(content < 2 * MinListWidth + Gap, 0, ShowLists: true);

            double basket = Math.Min(MaxBasketWidth, Math.Max(MinBasketWidth, content * BasketShare));
            double lists = content - basket - Gap;

            return lists < MinSingleListWidth
                ? new(SingleList: true, content, ShowLists: false)
                : new(lists < 2 * MinListWidth + Gap, basket, ShowLists: true);
        }
    }
}
