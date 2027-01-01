using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.Maui.Graphics;
using SevenwandsConsoleTool;

namespace SevenwandsCompanion
{
    public partial class BusinessPage : ContentPage
    {
        private const string IngredientsAssetPath = "Ingredients.json";
        private const string PotionsAssetPath = "Potions.json";
        private const string BusinessAssetPath = "Business.json";

        // ID réservé représentant "pas de catégorie assignée" (jamais utilisé pour une vraie catégorie)
        private const int UncategorizedCategoryId = -1;

        private Dictionary<int, Ingredient> _ingredientsDict = new();
        private List<Potion> _potions = new();

        private readonly BusinessCategory _uncategorizedOption = new(UncategorizedCategoryId, "— Non catégorisé —");

        // Cagnotte globale alimentée par les commandes terminées, et commandes elles-mêmes.
        // BusinessPage ne les édite pas directement (c'est le rôle d'OrdersManagerPage/
        // OrderEditorPage), mais doit les reporter telles quelles dans BuildBusinessData() —
        // sinon son autosave (déclenché par le stock/les produits) écraserait Orders/Treasury
        // avec des valeurs vides à chaque modification de ressource ou de produit.
        private List<Order> _orders = new();
        private float _treasury;
        public string TreasuryDisplay => $"🪙 Cagnotte: {GallyonsFormat.Amount(_treasury)}";

        // ----- Panier de calcul de besoin (hors commande) -----
        // Produits/ressources ajoutés via le bouton 🛒 : leur besoin en ressources apparaît dans
        // un groupe "🛒 Panier" en tête des deux listes, sans passer par une commande. Persisté
        // dans Business.json ; transformable en commande (pré-remplit OrderEditorPage).
        private List<OrderItem> _basketItems = new();
        private List<OrderResourceItem> _basketResourceItems = new();
        public ObservableCollection<BasketLineViewModel> BasketLines { get; } = new();

        private bool _isBasketOpen;
        public bool IsBasketOpen
        {
            get => _isBasketOpen;
            set
            {
                if (_isBasketOpen != value)
                {
                    _isBasketOpen = value;
                    OnPropertyChanged();
                    ApplyLayout(Width);
                }
            }
        }

        public string BasketButtonText
        {
            get
            {
                int count = _basketItems.Count + _basketResourceItems.Count;
                return count > 0 ? $"🛒 Panier ({count})" : "🛒 Panier";
            }
        }

        public bool BasketIsEmpty => _basketItems.Count + _basketResourceItems.Count == 0;

        // Lignes du panier dont le détail est déplié (clé "P:id" / "I:id") ; repliées par défaut.
        private readonly HashSet<string> _basketExpandedKeys = new();

        // Besoin total d'une recette pour "units" unités, regroupé par produit/ressource (un
        // élément présent à plusieurs endroits de l'arbre n'apparaît qu'une fois, avec le total).
        // Calcul de type MRP, des produits finis vers les ressources : le stock possédé d'un
        // produit intermédiaire est déduit UNE fois sur son besoin total, et seul ce qu'il reste à
        // fabriquer redescend vers ses propres ressources. Affiché en deux blocs : produits
        // intermédiaires à fabriquer, puis ressources.
        private List<BasketComponentLine> BuildBasketComponents(List<RecipeIngredient>? recipe, long units)
        {
            var lines = new List<BasketComponentLine>();
            if (recipe == null) return lines;

            // Nœuds atteignables depuis la recette : clé -> (nom, stock possédé, recette si c'est
            // un produit fabricable).
            var nodes = new Dictionary<string, (string Name, int Owned, List<RecipeIngredient>? Recipe)>();

            string? Resolve(RecipeIngredient r)
            {
                if (r.Quantity <= 0) return null;

                if (r.PotionId.HasValue)
                {
                    string key = $"P:{r.PotionId.Value}";
                    if (nodes.ContainsKey(key)) return key;
                    var sub = _potions.FirstOrDefault(p => p.Id == r.PotionId.Value);
                    if (sub == null) return null;
                    int owned = PotionProfits.FirstOrDefault(p => !p.IngredientId.HasValue && p.PotionId == sub.Id)?.QuantityOwned ?? 0;
                    nodes[key] = (sub.Name ?? "?", owned, sub.Recipe);
                    return key;
                }

                if (_ingredientsDict.TryGetValue(r.IngredientId, out var ing) && ing.Type.IsStockable())
                {
                    string key = $"I:{ing.Id}";
                    if (nodes.ContainsKey(key)) return key;
                    int owned = StockItems.FirstOrDefault(s => s.IngredientId == ing.Id)?.QuantityOwned ?? 0;
                    nodes[key] = (ing.Name ?? "?", owned, PotionProfits.FirstOrDefault(p => p.IngredientId == ing.Id)?.ProductRecipe);
                    return key;
                }

                return null;
            }

            // Ordre topologique (parents avant enfants) par parcours en profondeur ; le garde
            // "visited" neutralise une éventuelle dépendance circulaire.
            var postOrder = new List<string>();
            var visited = new HashSet<string>();
            void Visit(string key)
            {
                if (!visited.Add(key)) return;
                var node = nodes[key];
                if (node.Recipe != null)
                {
                    foreach (var r in node.Recipe)
                    {
                        string? child = Resolve(r);
                        if (child != null) Visit(child);
                    }
                }
                postOrder.Add(key);
            }

            var need = new Dictionary<string, long>();
            foreach (var r in recipe)
            {
                string? key = Resolve(r);
                if (key == null) continue;
                need[key] = need.GetValueOrDefault(key) + r.Quantity * units;
                Visit(key);
            }

            var toProduce = new Dictionary<string, long>();
            for (int i = postOrder.Count - 1; i >= 0; i--)
            {
                string key = postOrder[i];
                var node = nodes[key];
                long total = need.GetValueOrDefault(key);
                if (node.Recipe == null || !node.Recipe.Any(x => x.Quantity > 0)) continue;

                long missing = Math.Max(0, total - node.Owned);
                toProduce[key] = missing;
                if (missing == 0) continue;

                foreach (var r in node.Recipe)
                {
                    string? child = Resolve(r);
                    if (child != null) need[child] = need.GetValueOrDefault(child) + r.Quantity * missing;
                }
            }

            var gold = (Color)Application.Current!.Resources["AccentGold"];
            var primary = (Color)Application.Current!.Resources["TextPrimary"];

            // Une ligne de tableau : nom | stock / besoin | manque (à fabriquer pour un produit).
            BasketComponentLine Line(string key)
            {
                var node = nodes[key];
                long total = need[key];
                long missing = Math.Max(0, total - node.Owned);
                bool enough = missing == 0;
                var color = enough ? Colors.LightGreen : AppColors.Danger;
                return new BasketComponentLine
                {
                    Name = node.Name,
                    NameColor = primary,
                    Stock = $"{GallyonsFormat.Format0(node.Owned)} / {GallyonsFormat.Format0(total)}",
                    Missing = enough ? "✔" : $"-{GallyonsFormat.Format0(missing)}",
                    ValueColor = color
                };
            }

            BasketComponentLine Header(string title, string missingTitle) => new()
            {
                Name = title,
                NameColor = gold,
                Stock = "Stock / Besoin",
                Missing = missingTitle,
                ValueColor = gold,
                IsHeader = true
            };

            // Seuls les éléments réellement nécessaires (besoin > 0) sont listés.
            var products = nodes.Keys.Where(k => toProduce.ContainsKey(k) && need.GetValueOrDefault(k) > 0)
                .OrderBy(k => nodes[k].Name).ToList();
            var resources = nodes.Keys.Where(k => !toProduce.ContainsKey(k) && need.GetValueOrDefault(k) > 0)
                .OrderBy(k => nodes[k].Name).ToList();

            if (products.Count > 0)
            {
                lines.Add(Header("PRODUITS À FABRIQUER", "Manque"));
                lines.AddRange(products.Select(Line));
            }
            if (resources.Count > 0)
            {
                lines.Add(Header("RESSOURCES", "Manque"));
                lines.AddRange(resources.Select(Line));
            }

            return lines;
        }

        private void OnBasketDetailsClicked(object sender, EventArgs e)
        {
            if (sender is BindableObject { BindingContext: BasketLineViewModel line }) line.ToggleExpanded();
        }

        private void RebuildBasketLines()
        {
            foreach (var line in BasketLines) line.QuantityEdited -= OnBasketLineEdited;
            BasketLines.Clear();

            foreach (var item in _basketItems)
            {
                string name = _potions.FirstOrDefault(p => p.Id == item.PotionId)?.Name ?? "?";
                int potionId = item.PotionId;
                var line = new BasketLineViewModel(name, "🧪", item, null, () => PotionResalePrice(potionId),
                    () => PotionProfits.FirstOrDefault(p => !p.IngredientId.HasValue && p.PotionId == potionId),
                    qty => BuildBasketComponents(_potions.FirstOrDefault(p => p.Id == potionId)?.Recipe, qty),
                    $"P:{potionId}", _basketExpandedKeys);
                line.QuantityEdited += OnBasketLineEdited;
                BasketLines.Add(line);
            }
            foreach (var item in _basketResourceItems)
            {
                string name = _ingredientsDict.TryGetValue(item.IngredientId, out var ing) ? ing.Name ?? "?" : "?";
                int ingredientId = item.IngredientId;
                var line = new BasketLineViewModel(name, "📦", null, item, () => IngredientResalePrice(ingredientId),
                    () => PotionProfits.FirstOrDefault(p => p.IngredientId == ingredientId),
                    qty => BuildBasketComponents(PotionProfits.FirstOrDefault(p => p.IngredientId == ingredientId)?.ProductRecipe, qty),
                    $"I:{ingredientId}", _basketExpandedKeys);
                line.QuantityEdited += OnBasketLineEdited;
                BasketLines.Add(line);
            }

            OnPropertyChanged(nameof(BasketButtonText));
            OnPropertyChanged(nameof(BasketIsEmpty));
            OnPropertyChanged(nameof(BasketTotalDisplay));
        }

        // Prix de revente d'un produit (Potion), 0 s'il n'est pas défini.
        private float PotionResalePrice(int potionId)
            => PotionProfits.FirstOrDefault(p => !p.IngredientId.HasValue && p.PotionId == potionId)?.ResalePrice ?? 0;

        // Prix de revente d'une ressource vendue comme produit ; pour une ressource simple (sans
        // prix de revente), repli sur son prix unitaire s'il est défini.
        private float IngredientResalePrice(int ingredientId)
        {
            var asProduct = PotionProfits.FirstOrDefault(p => p.IngredientId == ingredientId);
            if (asProduct != null) return asProduct.ResalePrice;
            return _ingredientsDict.TryGetValue(ingredientId, out var ing) ? ing.Price ?? 0 : 0;
        }

        public float BasketTotal => BasketLines.Sum(l => l.LineTotal);
        public string BasketTotalDisplay => $"Total : {GallyonsFormat.Amount(BasketTotal)}";

        // Recalcule les prix affichés (prix de revente modifié, quantité changée...).
        private void RefreshBasketPrices()
        {
            foreach (var line in BasketLines) line.RefreshPrice();
            OnPropertyChanged(nameof(BasketTotalDisplay));
        }

        private void OnBasketChanged(bool open = false)
        {
            RebuildBasketLines();
            if (open) IsBasketOpen = true;
            ScheduleApplyFiltersAndSave();
        }

        // Quantité d'une ligne modifiée au clavier : à 0 la ligne disparaît, sinon recalcul.
        private void OnBasketLineEdited(object? sender, EventArgs e)
        {
            if (sender is not BasketLineViewModel line) return;

            if (line.Quantity <= 0)
            {
                if (line.PotionLine != null) _basketItems.Remove(line.PotionLine);
                if (line.ResourceLine != null) _basketResourceItems.Remove(line.ResourceLine);
                OnBasketChanged();
            }
            else
            {
                OnPropertyChanged(nameof(BasketTotalDisplay));
                ScheduleApplyFiltersAndSave();
            }
        }

        private void AddPotionToBasket(int potionId)
        {
            var existing = _basketItems.FirstOrDefault(i => i.PotionId == potionId);
            if (existing != null) existing.Quantity++;
            else _basketItems.Add(new OrderItem(potionId, 1));
            OnBasketChanged(open: true);
        }

        private void AddIngredientToBasket(int ingredientId)
        {
            var existing = _basketResourceItems.FirstOrDefault(i => i.IngredientId == ingredientId);
            if (existing != null) existing.Quantity++;
            else _basketResourceItems.Add(new OrderResourceItem(ingredientId, 1));
            OnBasketChanged(open: true);
        }

        private void OnAddStockToBasketClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is StockItemViewModel item)
                AddIngredientToBasket(item.IngredientId);
        }

        private void OnAddProductToBasketClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is PotionProfitViewModel item)
            {
                if (item.IngredientId.HasValue) AddIngredientToBasket(item.IngredientId.Value);
                else AddPotionToBasket(item.PotionId);
            }
        }

        private void OnToggleBasketClicked(object sender, EventArgs e) => IsBasketOpen = !IsBasketOpen;

        private async void OnBasketLineIncrementClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: BasketLineViewModel line }) return;
            if (await this.AskQuantityAsync(line.Name, adding: true) is int quantity)
                line.Quantity += quantity;
        }

        private async void OnBasketLineDecrementClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: BasketLineViewModel line }) return;
            if (await this.AskQuantityAsync(line.Name, adding: false) is int quantity)
                line.Quantity = Math.Max(line.Quantity - quantity, 0);
        }

        private void OnBasketLineRemoveClicked(object sender, EventArgs e)
        {
            if (sender is Button { CommandParameter: BasketLineViewModel line }) line.Quantity = 0;
        }

        private async void OnClearBasketClicked(object sender, EventArgs e)
        {
            if (BasketIsEmpty) return;

            int count = _basketItems.Count + _basketResourceItems.Count;
            bool confirm = await DisplayAlertAsync(
                "Vider le panier ?",
                count > 1 ? $"Les {count} lignes du panier seront retirées." : "La ligne du panier sera retirée.",
                "Vider",
                "Garder");
            if (!confirm) return;

            _basketItems.Clear();
            _basketResourceItems.Clear();
            OnBasketChanged();
        }

        // Transforme le panier en commande : OrderEditorPage s'ouvre pré-rempli (le panier est
        // vidé une fois la commande enregistrée).
        private async void OnBasketToOrderClicked(object sender, EventArgs e)
        {
            if (BasketIsEmpty) return;

            // Enregistre d'abord le panier tel quel : OrderEditorPage relit Business.json.
            _pendingUpdateCts?.Cancel();
            try { await PersistBusinessDataAsync(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Basket persist error: {ex.Message}"); }

            await Navigation.PushAsync(new OrderEditorPage(
                _basketItems.Select(i => new OrderItem(i.PotionId, i.Quantity)).ToList(),
                _basketResourceItems.Select(i => new OrderResourceItem(i.IngredientId, i.Quantity)).ToList(),
                BasketTotal));
        }

        // "N" (aucune commande terminable) ou "N/M" (N en cours, dont M terminables avec le stock
        // actuel) : le "/M" est omis quand M vaut 0. Terminable = tous les produits/ressources
        // demandés sont possédés en quantité suffisante (même règle que le bouton de
        // OrdersManagerPage).
        public string OrdersButtonText
        {
            get
            {
                var pendingOrders = _orders.Where(o => !o.IsCompleted).ToList();
                int completable = pendingOrders.Count(CanCompleteOrder);
                return completable > 0
                    ? $"📋 Commandes ({pendingOrders.Count}/{completable})"
                    : $"📋 Commandes ({pendingOrders.Count})";
            }
        }

        private bool CanCompleteOrder(Order order)
        {
            foreach (var item in order.Items)
            {
                int owned = PotionProfits.FirstOrDefault(p => !p.IngredientId.HasValue && p.PotionId == item.PotionId)?.QuantityOwned ?? 0;
                if (owned < item.Quantity) return false;
            }
            foreach (var resourceItem in order.ResourceItems)
            {
                int owned = StockItems.FirstOrDefault(s => s.IngredientId == resourceItem.IngredientId)?.QuantityOwned ?? 0;
                if (owned < resourceItem.Quantity) return false;
            }
            return true;
        }

        // Catégories réellement persistées (créées/supprimées par l'utilisateur),
        // partagées entre les ressources et les produits finis.
        public ObservableCollection<BusinessCategory> Categories { get; set; } = new();

        // Options du picker "Filtrer par catégorie" ("Toutes" + Categories), côté produits
        public ObservableCollection<CategoryFilterOption> FilterOptions { get; set; } = new();

        // Options des pickers de catégorie par ligne (Non catégorisé + Categories)
        public ObservableCollection<BusinessCategory> CategoryPickerOptions { get; set; } = new();

        private CategoryFilterOption? _selectedFilter;
        public CategoryFilterOption? SelectedFilter
        {
            get => _selectedFilter;
            set
            {
                if (_selectedFilter != value)
                {
                    _selectedFilter = value;
                    OnPropertyChanged();
                    ApplyFilters();
                }
            }
        }

        private string _searchText = "";
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (_searchText != value)
                {
                    _searchText = value;
                    OnPropertyChanged();
                    ApplyFilters();
                }
            }
        }

        public ObservableCollection<SortOption<StockItemViewModel>> StockSortOptions { get; } = new();

        private SortOption<StockItemViewModel>? _selectedStockSort;
        public SortOption<StockItemViewModel>? SelectedStockSort
        {
            get => _selectedStockSort;
            set
            {
                if (_selectedStockSort != value)
                {
                    _selectedStockSort = value;
                    OnPropertyChanged();
                    ApplyFilters();
                }
            }
        }

        public ObservableCollection<SortOption<PotionProfitViewModel>> ProductSortOptions { get; } = new();

        private SortOption<PotionProfitViewModel>? _selectedProductSort;
        public SortOption<PotionProfitViewModel>? SelectedProductSort
        {
            get => _selectedProductSort;
            set
            {
                if (_selectedProductSort != value)
                {
                    _selectedProductSort = value;
                    OnPropertyChanged();
                    ApplyFilters();
                }
            }
        }

        public ObservableCollection<StockItemViewModel> StockItems { get; set; } = new();
        public ObservableCollection<PotionProfitViewModel> PotionProfits { get; set; } = new();

        // Ressources/produits regroupés par catégorie (accordéon), "Non catégorisé" en dernier.
        // L'état plié/déplié est conservé entre deux reconstructions (par nom de catégorie).
        public ObservableCollection<StockCategoryGroupViewModel> StockGroups { get; set; } = new();
        public ObservableCollection<ProductCategoryGroupViewModel> ProductGroups { get; set; } = new();

        private const string UncategorizedGroupName = "— Non catégorisé —";
        private readonly Dictionary<string, bool> _stockGroupExpanded = new();
        private readonly Dictionary<string, bool> _productGroupExpanded = new();

        public BusinessPage()
        {
            InitializeComponent();

            StockSortOptions.Add(new SortOption<StockItemViewModel>("Nom (A→Z)", items => items.OrderBy(i => i.Name)));
            StockSortOptions.Add(new SortOption<StockItemViewModel>("Quantité possédée (croissant)", items => items.OrderBy(i => i.QuantityOwned)));
            StockSortOptions.Add(new SortOption<StockItemViewModel>("Quantité possédée (décroissant)", items => items.OrderByDescending(i => i.QuantityOwned)));
            StockSortOptions.Add(new SortOption<StockItemViewModel>("Prix unitaire (croissant)", items => items.OrderBy(i => i.UnitPrice ?? 0)));
            StockSortOptions.Add(new SortOption<StockItemViewModel>("Prix unitaire (décroissant)", items => items.OrderByDescending(i => i.UnitPrice ?? 0)));
            StockSortOptions.Add(new SortOption<StockItemViewModel>("Besoin / manque (croissant)", items => items.OrderBy(i => i.TotalShortfall).ThenBy(i => i.Name)));
            StockSortOptions.Add(new SortOption<StockItemViewModel>("Besoin / manque (décroissant)", items => items.OrderByDescending(i => i.TotalShortfall).ThenBy(i => i.Name)));
            StockSortOptions.Add(new SortOption<StockItemViewModel>("Catégorie", items => items.OrderBy(i => i.CategoriesDisplay)));
            _selectedStockSort = StockSortOptions.First(o => o.Label == "Besoin / manque (décroissant)");

            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Nom (A→Z)", items => items.OrderBy(i => i.Name)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Quantité possédée (croissant)", items => items.OrderBy(i => i.QuantityOwned)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Quantité possédée (décroissant)", items => items.OrderByDescending(i => i.QuantityOwned)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Marge / unité (croissant)", items => items.OrderBy(i => i.MarginPerUnit)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Marge / unité (décroissant)", items => items.OrderByDescending(i => i.MarginPerUnit)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Revente (croissant)", items => items.OrderBy(i => i.ResalePrice).ThenBy(i => i.Name)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Revente (décroissant)", items => items.OrderByDescending(i => i.ResalePrice).ThenBy(i => i.Name)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Coût (croissant)", items => items.OrderBy(i => i.UnitCost)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Coût (décroissant)", items => items.OrderByDescending(i => i.UnitCost)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Fabricables (croissant)", items => items.OrderBy(i => i.MaxCraftable)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Fabricables (décroissant)", items => items.OrderByDescending(i => i.MaxCraftable)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Besoin / manque (croissant)", items => items.OrderBy(i => i.TotalShortfall).ThenBy(i => i.Name)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Besoin / manque (décroissant)", items => items.OrderByDescending(i => i.TotalShortfall).ThenBy(i => i.Name)));
            ProductSortOptions.Add(new SortOption<PotionProfitViewModel>("Catégorie", items => items.OrderBy(i => i.SelectedCategory?.Name ?? "")));
            _selectedProductSort = ProductSortOptions.First(o => o.Label == "Besoin / manque (décroissant)");

            BindingContext = this;
            ShowList(products: false);
        }

        // Liste affichée quand la page est trop étroite pour en montrer deux.
        private bool _showProductsList;

        protected override void OnSizeAllocated(double width, double height)
        {
            base.OnSizeAllocated(width, height);
            ApplyLayout(width);
        }

        // Place les listes et le panier selon la largeur (règles dans BusinessLayout) :
        // le panier ne recouvre jamais rien, quitte à n'afficher qu'une liste à la fois.
        private void ApplyLayout(double pageWidth)
        {
            if (pageWidth <= 0) return;

            bool searchBelow = BusinessLayout.SearchOnOwnRow(pageWidth);
            Grid.SetRow(SearchBox, searchBelow ? 1 : 0);
            Grid.SetColumn(SearchBox, searchBelow ? 0 : 1);
            Grid.SetColumnSpan(SearchBox, searchBelow ? 3 : 1);
            SearchBox.Margin = new Thickness(0, searchBelow ? 10 : 0, 0, 0);

            var layout = BusinessLayout.For(pageWidth, IsBasketOpen);
            bool bothLists = layout.ShowLists && !layout.SingleList;
            bool oneList = layout.ShowLists && layout.SingleList;

            ListTabs.IsVisible = oneList;
            StockColumn.IsVisible = bothLists || (oneList && !_showProductsList);
            ProductsColumn.IsVisible = bothLists || (oneList && _showProductsList);

            Grid.SetColumn(ProductsColumn, bothLists ? 1 : 0);
            Grid.SetColumnSpan(StockColumn, bothLists ? 1 : 2);
            Grid.SetColumnSpan(ProductsColumn, bothLists ? 1 : 2);
            double halfGap = bothLists ? BusinessLayout.Gap / 2 : 0;
            StockColumn.Margin = new Thickness(0, 0, halfGap, 0);
            ProductsColumn.Margin = new Thickness(halfGap, 0, 0, 0);

            // Largeur de colonne fixée ici : en "Auto", la grille donnait une largeur nulle au panier.
            bool basketColumn = IsBasketOpen && layout.ShowLists;
            MainGrid.ColumnDefinitions[2].Width = new GridLength(basketColumn ? layout.BasketWidth + BusinessLayout.Gap : 0);
            Grid.SetColumn(BasketPanel, layout.ShowLists ? 2 : 0);
            Grid.SetColumnSpan(BasketPanel, layout.ShowLists ? 1 : 3);
            BasketPanel.Margin = new Thickness(layout.ShowLists ? BusinessLayout.Gap : 0, 0, 0, 0);
        }

        private void OnStockTabClicked(object sender, EventArgs e) => ShowList(products: false);

        private void OnProductsTabClicked(object sender, EventArgs e) => ShowList(products: true);

        private void ShowList(bool products)
        {
            _showProductsList = products;
            MarkTab(StockTab, StockTabMark, "Stock", !products);
            MarkTab(ProductsTab, ProductsTabMark, "Produits", products);
            ApplyLayout(Width);
        }

        // Soulignement plutôt que couleur du bouton : sous Windows, celle-ci ne se repeint pas
        // après le premier affichage.
        private static void MarkTab(Button tab, BoxView mark, string name, bool selected)
        {
            mark.Opacity = selected ? 1 : 0;
            tab.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
            SemanticProperties.SetDescription(tab, selected ? $"{name}, liste affichée" : name);
        }

        // Seul point de chargement : OnAppearing se déclenche déjà à la toute première
        // apparition de la page, donc pas besoin d'un second appel dans le constructeur.
        // L'avoir en plus provoquait deux InitializeDataAsync() concurrents qui vidaient/
        // reconstruisaient les mêmes ObservableCollection en parallèle, ce qui pouvait laisser
        // les CollectionView (StockGroups/ProductGroups) visuellement vides sur WinUI malgré des
        // données correctement chargées en mémoire.
        protected override async void OnAppearing()
        {
            base.OnAppearing();

            // Récoltes détectées pendant que la page est affichée. Hors écran, rien à suivre : la
            // page relit le fichier à son retour.
            if (Harvest is { } harvest)
            {
                harvest.StockChanged -= OnHarvestStockChanged;
                harvest.StockChanged += OnHarvestStockChanged;
            }

            await InitializeDataAsync();
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            if (Harvest is { } harvest) harvest.StockChanged -= OnHarvestStockChanged;
        }

        private static Services.HarvestService? Harvest =>
            IPlatformApplication.Current?.Services.GetService<Services.HarvestService>();

        // Dernière récolte détectée comprise dans les quantités affichées (voir BusinessDataStore).
        private long _harvestSequence;

        private void OnHarvestStockChanged(object? sender, Services.HarvestStockChange change)
        {
            if (change.Sequence <= _harvestSequence) return; // déjà lue dans le fichier
            var item = StockItems.FirstOrDefault(s => s.IngredientId == change.IngredientId);
            if (item == null) return;

            // Avant la quantité : la sauvegarde qu'elle déclenche ne doit pas rejouer la récolte.
            _harvestSequence = change.Sequence;
            item.QuantityOwned = Math.Max(item.QuantityOwned + change.Delta, 0);
        }

        private async Task InitializeDataAsync()
        {
            try
            {
                await EnsureDataFilesExist();

                string ingredientsPath = Path.Combine(FileSystem.AppDataDirectory, IngredientsAssetPath);
                string ingredientsJson = await File.ReadAllTextAsync(ingredientsPath);
                _ingredientsDict = SevenwandsTools.DeserializeIngredients(ingredientsJson);

                string potionsPath = Path.Combine(FileSystem.AppDataDirectory, PotionsAssetPath);
                string potionsJson = await File.ReadAllTextAsync(potionsPath);
                _potions = SevenwandsTools.DeserializePotions(potionsJson);

                var businessData = await SevenwandsTools.LoadBusinessDataFromJson(
                    Path.Combine(FileSystem.AppDataDirectory, BusinessAssetPath));

                Categories.Clear();
                foreach (var category in businessData.Categories.OrderBy(c => c.Name))
                {
                    Categories.Add(category);
                }
                RebuildCategoryOptions();
                _selectedFilter = FilterOptions.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedFilter));

                // _orders doit être assigné avant ApplyFilters : les accordéons "commande" en
                // dépendent dès le premier affichage.
                _orders = businessData.Orders;
                _basketItems = businessData.BasketItems;
                _basketResourceItems = businessData.BasketResourceItems;
                RebuildBasketLines();
                _treasury = businessData.Treasury;
                _harvestSequence = businessData.HarvestSequence;

                BuildStockItems(businessData);
                RecomputePotionProfits(businessData);
                ApplyFilters();
                RefreshBasketPrices();
                OnPropertyChanged(nameof(TreasuryDisplay));
                OnPropertyChanged(nameof(OrdersButtonText));

                System.Diagnostics.Debug.WriteLine($"📦 BusinessPage: {StockItems.Count} ressources, {PotionProfits.Count} produits, {Categories.Count} catégories chargées");
            }
            catch (Exception ex)
            {
                await DisplayAlert("Erreur", $"Erreur lors du chargement des données commerciales: {ex.Message}", "OK");
                System.Diagnostics.Debug.WriteLine($"Error loading business data: {ex.Message}");
            }
        }

        /// <summary>
        /// S'assure que les fichiers JSON existent dans AppDataDirectory (copie initiale si nécessaire).
        /// </summary>
        private async Task EnsureDataFilesExist()
        {
            string ingredientsPath = Path.Combine(FileSystem.AppDataDirectory, IngredientsAssetPath);
            string potionsPath = Path.Combine(FileSystem.AppDataDirectory, PotionsAssetPath);
            string businessPath = Path.Combine(FileSystem.AppDataDirectory, BusinessAssetPath);

            if (!File.Exists(ingredientsPath))
            {
                await SevenwandsTools.SaveIngredientsToJson(ingredientsPath, new Dictionary<int, Ingredient>());
            }

            if (!File.Exists(potionsPath))
            {
                await SevenwandsTools.SavePotionsToJson(potionsPath, new List<Potion>());
            }

            if (!File.Exists(businessPath))
            {
                await SevenwandsTools.SaveBusinessDataToJson(businessPath, BusinessData.CreateDefault());
            }
        }

        /// <summary>
        /// Reconstruit les listes d'options de catégories (filtre produits + pickers de ligne)
        /// à partir de la liste Categories actuelle.
        /// </summary>
        private void RebuildCategoryOptions()
        {
            FilterOptions.Clear();
            FilterOptions.Add(new CategoryFilterOption { CategoryId = null, Name = "Toutes", IsSystem = true });
            foreach (var category in Categories.OrderBy(c => c.Name))
            {
                FilterOptions.Add(new CategoryFilterOption { CategoryId = category.Id, Name = category.Name, IsSystem = false });
            }

            CategoryPickerOptions.Clear();
            CategoryPickerOptions.Add(_uncategorizedOption);
            foreach (var category in Categories.OrderBy(c => c.Name))
            {
                CategoryPickerOptions.Add(category);
            }
        }

        private BusinessCategory ResolveCategory(int? categoryId)
        {
            if (categoryId == null) return _uncategorizedOption;
            return Categories.FirstOrDefault(c => c.Id == categoryId) ?? _uncategorizedOption;
        }

        private static int? PersistedCategoryId(BusinessCategory? category)
            => (category == null || category.Id == UncategorizedCategoryId) ? null : category.Id;

        private void BuildStockItems(BusinessData businessData)
        {
            foreach (var item in StockItems)
            {
                item.QuantityChanged -= OnStockItemChanged;
                item.UnitsProduced -= OnStockUnitsProduced;
            }
            StockItems.Clear();

            var stockByIngredientId = businessData.IngredientStocks.ToDictionary(s => s.IngredientId);
            var priced = ResalePricing.Apply(_ingredientsDict, businessData.IngredientStocks.ToDictionary(s => s.IngredientId, s => s.ResalePrice));

            foreach (var ingredient in _ingredientsDict.Values
                .Where(i => i.Type.IsStockable())
                .OrderBy(i => i.Name))
            {
                stockByIngredientId.TryGetValue(ingredient.Id, out var existingStock);

                var assignedCategoryIds = EffectiveCategoryIds(existingStock);
                var vm = new StockItemViewModel
                {
                    IngredientId = ingredient.Id,
                    Name = ingredient.Name ?? "",
                    UnitPrice = priced[ingredient.Id].Price,
                    IsResalePrice = !ReferenceEquals(priced[ingredient.Id], ingredient),
                    PriceMin = ingredient.PriceMin,
                    PriceMax = ingredient.PriceMax,
                    QuantityOwned = existingStock?.QuantityOwned ?? 0,
                    AssignedCategories = assignedCategoryIds
                        .Select(id => Categories.FirstOrDefault(c => c.Id == id))
                        .Where(c => c != null)
                        .Select(c => c!)
                        .ToList()
                };
                vm.QuantityChanged += OnStockItemChanged;
                vm.UnitsProduced += OnStockUnitsProduced;
                StockItems.Add(vm);
            }
        }

        // Migration douce : avant le multi-catégorie, une ressource ne stockait qu'un seul
        // category_id. On le reprend comme unique catégorie initiale si category_ids est vide.
        private static IEnumerable<int> EffectiveCategoryIds(IngredientStock? stock)
        {
            if (stock == null) return Enumerable.Empty<int>();
            if (stock.CategoryIds.Any()) return stock.CategoryIds;
            return stock.LegacyCategoryId.HasValue ? new[] { stock.LegacyCategoryId.Value } : Enumerable.Empty<int>();
        }

        // Un changement sur une ressource de stock affecte le nombre de produits fabricables :
        // on recalcule ces compteurs immédiatement (peu coûteux, met juste à jour des propriétés
        // déjà liées), puis on planifie le retri/regroupement + la sauvegarde.
        private void OnStockItemChanged(object? sender, EventArgs e)
        {
            RefreshCraftableCounts();
            ScheduleApplyFiltersAndSave();
        }

        // Un changement sur un produit (prix de revente, quantité possédée, catégorie) peut
        // affecter le fabricable d'un AUTRE produit qui le référence comme composant de recette
        // (ex: la quantité de "Chocolat" possédée influe sur le fabricable de "Praline") : on
        // recalcule donc aussi les compteurs fabricables ici, comme pour le stock de ressources.
        private void OnProductItemChanged(object? sender, EventArgs e)
        {
            RefreshCosts();
            RefreshBasketPrices();
            RefreshCraftableCounts();
            ScheduleApplyFiltersAndSave();
        }

        // Reconstruire les accordéons (StockGroups/ProductGroups) reconstruit entièrement les
        // CollectionView imbriquées : coûteux sur WinUI, perceptible comme un délai entre le clic
        // (+/-, saisie d'un prix) et son retour visuel si on le fait à chaque changement. Et
        // lancer une sauvegarde indépendante à chaque frappe/clic peut faire chevaucher plusieurs
        // écritures concurrentes sur Business.json (risque de fichier corrompu). On regroupe donc
        // retri/regroupement et sauvegarde dans un seul enchaînement différé : les clics rapprochés
        // annulent le précédent, une seule écriture séquentielle a lieu une fois le calme revenu.
        // Les propriétés affichées (quantité, marge, fabricables...) restent mises à jour
        // instantanément via le binding, indépendamment de ce délai.
        private CancellationTokenSource? _pendingUpdateCts;
        private const int PendingUpdateDebounceMs = 300;

        private void ScheduleApplyFiltersAndSave()
        {
            _pendingUpdateCts?.Cancel();
            var cts = new CancellationTokenSource();
            _pendingUpdateCts = cts;
            _ = RunDeferredUpdateAsync(cts.Token);
        }

        private async Task RunDeferredUpdateAsync(CancellationToken token)
        {
            try
            {
                await Task.Delay(PendingUpdateDebounceMs, token);
            }
            catch (TaskCanceledException)
            {
                return;
            }

            if (token.IsCancellationRequested) return;

            ApplyFilters();

            try
            {
                await PersistBusinessDataAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Autosave error: {ex.Message}");
            }
        }

        // Liste des ressources physiques (stockables) et/ou produits finis qu'une recette
        // consomme, avec la quantité déjà possédée en stock pour chacun — sert à afficher le
        // détail par ressource (à la place d'un simple nombre "Fabricables") et à calculer ce
        // nombre pour le tri. Un composant "produit" (recette d'un produit référençant un autre
        // produit, ex: Chocolat dans la recette de Praline) est traité exactement comme une
        // ressource : son stock possédé fait foi, sans distinction dans l'affichage ni le calcul.
        // "recipe" vient soit de Potion.Recipe, soit de IngredientStock.ProductRecipe (une
        // ressource-produit peut aussi avoir sa propre "recette" de composants).
        // "ownerMissingAmount" est le nombre d'unités de la recette elle-même qu'il reste à
        // produire (voir ComputeMissingProduction ci-dessous : déjà netté du stock possédé de la
        // recette elle-même) : sert à calculer, pour chaque composant, le manque agrégé sur toute
        // la chaîne (ownerMissingAmount × ratio - possédé), et non plus juste le ratio par unité.
        private static List<ResourceRequirement> BuildResourceRequirements(
            List<RecipeIngredient> recipe,
            Dictionary<int, Ingredient> ingredientsDict,
            Dictionary<int, int> stockByIngredientId,
            Dictionary<int, Potion> potionsById,
            Dictionary<int, int> stockByPotionId,
            int ownerMissingAmount)
        {
            var requirements = new List<ResourceRequirement>();

            foreach (var r in recipe)
            {
                if (r.Quantity <= 0) continue;

                if (r.PotionId.HasValue)
                {
                    if (!potionsById.TryGetValue(r.PotionId.Value, out var subProduct)) continue;
                    int owned = stockByPotionId.TryGetValue(r.PotionId.Value, out var o) ? o : 0;
                    requirements.Add(new ResourceRequirement
                    {
                        Name = subProduct.Name ?? "?",
                        Owned = owned,
                        NeededPerUnit = r.Quantity,
                        AggregateShortfall = Math.Max(0, ownerMissingAmount * r.Quantity - owned)
                    });
                }
                else if (ingredientsDict.TryGetValue(r.IngredientId, out var ing) && ing.Type.IsStockable())
                {
                    int owned = stockByIngredientId.TryGetValue(r.IngredientId, out var o) ? o : 0;
                    requirements.Add(new ResourceRequirement
                    {
                        Name = ing.Name ?? "?",
                        Owned = owned,
                        NeededPerUnit = r.Quantity,
                        AggregateShortfall = Math.Max(0, ownerMissingAmount * r.Quantity - owned)
                    });
                }
            }

            return requirements;
        }

        // Additionne, pour chaque produit et ressource demandés par une commande, la quantité
        // demandée sur TOUTES les commandes en cours (pas les commandes déjà terminées, dont le
        // stock a déjà été livré) : c'est le point de départ ("demande directe") du calcul de
        // manque agrégé.
        private static (Dictionary<int, int> ByPotion, Dictionary<int, int> ByIngredient) ComputePendingOrderDemand(List<Order> orders)
        {
            var byPotion = new Dictionary<int, int>();
            var byIngredient = new Dictionary<int, int>();

            foreach (var order in orders.Where(o => !o.IsCompleted))
            {
                foreach (var item in order.Items)
                {
                    byPotion[item.PotionId] = byPotion.GetValueOrDefault(item.PotionId) + item.Quantity;
                }
                foreach (var resourceItem in order.ResourceItems)
                {
                    byIngredient[resourceItem.IngredientId] = byIngredient.GetValueOrDefault(resourceItem.IngredientId) + resourceItem.Quantity;
                }
            }

            return (byPotion, byIngredient);
        }

        // Calcule, pour CHAQUE produit/ressource-produit du catalogue entier, la quantité "à
        // produire en plus" (manquante) qui détermine le manque affiché à côté de chaque
        // composant de sa recette. Type MRP (Material Requirements Planning) : à chaque étage, on
        // NETTE la demande contre ce qui est déjà possédé AVANT de la redescendre plus bas - sinon
        // un produit déjà partiellement en stock (ex: 9 Cognac déjà possédés sur 100 commandés)
        // ferait redescendre une demande de ressources pour la totalité (100), alors que les 9
        // déjà fabriqués ont déjà consommé leurs propres ressources dans le passé.
        // Manquant(N) = max(0, CibleBrute(N) - Possédé(N))
        // CibleBrute(N) = demande directe des commandes EN COURS + Σ Manquant(consommateur) × ratio
        // "visiting" (via le cache mémoïsé) protège contre une dépendance circulaire.
        private static Dictionary<string, int> ComputeMissingProduction(
            List<Potion> potions,
            Dictionary<int, List<RecipeIngredient>> productRecipeByIngredientId,
            Dictionary<int, Ingredient> ingredientsDict,
            Dictionary<int, int> stockByIngredientId,
            Dictionary<int, int> stockByPotionId,
            Dictionary<int, int> orderDemandByPotionId,
            Dictionary<int, int> orderDemandByIngredientId)
        {
            var recipeByKey = new Dictionary<string, List<RecipeIngredient>>();
            foreach (var potion in potions)
            {
                recipeByKey[$"P:{potion.Id}"] = potion.Recipe;
            }
            foreach (var kv in productRecipeByIngredientId)
            {
                if (ingredientsDict.TryGetValue(kv.Key, out var ing) && ing.Type.IsSellableAsProduct())
                {
                    recipeByKey[$"I:{kv.Key}"] = kv.Value;
                }
            }

            var consumersOf = new Dictionary<string, List<(string ConsumerKey, int Ratio)>>();
            foreach (var (nodeKey, recipe) in recipeByKey)
            {
                foreach (var r in recipe)
                {
                    if (r.Quantity <= 0) continue;
                    string componentKey = r.PotionId.HasValue ? $"P:{r.PotionId.Value}" : $"I:{r.IngredientId}";
                    if (!consumersOf.TryGetValue(componentKey, out var list))
                    {
                        list = new List<(string, int)>();
                        consumersOf[componentKey] = list;
                    }
                    list.Add((nodeKey, r.Quantity));
                }
            }

            int GetDirectDemand(string key)
            {
                int id = int.Parse(key.Substring(2));
                return key[0] == 'P'
                    ? orderDemandByPotionId.GetValueOrDefault(id)
                    : orderDemandByIngredientId.GetValueOrDefault(id);
            }

            int GetOwned(string key)
            {
                int id = int.Parse(key.Substring(2));
                return key[0] == 'P'
                    ? stockByPotionId.GetValueOrDefault(id)
                    : stockByIngredientId.GetValueOrDefault(id);
            }

            var cache = new Dictionary<string, int>();

            int GetMissing(string key, HashSet<string> visiting)
            {
                if (cache.TryGetValue(key, out var cached)) return cached;
                if (!visiting.Add(key)) return 0;

                int induced = 0;
                if (consumersOf.TryGetValue(key, out var consumers))
                {
                    foreach (var (consumerKey, ratio) in consumers)
                    {
                        induced += GetMissing(consumerKey, visiting) * ratio;
                    }
                }

                int grossTarget = GetDirectDemand(key) + induced;
                int result = Math.Max(0, grossTarget - GetOwned(key));
                visiting.Remove(key);
                cache[key] = result;
                return result;
            }

            // Toutes les ressources stockables (pas seulement celles vendables comme produit) :
            // sans ça, une ressource brute purement consommée par une recette (jamais commandée
            // ni vendue elle-même) n'aurait jamais son manque calculé/mis en cache, alors que
            // c'est justement ce qu'on veut afficher côté onglet Ressources.
            var allKeys = new HashSet<string>(recipeByKey.Keys);
            foreach (var id in orderDemandByPotionId.Keys) allKeys.Add($"P:{id}");
            foreach (var id in orderDemandByIngredientId.Keys) allKeys.Add($"I:{id}");
            foreach (var ing in ingredientsDict.Values.Where(i => i.Type.IsStockable())) allKeys.Add($"I:{ing.Id}");

            foreach (var key in allKeys)
            {
                GetMissing(key, new HashSet<string>());
            }

            return cache;
        }

        private static int ComputeMaxCraftable(List<ResourceRequirement> requirements)
        {
            // Aucune ressource physique requise : fabrication illimitée. Sinon, limité par la
            // ressource la plus rare (stock possédé / quantité nécessaire par unité).
            return requirements.Count == 0
                ? -1
                : requirements.Select(r => r.Owned / r.NeededPerUnit).Min();
        }

        // Un prix de revente saisi change le prix de base de la ressource-produit, donc le coût de
        // tout ce qui la consomme : mise à jour en place, sans reconstruire les collections.
        private void RefreshCosts()
        {
            var resale = PotionProfits
                .Where(p => p.IngredientId.HasValue)
                .ToDictionary(p => p.IngredientId!.Value, p => p.ResalePrice);
            var priced = ResalePricing.Apply(_ingredientsDict, resale);
            var potionsById = _potions.ToDictionary(p => p.Id);
            var productRecipeByIngredientId = PotionProfits
                .Where(p => p.IngredientId.HasValue)
                .ToDictionary(p => p.IngredientId!.Value, p => p.ProductRecipe);

            foreach (var profit in PotionProfits)
            {
                var (cost, min, max) = ComputeUnitCosts(profit, priced, potionsById, productRecipeByIngredientId);
                profit.SetCosts(cost, min, max);
            }

            foreach (var stockItem in StockItems)
            {
                if (!_ingredientsDict.TryGetValue(stockItem.IngredientId, out var ingredient)) continue;
                stockItem.SetUnitPrice(priced[ingredient.Id].Price, !ReferenceEquals(priced[ingredient.Id], ingredient));
            }
        }

        // Coût actuel, mini et maxi d'une ligne produit. Le coût PROPRE d'une ressource-produit
        // part de son prix saisi ou de sa recette, jamais de sa revente (marge nulle sinon) ; les
        // composants, eux, sont pris dans "priced".
        private (float Cost, float Min, float Max) ComputeUnitCosts(
            PotionProfitViewModel profit,
            Dictionary<int, Ingredient> priced,
            Dictionary<int, Potion> potionsById,
            Dictionary<int, List<RecipeIngredient>> productRecipeByIngredientId)
        {
            float CostAt(PriceBound bound)
            {
                if (profit.IngredientId is int id)
                {
                    return _ingredientsDict.TryGetValue(id, out var ingredient)
                        ? RecipeCostCalculator.UnitCost(ingredient, priced, potionsById, productRecipeByIngredientId, new HashSet<string> { $"I:{id}" }, bound)
                        : 0;
                }

                return potionsById.TryGetValue(profit.PotionId, out var potion)
                    ? RecipeCostCalculator.Calculate(potion.Recipe, priced, potionsById, productRecipeByIngredientId, new HashSet<string> { $"P:{potion.Id}" }, bound)
                    : 0;
            }

            return (CostAt(PriceBound.Current), CostAt(PriceBound.Min), CostAt(PriceBound.Max));
        }

        // Recalcule le détail par ressource et le nombre de produits fabricables (dépendent du
        // stock de ressources) sans reconstruire la collection PotionProfits : conserve les
        // instances existantes (et donc le focus/l'état d'édition en cours).
        private void RefreshCraftableCounts()
        {
            var stockByIngredientId = StockItems.ToDictionary(s => s.IngredientId, s => s.QuantityOwned);
            var potionsById = _potions.ToDictionary(p => p.Id);
            // Exclut les entrées "Ressource vendue comme Produit" (IngredientId renseigné) :
            // elles partagent toutes le sentinel PotionId=0, un ToDictionary planterait sinon
            // sur la clé dupliquée dès la 2e entrée.
            var stockByPotionId = PotionProfits.Where(p => !p.IngredientId.HasValue).ToDictionary(p => p.PotionId, p => p.QuantityOwned);
            var productRecipeByIngredientId = PotionProfits
                .Where(p => p.IngredientId.HasValue)
                .ToDictionary(p => p.IngredientId!.Value, p => p.ProductRecipe);

            var (orderDemandByPotionId, orderDemandByIngredientId) = ComputePendingOrderDemand(_orders);
            var missingProduction = ComputeMissingProduction(_potions, productRecipeByIngredientId, _ingredientsDict, stockByIngredientId, stockByPotionId, orderDemandByPotionId, orderDemandByIngredientId);

            foreach (var profit in PotionProfits)
            {
                if (profit.IngredientId.HasValue)
                {
                    // Ressource vendue comme produit avec sa propre recette optionnelle (vide =
                    // ressource brute, Fabricable reste illimité).
                    int ownerMissing = missingProduction.TryGetValue($"I:{profit.IngredientId.Value}", out var t1) ? t1 : 0;
                    var ingRequirements = BuildResourceRequirements(profit.ProductRecipe, _ingredientsDict, stockByIngredientId, potionsById, stockByPotionId, ownerMissing);
                    ApplyRequirements(profit, ingRequirements);
                    continue;
                }

                var potion = _potions.FirstOrDefault(p => p.Id == profit.PotionId);
                if (potion == null) continue;

                int potionMissing = missingProduction.TryGetValue($"P:{potion.Id}", out var t2) ? t2 : 0;
                var requirements = BuildResourceRequirements(potion.Recipe, _ingredientsDict, stockByIngredientId, potionsById, stockByPotionId, potionMissing);
                ApplyRequirements(profit, requirements);
            }

            foreach (var stockItem in StockItems)
            {
                stockItem.TotalShortfall = missingProduction.TryGetValue($"I:{stockItem.IngredientId}", out var s) ? s : 0;
            }

            // Le nombre de commandes terminables dépend du stock : mise à jour en direct.
            OnPropertyChanged(nameof(OrdersButtonText));

            // Les stocks affichés dans le détail du panier dépendent aussi du stock.
            RefreshBasketPrices();
        }

        // N'assigne que si le détail a réellement changé : évite de reconstruire le texte formaté
        // et de rafraîchir les bindings de chaque produit à chaque +/- sur un stock sans rapport.
        private static void ApplyRequirements(PotionProfitViewModel profit, List<ResourceRequirement> requirements)
        {
            var current = profit.ResourceRequirements;
            bool same = current.Count == requirements.Count
                && current.Zip(requirements).All(p =>
                    p.First.Name == p.Second.Name
                    && p.First.Owned == p.Second.Owned
                    && p.First.NeededPerUnit == p.Second.NeededPerUnit
                    && p.First.AggregateShortfall == p.Second.AggregateShortfall);
            if (same) return;

            profit.MaxCraftable = ComputeMaxCraftable(requirements);
            profit.ResourceRequirements = requirements;
        }

        /// <summary>
        /// Recalcule la liste des produits (potions, et autres types de produits à terme) avec
        /// coût, quantité fabricable, marge et catégorie. Si businessData est fourni, les prix de
        /// revente et catégories sont chargés depuis ce fichier (premier chargement). Sinon, les
        /// valeurs déjà saisies dans PotionProfits sont conservées.
        /// </summary>
        private void RecomputePotionProfits(BusinessData? businessData)
        {
            Dictionary<int, PotionResalePrice> resaleDataByPotionId;
            Dictionary<int, IngredientStock> productResaleDataByIngredientId;
            if (businessData != null)
            {
                resaleDataByPotionId = businessData.PotionResalePrices.ToDictionary(p => p.PotionId);
                productResaleDataByIngredientId = businessData.IngredientStocks.ToDictionary(s => s.IngredientId);
            }
            else
            {
                resaleDataByPotionId = PotionProfits
                    .Where(p => !p.IngredientId.HasValue)
                    .ToDictionary(
                        p => p.PotionId,
                        p => new PotionResalePrice(p.PotionId, p.ResalePrice, PersistedCategoryId(p.SelectedCategory), p.QuantityOwned));
                productResaleDataByIngredientId = PotionProfits
                    .Where(p => p.IngredientId.HasValue)
                    .ToDictionary(
                        p => p.IngredientId!.Value,
                        p => new IngredientStock(p.IngredientId!.Value, p.QuantityOwned) { ResalePrice = p.ResalePrice, ProductRecipe = p.ProductRecipe });
            }

            foreach (var item in PotionProfits)
            {
                item.CategoryChanged -= OnProductItemChanged;
                item.QuantityChanged -= OnProductItemChanged;
                item.ResalePriceChanged -= OnProductItemChanged;
                item.UnitsProduced -= OnProductUnitsProduced;
            }

            var stockByIngredientId = StockItems.ToDictionary(s => s.IngredientId, s => s.QuantityOwned);
            var potionsById = _potions.ToDictionary(p => p.Id);
            var stockByPotionId = resaleDataByPotionId.ToDictionary(kv => kv.Key, kv => kv.Value.QuantityOwned);
            // Seules les ressources encore vendues comme produit gardent leur recette : une ancienne
            // recette restée sur une ressource redevenue simple ne doit pas compter (comme dans
            // RefreshCosts).
            var productRecipeByIngredientId = productResaleDataByIngredientId
                .Where(kv => _ingredientsDict.TryGetValue(kv.Key, out var ing) && ing.Type.IsSellableAsProduct())
                .ToDictionary(kv => kv.Key, kv => kv.Value.ProductRecipe);
            // businessData.Orders (pas encore _orders : ce champ n'est assigné qu'après cet appel
            // lors du chargement initial) fait foi quand fourni, sinon _orders déjà en mémoire.
            var (orderDemandByPotionId, orderDemandByIngredientId) = ComputePendingOrderDemand(businessData?.Orders ?? _orders);
            var missingProduction = ComputeMissingProduction(_potions, productRecipeByIngredientId, _ingredientsDict, stockByIngredientId, stockByPotionId, orderDemandByPotionId, orderDemandByIngredientId);

            // Catégorie "Potion" par défaut si elle existe encore (aide au premier remplissage,
            // puisqu'à ce jour tous les produits gérés sont des potions)
            int? defaultProductCategoryId = Categories.FirstOrDefault(c =>
                string.Equals(c.Name, "Potion", StringComparison.OrdinalIgnoreCase))?.Id;

            var newProfits = new List<PotionProfitViewModel>();

            foreach (var potion in _potions)
            {
                int potionMissing = missingProduction.TryGetValue($"P:{potion.Id}", out var t) ? t : 0;
                var requirements = BuildResourceRequirements(potion.Recipe, _ingredientsDict, stockByIngredientId, potionsById, stockByPotionId, potionMissing);
                int maxCraftable = ComputeMaxCraftable(requirements);

                bool hasExistingEntry = resaleDataByPotionId.TryGetValue(potion.Id, out var existingResale);

                var vm = new PotionProfitViewModel
                {
                    PotionId = potion.Id,
                    Name = potion.Name ?? "",
                    MarketPriceMin = potion.PriceMin,
                    MarketPriceMax = potion.PriceMax,
                    MaxCraftable = maxCraftable,
                    ResourceRequirements = requirements,
                    AvailableCategories = CategoryPickerOptions,
                    ResalePrice = hasExistingEntry ? existingResale!.ResalePrice : 0,
                    SelectedCategory = ResolveCategory(hasExistingEntry ? existingResale!.CategoryId : defaultProductCategoryId),
                    QuantityOwned = hasExistingEntry ? existingResale!.QuantityOwned : 0
                };
                vm.CategoryChanged += OnProductItemChanged;
                vm.QuantityChanged += OnProductItemChanged;
                vm.ResalePriceChanged += OnProductItemChanged;
                vm.UnitsProduced += OnProductUnitsProduced;

                newProfits.Add(vm);
            }

            // Ressources vendables directement comme produit (Type resourceAndProduct/
            // ingredientAndResourceAndProduct) : Possédé partagé avec l'instance
            // StockItemViewModel de l'onglet Ressources via LinkedStock (une seule quantité
            // réelle, jamais dupliquée). ProductRecipe (optionnelle, éditée depuis l'écran
            // Ressource) définit ce dont cette ressource-produit a besoin pour être "fabriquée" :
            // vide = ressource brute (coût = son propre Price, Fabricable illimité), sinon coût
            // et Fabricable sont calculés exactement comme pour un Potion.
            foreach (var ingredient in _ingredientsDict.Values.Where(i => i.Type.IsSellableAsProduct()))
            {
                var linkedStock = StockItems.FirstOrDefault(s => s.IngredientId == ingredient.Id);
                if (linkedStock == null) continue;

                bool hasExistingEntry = productResaleDataByIngredientId.TryGetValue(ingredient.Id, out var existingProductResale);
                var productRecipe = hasExistingEntry ? existingProductResale!.ProductRecipe : new List<RecipeIngredient>();

                int ingredientMissing = missingProduction.TryGetValue($"I:{ingredient.Id}", out var it) ? it : 0;
                var requirements = BuildResourceRequirements(productRecipe, _ingredientsDict, stockByIngredientId, potionsById, stockByPotionId, ingredientMissing);
                int maxCraftable = ComputeMaxCraftable(requirements);

                var vm = new PotionProfitViewModel
                {
                    IngredientId = ingredient.Id,
                    LinkedStock = linkedStock,
                    ProductRecipe = productRecipe,
                    Name = ingredient.Name ?? "",
                    MarketPriceMin = ingredient.PriceMin,
                    MarketPriceMax = ingredient.PriceMax,
                    MaxCraftable = maxCraftable,
                    ResourceRequirements = requirements,
                    AvailableCategories = CategoryPickerOptions,
                    ResalePrice = hasExistingEntry ? existingProductResale!.ResalePrice : 0
                    // Pas de SelectedCategory ici : le regroupement côté Produits utilise
                    // EffectiveCategoryIds, qui reprend directement les catégories de la
                    // ressource (LinkedStock) - une seule catégorisation à faire, côté Ressources.
                };
                vm.CategoryChanged += OnProductItemChanged;
                vm.QuantityChanged += OnProductItemChanged;
                vm.ResalePriceChanged += OnProductItemChanged;
                vm.UnitsProduced += OnProductUnitsProduced;

                newProfits.Add(vm);
            }

            // Coûts calculés une fois toutes les lignes créées : ils dépendent des prix de revente.
            var priced = ResalePricing.Apply(_ingredientsDict, productResaleDataByIngredientId.ToDictionary(kv => kv.Key, kv => kv.Value.ResalePrice));
            foreach (var profit in newProfits)
            {
                var (cost, min, max) = ComputeUnitCosts(profit, priced, potionsById, productRecipeByIngredientId);
                profit.SetCosts(cost, min, max);
            }

            // La meilleure marge en tête de liste (indépendant du tri d'affichage choisi)
            var byMargin = newProfits.OrderByDescending(p => p.MarginPerUnit).ToList();
            if (byMargin.Count > 0 && byMargin[0].MarginPerUnit > 0)
            {
                byMargin[0].IsBestMargin = true;
            }

            PotionProfits.Clear();
            foreach (var p in newProfits) PotionProfits.Add(p);

            foreach (var stockItem in StockItems)
            {
                stockItem.TotalShortfall = missingProduction.TryGetValue($"I:{stockItem.IngredientId}", out var s) ? s : 0;
            }
        }

        /// <summary>
        /// Applique le filtre de catégorie (produits), la recherche texte (ressources + produits)
        /// et le tri choisi par l'utilisateur, puis reconstruit les accordéons groupés par
        /// catégorie ("Non catégorisé" en dernier), en conservant l'état plié/déplié.
        /// </summary>
        private void ApplyFilters()
        {
            int? filterId = SelectedFilter?.CategoryId;
            string search = SearchText?.Trim() ?? "";

            IEnumerable<StockItemViewModel> stock = StockItems
                .Where(i => string.IsNullOrEmpty(search) || i.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
            if (SelectedStockSort != null) stock = SelectedStockSort.Apply(stock);
            var stockList = stock.ToList();

            // Manque propre à chaque commande en cours (calculé comme si elle était seule), pour
            // les accordéons "commande" affichés au-dessus des catégories.
            var perOrderMissing = ComputePerOrderMissing();

            var newStockGroups = new List<StockCategoryGroupViewModel>();
            foreach (var (order, missing) in perOrderMissing)
            {
                var entries = stockList
                    .Select(i => new OrderStockEntryViewModel(i, missing.GetValueOrDefault($"I:{i.IngredientId}")))
                    .Where(e => e.Shortfall > 0)
                    .OrderByDescending(e => e.Shortfall)
                    .ToList();
                if (entries.Any())
                {
                    string name = OrderGroupName(order);
                    newStockGroups.Add(new StockCategoryGroupViewModel(
                        name, entries, GetExpanded(_stockGroupExpanded, name, defaultExpanded: order.Id == BasketPseudoOrderId), isOrderGroup: true));
                }
            }
            foreach (var category in Categories.OrderBy(c => c.Name))
            {
                var itemsInCategory = stockList.Where(i => i.SelectedCategoryIds.Contains(category.Id)).ToList();
                if (itemsInCategory.Any())
                {
                    newStockGroups.Add(new StockCategoryGroupViewModel(
                        category.Name, itemsInCategory, GetExpanded(_stockGroupExpanded, category.Name, defaultExpanded: !newStockGroups.Any(g => !g.IsOrderGroup))));
                }
            }
            var uncategorizedStock = stockList.Where(i => !i.SelectedCategoryIds.Any()).ToList();
            if (uncategorizedStock.Any())
            {
                newStockGroups.Add(new StockCategoryGroupViewModel(
                    UncategorizedGroupName, uncategorizedStock, GetExpanded(_stockGroupExpanded, UncategorizedGroupName, defaultExpanded: !newStockGroups.Any(g => !g.IsOrderGroup))));
            }

            SyncGroups(StockGroups, newStockGroups, g => g.Signature);

            IEnumerable<PotionProfitViewModel> products = PotionProfits
                .Where(p => filterId == null || p.EffectiveCategoryIds.Contains(filterId.Value))
                .Where(p => string.IsNullOrEmpty(search) || p.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
            if (SelectedProductSort != null) products = SelectedProductSort.Apply(products);
            var productsList = products.ToList();

            var newProductGroups = new List<ProductCategoryGroupViewModel>();
            foreach (var (order, missing) in perOrderMissing)
            {
                var entries = productsList
                    .Select(p => new OrderProductEntryViewModel(
                        p,
                        missing.GetValueOrDefault(p.IngredientId.HasValue ? $"I:{p.IngredientId.Value}" : $"P:{p.PotionId}")))
                    .Where(e => e.Shortfall > 0)
                    .OrderByDescending(e => e.Shortfall)
                    .ToList();
                if (entries.Any())
                {
                    string name = OrderGroupName(order);
                    newProductGroups.Add(new ProductCategoryGroupViewModel(
                        name, entries, GetExpanded(_productGroupExpanded, name, defaultExpanded: order.Id == BasketPseudoOrderId), isOrderGroup: true));
                }
            }
            foreach (var category in Categories.OrderBy(c => c.Name))
            {
                var itemsInCategory = productsList.Where(p => p.EffectiveCategoryIds.Contains(category.Id)).ToList();
                if (itemsInCategory.Any())
                {
                    newProductGroups.Add(new ProductCategoryGroupViewModel(
                        category.Name, itemsInCategory, GetExpanded(_productGroupExpanded, category.Name, defaultExpanded: !newProductGroups.Any(g => !g.IsOrderGroup))));
                }
            }
            var uncategorizedProducts = productsList
                .Where(p => !p.EffectiveCategoryIds.Any())
                .ToList();
            if (uncategorizedProducts.Any())
            {
                newProductGroups.Add(new ProductCategoryGroupViewModel(
                    UncategorizedGroupName, uncategorizedProducts, GetExpanded(_productGroupExpanded, UncategorizedGroupName, defaultExpanded: !newProductGroups.Any(g => !g.IsOrderGroup))));
            }

            SyncGroups(ProductGroups, newProductGroups, g => g.Signature);
        }

        // Met à jour la collection affichée en ne remplaçant que les groupes dont le contenu a
        // réellement changé (même signature = on garde l'instance déjà à l'écran) : un +/- ne
        // reconstruit plus toute la liste, d'où une UI plus fluide et un focus conservé.
        private static void SyncGroups<T>(ObservableCollection<T> shown, List<T> fresh, Func<T, string> signature)
        {
            for (int i = 0; i < fresh.Count; i++)
            {
                if (i < shown.Count)
                {
                    if (signature(shown[i]) != signature(fresh[i])) shown[i] = fresh[i];
                }
                else
                {
                    shown.Add(fresh[i]);
                }
            }
            while (shown.Count > fresh.Count) shown.RemoveAt(shown.Count - 1);
        }

        private static bool GetExpanded(Dictionary<string, bool> state, string groupName, bool defaultExpanded = true)
            => state.TryGetValue(groupName, out var expanded) ? expanded : defaultExpanded;

        private const int BasketPseudoOrderId = 0;

        private static string OrderGroupName(Order order)
            => order.Id == BasketPseudoOrderId
                ? "🛒 Panier"
                : $"📋 {order.CustomerName} (#{order.Id}) — {order.Deadline:dd/MM}"
                    + (OrderRules.IsOverdue(order.Deadline, order.IsCompleted, DateTime.Today) ? " ⚠ en retard" : "");

        // Pour chaque commande en cours (par date de livraison), les manques en produits et
        // ressources de TOUTE la chaîne de production, calculés pour cette commande seule.
        private List<(Order Order, Dictionary<string, int> Missing)> ComputePerOrderMissing()
        {
            var stockByIngredientId = StockItems.ToDictionary(s => s.IngredientId, s => s.QuantityOwned);
            var stockByPotionId = PotionProfits.Where(p => !p.IngredientId.HasValue).ToDictionary(p => p.PotionId, p => p.QuantityOwned);
            var productRecipeByIngredientId = PotionProfits
                .Where(p => p.IngredientId.HasValue)
                .ToDictionary(p => p.IngredientId!.Value, p => p.ProductRecipe);

            var orders = _orders
                .Where(o => !o.IsCompleted)
                .OrderBy(o => o.Deadline)
                .ToList();

            // Le panier est traité comme une commande fictive (Id 0), placée en tête.
            if (!BasketIsEmpty)
            {
                orders.Insert(0, new Order
                {
                    Id = BasketPseudoOrderId,
                    CustomerName = "Panier",
                    Items = _basketItems,
                    ResourceItems = _basketResourceItems
                });
            }

            return orders
                .Select(o =>
                {
                    var (byPotion, byIngredient) = ComputePendingOrderDemand(new List<Order> { o });
                    var missing = ComputeMissingProduction(_potions, productRecipeByIngredientId, _ingredientsDict, stockByIngredientId, stockByPotionId, byPotion, byIngredient);
                    return (o, missing);
                })
                .ToList();
        }

        // Perte du focus (ou touche Entrée) d'un champ à saisie différée : applique tout de
        // suite la valeur tapée.
        private void OnDelayedEntryUnfocused(object? sender, FocusEventArgs e) => CommitEntry(sender);

        private void OnDelayedEntryCompleted(object? sender, EventArgs e) => CommitEntry(sender);

        private static void CommitEntry(object? sender)
        {
            if (sender is Entry entry && entry.BindingContext is IPendingEdit pending)
            {
                pending.CommitPendingEdit();
            }
        }

        private async void OnIncrementStockClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: StockItemViewModel item }) return;
            if (await this.AskQuantityAsync(item.Name, adding: true) is int quantity)
            {
                OnStockUnitsProduced(item, quantity);
                item.QuantityOwned += quantity;
            }
        }

        private async void OnDecrementStockClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: StockItemViewModel item } || item.QuantityOwned <= 0) return;
            if (await this.AskQuantityAsync(item.Name, adding: false) is int quantity)
                item.QuantityOwned = Math.Max(item.QuantityOwned - quantity, 0);
        }

        private async void OnIncrementProductClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: PotionProfitViewModel item }) return;
            if (await this.AskQuantityAsync(item.Name, adding: true) is int quantity)
            {
                OnProductUnitsProduced(item, quantity);
                item.QuantityOwned += quantity;
            }
        }

        // Déduction automatique des ressources à l'ajout d'un produit (bouton + ou saisie d'une
        // quantité supérieure). Option mémorisée, activée par défaut.
        private bool _autoDeductResources = Preferences.Get("AutoDeductResources", true);
        public bool AutoDeductResources
        {
            get => _autoDeductResources;
            set
            {
                if (_autoDeductResources == value) return;
                _autoDeductResources = value;
                Preferences.Set("AutoDeductResources", value);
                OnPropertyChanged();
            }
        }

        // "delta" unités du produit viennent d'être ajoutées à son stock : retire de l'inventaire
        // les composants de sa recette (ressources et produits intermédiaires), mais UNIQUEMENT si
        // tout est disponible en quantité suffisante. Sinon rien n'est déduit (le produit est
        // quand même ajouté par l'appelant) : on ne descend jamais un stock en négatif ni à moitié.
        private void OnProductUnitsProduced(object? sender, int delta)
        {
            if (sender is not PotionProfitViewModel product) return;

            var recipe = product.IngredientId.HasValue
                ? product.ProductRecipe
                : _potions.FirstOrDefault(p => p.Id == product.PotionId)?.Recipe;
            DeductRecipeComponents(recipe, delta);
        }

        // Même règle quand l'ajout se fait depuis la liste Ressources sur une ressource vendue
        // comme produit AVEC recette (le stock est partagé : fabriquer ou "récolter" revient au
        // même compteur). Une ressource sans recette (brute) ne déduit rien.
        private void OnStockUnitsProduced(object? sender, int delta)
        {
            if (sender is not StockItemViewModel stock) return;

            var recipe = PotionProfits.FirstOrDefault(p => p.IngredientId == stock.IngredientId)?.ProductRecipe;
            DeductRecipeComponents(recipe, delta);
        }

        private void DeductRecipeComponents(List<RecipeIngredient>? recipe, int delta)
        {
            if (!_autoDeductResources || delta <= 0 || recipe == null) return;

            // Étape 1 : résoudre chaque composant et vérifier le stock disponible.
            var deductions = new List<(Action<int> Remove, int Needed)>();
            foreach (var (potionId, ingredientId, needed) in RecipeNeeds.Total(recipe, delta))
            {
                int owned;
                Action<int> remove;
                if (potionId.HasValue)
                {
                    var sub = PotionProfits.FirstOrDefault(p => !p.IngredientId.HasValue && p.PotionId == potionId.Value);
                    if (sub == null) continue;
                    owned = sub.QuantityOwned;
                    remove = n => sub.QuantityOwned -= n;
                }
                else if (_ingredientsDict.TryGetValue(ingredientId, out var ing) && ing.Type.IsStockable())
                {
                    var stock = StockItems.FirstOrDefault(s => s.IngredientId == ing.Id);
                    if (stock == null) continue;
                    owned = stock.QuantityOwned;
                    remove = n => stock.QuantityOwned -= n;
                }
                else continue;

                if (owned < needed) return; // compte pas bon : on ne déduit rien
                deductions.Add((remove, (int)needed));
            }

            // Étape 2 : tout est disponible, on déduit.
            foreach (var (remove, needed) in deductions) remove(needed);
        }

        private async void OnDecrementProductClicked(object sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: PotionProfitViewModel item } || item.QuantityOwned <= 0) return;
            if (await this.AskQuantityAsync(item.Name, adding: false) is int quantity)
                item.QuantityOwned = Math.Max(item.QuantityOwned - quantity, 0);
        }

        // Les en-têtes de groupe portent un bouton transparent posé sur leur titre, pour être
        // utilisables au clavier et au lecteur d'écran. Il ne remplace pas le Label : un Button
        // en racine d'un item template de CollectionView ne se rend pas sur WinUI. Le bouton
        // hérite du BindingContext de son parent, donc pas besoin de CommandParameter.
        private void OnToggleStockGroupClicked(object? sender, EventArgs e)
        {
            if (sender is BindableObject bindable && bindable.BindingContext is StockCategoryGroupViewModel group)
            {
                group.IsExpanded = !group.IsExpanded;
                _stockGroupExpanded[group.CategoryName] = group.IsExpanded;
            }
        }

        private void OnToggleProductGroupClicked(object? sender, EventArgs e)
        {
            if (sender is BindableObject bindable && bindable.BindingContext is ProductCategoryGroupViewModel group)
            {
                group.IsExpanded = !group.IsExpanded;
                _productGroupExpanded[group.CategoryName] = group.IsExpanded;
            }
        }

        private async void OnAddCategoryClicked(object sender, EventArgs e)
        {
            string? name = await DisplayPromptAsync(
                "Nouvelle catégorie",
                "Nom de la catégorie (ex: Potion, Auberge, Forge...)");

            if (string.IsNullOrWhiteSpace(name)) return;

            int newId = Categories.Any() ? Categories.Max(c => c.Id) + 1 : 1;
            Categories.Add(new BusinessCategory(newId, name.Trim()));
            RebuildCategoryOptions();

            // Action ponctuelle (pas un clic répété) : annule toute sauvegarde différée en
            // attente pour éviter deux écritures concurrentes, puis sauvegarde immédiatement.
            _pendingUpdateCts?.Cancel();
            AutosaveBusinessData();
        }

        private async void OnDeleteCategoryClicked(object sender, EventArgs e)
        {
            if (!Categories.Any())
            {
                await DisplayAlert("Information", "Aucune catégorie à supprimer.", "OK");
                return;
            }

            string[] names = Categories.Select(c => c.Name).ToArray();
            string choice = await DisplayActionSheet("Supprimer quelle catégorie ?", "Annuler", null, names);

            if (string.IsNullOrEmpty(choice) || choice == "Annuler") return;

            var category = Categories.FirstOrDefault(c => c.Name == choice);
            if (category == null) return;

            bool confirm = await DisplayAlert(
                "Confirmation",
                $"Supprimer la catégorie '{category.Name}' ? Les éléments assignés deviendront non catégorisés.",
                "Supprimer",
                "Annuler");

            if (!confirm) return;

            Categories.Remove(category);

            foreach (var item in PotionProfits.Where(i => i.SelectedCategory?.Id == category.Id))
            {
                item.SelectedCategory = _uncategorizedOption;
            }

            foreach (var item in StockItems)
            {
                item.RemoveCategory(category.Id);
            }

            int? previousFilterId = SelectedFilter?.CategoryId;
            RebuildCategoryOptions();
            SelectedFilter = FilterOptions.FirstOrDefault(f => f.CategoryId == previousFilterId) ?? FilterOptions.First();

            // Annule toute sauvegarde différée en attente (déclenchée par les changements de
            // catégorie ci-dessus) pour éviter deux écritures concurrentes, puis sauvegarde
            // immédiatement avec l'état à jour.
            _pendingUpdateCts?.Cancel();
            AutosaveBusinessData();
        }

        private async void OnManageResourcesClicked(object sender, EventArgs e)
        {
            // Écran dédié à l'ajout/modification/suppression, distinct de l'éditeur
            // d'ingrédients de recette de potion.
            await Shell.Current.GoToAsync("ResourcesManager");
        }

        private async void OnManageProductsClicked(object sender, EventArgs e)
        {
            // Écran dédié à l'ajout/modification/suppression, distinct du Créateur de Potions.
            await Shell.Current.GoToAsync("ProductsManager");
        }

        private async void OnManageOrdersClicked(object sender, EventArgs e)
        {
            await Shell.Current.GoToAsync("OrdersManager");
        }

        private async void OnResetTreasuryClicked(object sender, EventArgs e)
        {
            int completedCount = _orders.Count(o => o.IsCompleted);
            string extra = completedCount > 0
                ? $"\n\n{completedCount} commande(s) terminée(s) seront aussi supprimée(s) (les commandes en cours restent)."
                : "";

            bool confirm = await DisplayAlert(
                "Confirmation",
                $"Remettre la cagnotte à 0 ? Elle contient actuellement {GallyonsFormat.Amount(_treasury)}.{extra}",
                "Réinitialiser",
                "Annuler");

            if (!confirm) return;

            _treasury = 0;
            OnPropertyChanged(nameof(TreasuryDisplay));

            // Le reset de la cagnotte "clôture" aussi l'historique des commandes livrées :
            // seules les commandes déjà terminées sont supprimées, les commandes en cours
            // restent intactes.
            _orders.RemoveAll(o => o.IsCompleted);
            OnPropertyChanged(nameof(OrdersButtonText));

            _pendingUpdateCts?.Cancel();
            AutosaveBusinessData();
        }

        private BusinessData BuildBusinessData()
        {
            // Prix de revente / catégorie "produit" des ressources vendables directement : portés
            // par PotionProfitViewModel mais persistés sur l'IngredientStock correspondant (la
            // quantité, elle, vient déjà de StockItems ci-dessous - un seul compteur, jamais dupliqué).
            var productResaleByIngredientId = PotionProfits
                .Where(p => p.IngredientId.HasValue)
                .ToDictionary(p => p.IngredientId!.Value);

            return new BusinessData
            {
                Categories = Categories.ToList(),
                IngredientStocks = StockItems
                    .Select(s =>
                    {
                        var stock = new IngredientStock(s.IngredientId, s.QuantityOwned, s.SelectedCategoryIds);
                        if (productResaleByIngredientId.TryGetValue(s.IngredientId, out var productVm))
                        {
                            stock.ResalePrice = productVm.ResalePrice;
                            stock.ProductRecipe = productVm.ProductRecipe;
                        }
                        return stock;
                    })
                    .ToList(),
                PotionResalePrices = PotionProfits
                    .Where(p => !p.IngredientId.HasValue)
                    .Select(p => new PotionResalePrice(p.PotionId, p.ResalePrice, PersistedCategoryId(p.SelectedCategory), p.QuantityOwned))
                    .ToList(),
                Orders = _orders,
                BasketItems = _basketItems,
                BasketResourceItems = _basketResourceItems,
                Treasury = _treasury,
                HarvestSequence = _harvestSequence
            };
        }

        private async Task PersistBusinessDataAsync()
        {
            string businessPath = Path.Combine(FileSystem.AppDataDirectory, BusinessAssetPath);
            await SevenwandsTools.SaveBusinessDataToJson(businessPath, BuildBusinessData());
            System.Diagnostics.Debug.WriteLine($"💾 Business auto-sauvegardé: {businessPath}");
        }

        // Sauvegarde silencieuse déclenchée à chaque modification (stock, prix de revente,
        // quantité possédée, catégories...) afin de ne plus dépendre du bouton "Enregistrer"
        // et d'éviter de perdre la saisie si la fenêtre se ferme.
        private async void AutosaveBusinessData()
        {
            try
            {
                await PersistBusinessDataAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Autosave error: {ex.Message}");
            }
        }

    }

    // Option affichée dans le picker de filtre en haut de la colonne produits ("Toutes" + catégories)
    public class CategoryFilterOption
    {
        public int? CategoryId { get; set; }
        public string Name { get; set; } = "";
        public bool IsSystem { get; set; }
    }

    // Option de tri générique réutilisable pour n'importe quelle liste de la page
    public class SortOption<T>
    {
        public string Label { get; }
        public Func<IEnumerable<T>, IEnumerable<T>> Apply { get; }

        public SortOption(string label, Func<IEnumerable<T>, IEnumerable<T>> apply)
        {
            Label = label;
            Apply = apply;
        }

        public override string ToString() => Label;
    }

    // Section pliable/dépliable regroupant les ressources d'une catégorie (accordéon).
    // Remarque : deux classes non génériques distinctes (plutôt qu'une seule
    // CategoryGroupViewModel<T>) car .NET MAUI CollectionView ne parvient pas à rendre les
    // éléments d'une ObservableCollection dont le type est une classe générique (constaté :
    // aucun item ne s'affiche, même un Label statique, alors que les données sont bien
    // présentes) — un ObservableCollection<string> de test rendait correctement dans le même
    // emplacement, isolant le problème au type générique lui-même.
    // Performance : les éléments d'un groupe ne sont instanciés à l'écran (Items/OrderEntries,
    // liés au BindableLayout) que lorsque le groupe est déplié - un BindableLayout crée sinon
    // toutes ses lignes (champs, boutons...) même quand son conteneur est masqué. Les listes
    // complètes restent en mémoire (_all*) pour le compteur de l'en-tête. Signature décrit le
    // contenu du groupe pour que ApplyFilters ne remplace que les groupes réellement modifiés.
    public class StockCategoryGroupViewModel : BindableObject
    {
        private readonly List<StockItemViewModel> _allItems = new();
        private readonly List<OrderStockEntryViewModel> _allOrderEntries = new();

        public string CategoryName { get; }
        public bool IsOrderGroup { get; }
        public ObservableCollection<StockItemViewModel> Items { get; } = new();
        public ObservableCollection<OrderStockEntryViewModel> OrderEntries { get; } = new();

        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded != value)
                {
                    _isExpanded = value;
                    PopulateShownItems();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HeaderText));
                    OnPropertyChanged(nameof(HeaderName));
                    OnPropertyChanged(nameof(ExpansionState));
                    OnPropertyChanged(nameof(ShowItems));
                    OnPropertyChanged(nameof(ShowOrderEntries));
                }
            }
        }

        public bool ShowItems => IsExpanded && !IsOrderGroup;
        public bool ShowOrderEntries => IsExpanded && IsOrderGroup;

        public string HeaderText => $"{(IsExpanded ? "▼" : "▶")} {CategoryName} ({(IsOrderGroup ? _allOrderEntries.Count : _allItems.Count)})";
        public string HeaderName => DisplayText.AccessibleName(HeaderText);
        public string ExpansionState => IsExpanded ? "Déplié" : "Replié";

        public string Signature => $"{CategoryName}|{IsExpanded}|" + (IsOrderGroup
            ? string.Join(",", _allOrderEntries.Select(e => $"{RuntimeHelpers.GetHashCode(e.Item)}:{e.Shortfall}"))
            : string.Join(",", _allItems.Select(i => RuntimeHelpers.GetHashCode(i))));

        public StockCategoryGroupViewModel(string categoryName, IEnumerable<StockItemViewModel> items, bool isExpanded)
        {
            CategoryName = categoryName;
            _allItems.AddRange(items);
            _isExpanded = isExpanded;
            PopulateShownItems();
        }

        public StockCategoryGroupViewModel(string orderGroupName, IEnumerable<OrderStockEntryViewModel> entries, bool isExpanded, bool isOrderGroup)
        {
            CategoryName = orderGroupName;
            IsOrderGroup = isOrderGroup;
            _allOrderEntries.AddRange(entries);
            _isExpanded = isExpanded;
            PopulateShownItems();
        }

        private void PopulateShownItems()
        {
            Items.Clear();
            OrderEntries.Clear();
            if (!_isExpanded) return;
            foreach (var item in _allItems) Items.Add(item);
            foreach (var entry in _allOrderEntries) OrderEntries.Add(entry);
        }
    }

    public class ProductCategoryGroupViewModel : BindableObject
    {
        private readonly List<PotionProfitViewModel> _allItems = new();
        private readonly List<OrderProductEntryViewModel> _allOrderEntries = new();

        public string CategoryName { get; }
        public bool IsOrderGroup { get; }
        public ObservableCollection<PotionProfitViewModel> Items { get; } = new();
        public ObservableCollection<OrderProductEntryViewModel> OrderEntries { get; } = new();

        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded != value)
                {
                    _isExpanded = value;
                    PopulateShownItems();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HeaderText));
                    OnPropertyChanged(nameof(HeaderName));
                    OnPropertyChanged(nameof(ExpansionState));
                    OnPropertyChanged(nameof(ShowItems));
                    OnPropertyChanged(nameof(ShowOrderEntries));
                }
            }
        }

        public bool ShowItems => IsExpanded && !IsOrderGroup;
        public bool ShowOrderEntries => IsExpanded && IsOrderGroup;

        public string HeaderText => $"{(IsExpanded ? "▼" : "▶")} {CategoryName} ({(IsOrderGroup ? _allOrderEntries.Count : _allItems.Count)})";
        public string HeaderName => DisplayText.AccessibleName(HeaderText);
        public string ExpansionState => IsExpanded ? "Déplié" : "Replié";

        public string Signature => $"{CategoryName}|{IsExpanded}|" + (IsOrderGroup
            ? string.Join(",", _allOrderEntries.Select(e => $"{RuntimeHelpers.GetHashCode(e.Item)}:{e.Shortfall}"))
            : string.Join(",", _allItems.Select(i => RuntimeHelpers.GetHashCode(i))));

        public ProductCategoryGroupViewModel(string categoryName, IEnumerable<PotionProfitViewModel> items, bool isExpanded)
        {
            CategoryName = categoryName;
            _allItems.AddRange(items);
            _isExpanded = isExpanded;
            PopulateShownItems();
        }

        public ProductCategoryGroupViewModel(string orderGroupName, IEnumerable<OrderProductEntryViewModel> entries, bool isExpanded, bool isOrderGroup)
        {
            CategoryName = orderGroupName;
            IsOrderGroup = isOrderGroup;
            _allOrderEntries.AddRange(entries);
            _isExpanded = isExpanded;
            PopulateShownItems();
        }

        private void PopulateShownItems()
        {
            Items.Clear();
            OrderEntries.Clear();
            if (!_isExpanded) return;
            foreach (var item in _allItems) Items.Add(item);
            foreach (var entry in _allOrderEntries) OrderEntries.Add(entry);
        }
    }

    // Une ligne d'un accordéon "commande" côté Ressources : la même instance StockItemViewModel
    // que dans les accordéons par catégorie (Possédé +/- reste synchronisé), plus le manque
    // propre à CETTE commande (calculé comme si elle était seule).
    public class OrderStockEntryViewModel : IPendingEdit
    {
        public StockItemViewModel Item { get; }
        public int Shortfall { get; }
        public string ShortfallDisplay => $"⚠ Besoin: {GallyonsFormat.Format0(Shortfall)}";

        public OrderStockEntryViewModel(StockItemViewModel item, int shortfall)
        {
            Item = item;
            Shortfall = shortfall;
        }

        public void CommitPendingEdit() => Item.CommitPendingEdit();
    }

    public class OrderProductEntryViewModel : IPendingEdit
    {
        public PotionProfitViewModel Item { get; }
        public int Shortfall { get; }
        public string ShortfallDisplay => $"⚠ Besoin: {GallyonsFormat.Format0(Shortfall)}";

        public OrderProductEntryViewModel(PotionProfitViewModel item, int shortfall)
        {
            Item = item;
            Shortfall = shortfall;
        }

        public void CommitPendingEdit() => Item.CommitPendingEdit();
    }

    // Saisie différée d'un champ texte : pendant la frappe, le brouillon (Draft) est conservé tel
    // quel (aucune notification, donc le champ n'est ni reformaté ni reconstruit) ; la valeur
    // n'est appliquée qu'après un délai sans frappe (ou immédiatement via Commit, à la perte du
    // focus). Évite que la mise à jour se déclenche en plein milieu d'un long nombre.
    public sealed class DelayedTextCommit
    {
        private const int DefaultDelayMs = 1200;
        private CancellationTokenSource? _cts;

        public string? Draft { get; private set; }

        public void Edit(string? text, Action<string> apply, Action refresh, int delayMs = DefaultDelayMs)
        {
            Draft = text ?? "";
            _cts?.Cancel();
            var cts = new CancellationTokenSource();
            _cts = cts;
            _ = CommitAfterDelayAsync(cts.Token, apply, refresh, delayMs);
        }

        private async Task CommitAfterDelayAsync(CancellationToken token, Action<string> apply, Action refresh, int delayMs)
        {
            try
            {
                await Task.Delay(delayMs, token);
            }
            catch (TaskCanceledException)
            {
                return;
            }

            if (token.IsCancellationRequested) return;
            MainThread.BeginInvokeOnMainThread(() => Commit(apply, refresh));
        }

        public void Commit(Action<string> apply, Action refresh)
        {
            _cts?.Cancel();
            if (Draft == null) return;

            string text = Draft;
            Draft = null;
            apply(text);
            refresh();
        }

        // Abandonne le brouillon en cours (la valeur a changé par un autre moyen, ex: bouton +/-).
        public void Discard()
        {
            _cts?.Cancel();
            Draft = null;
        }

        // Accepte "135 900", "135900", "12,5" ; vide = 0 ; texte invalide = false (valeur inchangée).
        public static bool TryParseNumber(string? text, out double value)
        {
            string cleaned = (text ?? "")
                .Replace(" ", "").Replace(" ", "").Replace(" ", "")
                .Replace(',', '.');
            if (cleaned.Length == 0)
            {
                value = 0;
                return true;
            }
            return double.TryParse(cleaned, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
        }
    }

    // Une ligne du panier (produit 🧪 ou ressource 📦) : modifie directement la ligne
    // sous-jacente (OrderItem/OrderResourceItem) persistée dans Business.json.
    public class BasketLineViewModel : BindableObject, IPendingEdit
    {
        public string Name { get; }
        public string KindLabel { get; }
        public OrderItem? PotionLine { get; }
        public OrderResourceItem? ResourceLine { get; }

        public event EventHandler? QuantityEdited;

        // Prix unitaire de revente, relu à chaque affichage pour suivre les modifications du
        // prix de revente faites dans les listes.
        private readonly Func<float> _unitPriceProvider;

        // Fiche produit correspondante (recette, stock, coût) : relue à chaque affichage car les
        // instances PotionProfits sont recréées/mises à jour au fil des modifications.
        private readonly Func<PotionProfitViewModel?> _profitProvider;

        // Dépliage du détail (comme une catégorie) : l'état est conservé dans un ensemble partagé
        // car les lignes sont recréées à chaque modification du panier.
        private readonly HashSet<string> _expandedKeys;
        private readonly string _key;
        private readonly Func<int, List<BasketComponentLine>> _componentsProvider;

        public bool IsExpanded => _expandedKeys.Contains(_key);
        public string DetailsHeader => IsExpanded ? "▼ Détails" : "▶ Détails";
        public string ExpansionState => IsExpanded ? "Déplié" : "Replié";
        public bool ShowDetails => IsExpanded && (HasComponents || HasMargin);
        public bool HasDetails => HasComponents || HasMargin;

        public void ToggleExpanded()
        {
            if (!_expandedKeys.Remove(_key)) _expandedKeys.Add(_key);
            OnPropertyChanged(nameof(IsExpanded));
            OnPropertyChanged(nameof(DetailsHeader));
            OnPropertyChanged(nameof(ExpansionState));
            OnPropertyChanged(nameof(ShowDetails));
        }

        public BasketLineViewModel(string name, string kindLabel, OrderItem? potionLine, OrderResourceItem? resourceLine, Func<float> unitPriceProvider, Func<PotionProfitViewModel?> profitProvider, Func<int, List<BasketComponentLine>> componentsProvider, string key, HashSet<string> expandedKeys)
        {
            _componentsProvider = componentsProvider;
            _key = key;
            _expandedKeys = expandedKeys;
            Name = name;
            KindLabel = kindLabel;
            PotionLine = potionLine;
            ResourceLine = resourceLine;
            _unitPriceProvider = unitPriceProvider;
            _profitProvider = profitProvider;
        }

        public float UnitPrice => _unitPriceProvider();
        public float LineTotal => UnitPrice * Quantity;
        public string PriceDisplay => $"{GallyonsFormat.Amount(UnitPrice)} × {Quantity} = {GallyonsFormat.Amount(LineTotal)}";

        // Composants de la recette pour la quantité du panier : "Nom : stock en stock / besoin
        // nécessaires", vert si le stock suffit, rouge sinon.
        public List<BasketComponentLine> Components
        {
            get => _componentsProvider(Quantity);
        }

        public bool HasComponents => Components.Count > 0;

        // Prix de revient estimé (prix des ressources/produits de la recette), sans marge.
        private float TotalCost => (_profitProvider()?.UnitCost ?? 0) * Quantity;
        private bool HasCost => _profitProvider() is { } p && (p.UnitCost > 0 || p.ResourceRequirements.Count > 0);

        public bool HasMargin => HasCost;

        public string CostText => GallyonsFormat.Amount(TotalCost);
        public string ResaleText => GallyonsFormat.Amount(LineTotal);

        public float Margin => LineTotal - TotalCost;
        public string MarginDisplay => GallyonsFormat.Signed(Margin);
        public Color MarginColor => Margin >= 0 ? Colors.LightGreen : AppColors.Danger;

        public void RefreshPrice()
        {
            OnPropertyChanged(nameof(UnitPrice));
            OnPropertyChanged(nameof(LineTotal));
            OnPropertyChanged(nameof(PriceDisplay));
            OnPropertyChanged(nameof(Components));
            OnPropertyChanged(nameof(HasComponents));
            OnPropertyChanged(nameof(HasMargin));
            OnPropertyChanged(nameof(HasDetails));
            OnPropertyChanged(nameof(ShowDetails));
            OnPropertyChanged(nameof(CostText));
            OnPropertyChanged(nameof(ResaleText));
            OnPropertyChanged(nameof(Margin));
            OnPropertyChanged(nameof(MarginDisplay));
            OnPropertyChanged(nameof(MarginColor));
        }

        public int Quantity
        {
            get => PotionLine?.Quantity ?? ResourceLine?.Quantity ?? 0;
            set
            {
                if (value == Quantity) return;
                if (PotionLine != null) PotionLine.Quantity = value;
                if (ResourceLine != null) ResourceLine.Quantity = value;
                _edit.Discard();
                OnPropertyChanged();
                OnPropertyChanged(nameof(QuantityText));
                RefreshPrice();
                QuantityEdited?.Invoke(this, EventArgs.Empty);
            }
        }

        private readonly DelayedTextCommit _edit = new();
        public string QuantityText
        {
            get => _edit.Draft ?? Quantity.ToString();
            set => _edit.Edit(value, Apply, () => OnPropertyChanged(nameof(QuantityText)));
        }

        private void Apply(string text)
        {
            if (DelayedTextCommit.TryParseNumber(text, out var parsed)) Quantity = (int)Math.Round(parsed);
        }

        public void CommitPendingEdit() => _edit.Commit(Apply, () => OnPropertyChanged(nameof(QuantityText)));
    }

    // Une ligne de détail (composant de recette) affichée sous un produit du panier.
    public class BasketComponentLine
    {
        public string Name { get; set; } = "";
        public string Stock { get; set; } = "";
        public string Missing { get; set; } = "";
        public Color NameColor { get; set; } = Colors.White;
        public Color ValueColor { get; set; } = Colors.White;
        public bool IsHeader { get; set; }
        public FontAttributes Attributes => IsHeader ? FontAttributes.Bold : FontAttributes.None;
        public double TopMargin => IsHeader ? 8 : 0;
    }

    // Implémenté par les lignes qui contiennent des champs à saisie différée.
    public interface IPendingEdit
    {
        void CommitPendingEdit();
    }

    // Une catégorie assignable à cocher (utilisée par les écrans d'édition dédiés, ex:
    // ResourceEditorPage, pour choisir les catégories d'une ressource).
    public class CategoryToggleOption : BindableObject
    {
        public BusinessCategory Category { get; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public CategoryToggleOption(BusinessCategory category, bool isSelected)
        {
            Category = category;
            _isSelected = isSelected;
        }
    }

    // ViewModel pour une ligne de stock d'ingrédient physique. L'assignation des catégories
    // se fait dans l'écran d'ajout/modification de la ressource (ResourceEditorPage) ; ici
    // on ne fait qu'afficher le résultat et suivre la quantité possédée.
    public class StockItemViewModel : BindableObject, IPendingEdit
    {
        public int IngredientId { get; set; }
        public string Name { get; set; } = "";
        public float? UnitPrice { get; set; }

        // Vrai quand UnitPrice vient du prix de revente saisi côté Produits.
        public bool IsResalePrice { get; set; }

        public string UnitPriceDisplay => UnitPrice.HasValue
            ? $"{GallyonsFormat.Amount(UnitPrice.Value)} / unité{(IsResalePrice ? " (revente)" : "")}"
            : "Prix non défini";

        public void SetUnitPrice(float? price, bool isResalePrice)
        {
            if (UnitPrice == price && IsResalePrice == isResalePrice) return;
            UnitPrice = price;
            IsResalePrice = isResalePrice;
            OnPropertyChanged(nameof(UnitPrice));
            OnPropertyChanged(nameof(UnitPriceDisplay));
            OnPropertyChanged(nameof(DetailsDisplay));
        }

        // Prix, fourchette et catégories réunis sur une ligne.
        public string DetailsDisplay =>
            DisplayText.Dotted(UnitPriceDisplay, HasPriceRange ? PriceRangeDisplay : null, CategoriesDisplay);

        public float? PriceMin { get; set; }
        public float? PriceMax { get; set; }
        public bool HasPriceRange => PriceMin.HasValue || PriceMax.HasValue;
        public string PriceRangeDisplay => PriceRange.Format(PriceMin, PriceMax, v => GallyonsFormat.Number(v));

        private List<BusinessCategory> _assignedCategories = new();
        public List<BusinessCategory> AssignedCategories
        {
            get => _assignedCategories;
            set
            {
                _assignedCategories = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CategoriesDisplay));
                OnPropertyChanged(nameof(DetailsDisplay));
                OnPropertyChanged(nameof(SelectedCategoryIds));
            }
        }

        public List<int> SelectedCategoryIds => AssignedCategories.Select(c => c.Id).ToList();

        public string CategoriesDisplay => AssignedCategories.Any()
            ? string.Join(", ", AssignedCategories.Select(c => c.Name))
            : "— Non catégorisé —";

        public void RemoveCategory(int categoryId)
        {
            if (AssignedCategories.RemoveAll(c => c.Id == categoryId) > 0)
            {
                OnPropertyChanged(nameof(AssignedCategories));
                OnPropertyChanged(nameof(CategoriesDisplay));
                OnPropertyChanged(nameof(DetailsDisplay));
                OnPropertyChanged(nameof(SelectedCategoryIds));
            }
        }

        private int _quantityOwned;
        public int QuantityOwned
        {
            get => _quantityOwned;
            set
            {
                if (_quantityOwned != value)
                {
                    _quantityOwned = value;
                    _quantityEdit.Discard();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(QuantityText));
                    QuantityChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        // Saisie au clavier de la quantité : appliquée seulement après une courte pause (ou à
        // la perte du focus), pour ne pas déclencher recalculs/reconstruction des listes à
        // chaque chiffre tapé. Les boutons +/- passent directement par QuantityOwned.
        private readonly DelayedTextCommit _quantityEdit = new();
        public string QuantityText
        {
            get => _quantityEdit.Draft ?? QuantityOwned.ToString();
            set => _quantityEdit.Edit(value, ApplyQuantityText, () => OnPropertyChanged(nameof(QuantityText)));
        }

        private void ApplyQuantityText(string text)
        {
            if (!DelayedTextCommit.TryParseNumber(text, out var parsed)) return;

            int newQuantity = (int)Math.Round(parsed);
            if (newQuantity > QuantityOwned) UnitsProduced?.Invoke(this, newQuantity - QuantityOwned);
            QuantityOwned = newQuantity;
        }

        // Unités ajoutées par saisie (déduction auto des composants d'une ressource-produit
        // avec recette, voir BusinessPage.OnStockUnitsProduced).
        public event EventHandler<int>? UnitsProduced;

        public void CommitPendingEdit() => _quantityEdit.Commit(ApplyQuantityText, () => OnPropertyChanged(nameof(QuantityText)));

        public event EventHandler? QuantityChanged;

        // Manque agrégé sur toute la chaîne de production (commandes en cours + tout ce qui
        // consomme cette ressource, récursivement) - voir ComputeMissingProduction. 0 si cette
        // ressource n'est demandée par rien actuellement : rien ne s'affiche dans ce cas.
        private int _totalShortfall;
        public int TotalShortfall
        {
            get => _totalShortfall;
            set
            {
                if (_totalShortfall != value)
                {
                    _totalShortfall = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(ShortfallDisplay));
                    OnPropertyChanged(nameof(HasShortfall));
                }
            }
        }

        public bool HasShortfall => TotalShortfall > 0;
        public string ShortfallDisplay => $"⚠ Besoin: {GallyonsFormat.Format0(TotalShortfall)}";
    }

    // ViewModel pour une ligne de rentabilité de produit fini (potion, ou une Ressource marquée
    // vendable directement comme produit - Type resourceAndProduct/ingredientAndResourceAndProduct).
    public class PotionProfitViewModel : BindableObject, IPendingEdit
    {
        public int PotionId { get; set; }

        // Non-null quand cette ligne représente une Ressource vendue directement comme Produit
        // plutôt qu'un Potion avec recette (PotionId vaut alors 0, inutilisé).
        public int? IngredientId { get; set; }

        // Recette optionnelle de cette ressource-produit (composants nécessaires pour la
        // "fabriquer" - vide pour une ressource brute), éditée depuis ResourceEditorPage et
        // simplement reportée telle quelle ici pour piloter ResourcesSummary/MaxCraftable/coût.
        public List<RecipeIngredient> ProductRecipe { get; set; } = new();

        // Catégorie(s) utilisées pour le regroupement par catégorie côté Produits. Un Potion a
        // une seule catégorie (SelectedCategory) ; une ressource-produit reprend directement les
        // catégories DE LA RESSOURCE (LinkedStock.SelectedCategoryIds, multi) - pas de
        // catégorisation séparée à refaire côté Produits pour le même élément physique.
        public List<int> EffectiveCategoryIds => LinkedStock != null
            ? LinkedStock.SelectedCategoryIds
            : (SelectedCategory != null && SelectedCategory.Id != -1 ? new List<int> { SelectedCategory.Id } : new List<int>());

        // Quand IngredientId est renseigné, pointe vers LA MÊME instance que celle affichée dans
        // l'onglet Ressources : Possédé n'est alors pas un compteur indépendant mais un miroir de
        // ce stock unique (une seule quantité réelle, jamais dupliquée/désynchronisée).
        private StockItemViewModel? _linkedStock;
        public StockItemViewModel? LinkedStock
        {
            get => _linkedStock;
            set
            {
                if (_linkedStock != null) _linkedStock.QuantityChanged -= OnLinkedStockQuantityChanged;
                _linkedStock = value;
                if (_linkedStock != null) _linkedStock.QuantityChanged += OnLinkedStockQuantityChanged;
            }
        }

        private void OnLinkedStockQuantityChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(QuantityOwned));
            OnPropertyChanged(nameof(QuantityText));
            OnPropertyChanged(nameof(TotalPotentialMargin));
            OnPropertyChanged(nameof(MarginSummary));
            QuantityChanged?.Invoke(this, EventArgs.Empty);
        }

        public string Name { get; set; } = "";
        public float UnitCost { get; set; }

        // -1 = illimité (aucune ressource physique consommée par la recette). Conservé pour le
        // tri "Fabricables" ; l'affichage du détail par ressource remplace le nombre unique.
        public int MaxCraftable { get; set; }

        // Coût aux bornes de la fourchette du marché des ressources ; égal à UnitCost quand
        // aucune ressource de la chaîne n'a de fourchette, et alors non affiché.
        public float UnitCostMin { get; set; }
        public float UnitCostMax { get; set; }

        public void SetCosts(float cost, float min, float max)
        {
            if (UnitCost == cost && UnitCostMin == min && UnitCostMax == max) return;
            UnitCost = cost;
            UnitCostMin = min;
            UnitCostMax = max;
            OnPropertyChanged(nameof(UnitCost));
            OnPropertyChanged(nameof(CraftableSummary));
            OnPropertyChanged(nameof(MarginPerUnit));
            OnPropertyChanged(nameof(TotalPotentialMargin));
            OnPropertyChanged(nameof(MarginSummary));
            OnPropertyChanged(nameof(MarginColor));
        }

        // Fourchette de vente du marché pour ce produit (distincte du coût ci-dessus).
        public float? MarketPriceMin { get; set; }
        public float? MarketPriceMax { get; set; }
        public bool HasMarketRange => MarketPriceMin.HasValue || MarketPriceMax.HasValue;
        public string MarketRangeDisplay => $"Vente sur le marché - {PriceRange.Format(MarketPriceMin, MarketPriceMax, v => GallyonsFormat.Number(v))}";

        public string CraftableSummary => UnitCostMin == UnitCost && UnitCostMax == UnitCost
            ? $"Coût: {GallyonsFormat.Price(UnitCost)}"
            : $"Coût: {GallyonsFormat.Price(UnitCost)} ({PriceRange.Format(UnitCostMin, UnitCostMax, v => GallyonsFormat.Number(v))})";

        // Détail des ressources nécessaires à la fabrication, avec la quantité déjà possédée
        // pour chacune (ex: "Cacao: 40 | Lait: 5"), colorée en rouge si cette ressource précise
        // manque. Remplace l'ancien nombre unique "Fabricables" jugé pas assez clair.
        private List<ResourceRequirement> _resourceRequirements = new();
        public List<ResourceRequirement> ResourceRequirements
        {
            get => _resourceRequirements;
            set
            {
                _resourceRequirements = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ResourcesSummary));
                OnPropertyChanged(nameof(TotalShortfall));
            }
        }

        // Somme des manques agrégés (voir ResourceRequirement.AggregateShortfall) de tous les
        // composants de la recette - sert à trier les produits par urgence de besoin en
        // ressources, tous composants confondus.
        public int TotalShortfall => ResourceRequirements.Sum(r => r.AggregateShortfall);

        public FormattedString ResourcesSummary
        {
            get
            {
                var formatted = new FormattedString();

                string craftableText = MaxCraftable < 0 ? "∞" : MaxCraftable.ToString();

                if (ResourceRequirements.Count == 0)
                {
                    formatted.Spans.Add(new Span { Text = "Aucune ressource requise", TextColor = AppColors.Muted });
                }
                else
                {
                    for (int i = 0; i < ResourceRequirements.Count; i++)
                    {
                        var r = ResourceRequirements[i];
                        string shortfallSuffix = r.AggregateShortfall > 0 ? $" (besoin: {r.AggregateShortfall})" : "";
                        formatted.Spans.Add(new Span
                        {
                            Text = $"{r.Name}: {r.Owned}/{r.NeededPerUnit}{shortfallSuffix}",
                            TextColor = r.Owned >= r.NeededPerUnit ? Colors.LightGreen : AppColors.Danger,
                            FontAttributes = FontAttributes.Bold
                        });
                        if (i < ResourceRequirements.Count - 1)
                        {
                            formatted.Spans.Add(new Span { Text = " | ", TextColor = AppColors.Muted });
                        }
                    }
                }

                formatted.Spans.Add(new Span { Text = "  •  ", TextColor = AppColors.Muted });
                formatted.Spans.Add(new Span
                {
                    Text = $"Fabricable: {craftableText}",
                    TextColor = (Color)Application.Current!.Resources["AccentGold"],
                    FontAttributes = FontAttributes.Bold
                });

                return formatted;
            }
        }

        public ObservableCollection<BusinessCategory> AvailableCategories { get; set; } = new();

        private BusinessCategory? _selectedCategory;
        public BusinessCategory? SelectedCategory
        {
            get => _selectedCategory;
            set
            {
                if (!Equals(_selectedCategory, value))
                {
                    _selectedCategory = value;
                    OnPropertyChanged();
                    CategoryChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        private float _resalePrice;
        public float ResalePrice
        {
            get => _resalePrice;
            set
            {
                if (_resalePrice != value)
                {
                    _resalePrice = value;
                    _resalePriceEdit.Discard();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(ResalePriceText));
                    OnPropertyChanged(nameof(MarginPerUnit));
                    OnPropertyChanged(nameof(TotalPotentialMargin));
                    OnPropertyChanged(nameof(MarginSummary));
                    OnPropertyChanged(nameof(MarginColor));
                    ResalePriceChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public event EventHandler? ResalePriceChanged;

        public float MarginPerUnit => ResalePrice - UnitCost;

        // Total = marge unitaire appliquée à la quantité DÉJÀ EN STOCK (Possédé), pas au nombre
        // fabricable depuis les ressources restantes — ce dernier dépendait d'un nombre annexe
        // jugé confus ; le Total reflète maintenant directement le bénéfice réalisable en
        // revendant le stock de produits finis existant.
        public float TotalPotentialMargin => MarginPerUnit * QuantityOwned;

        public string MarginSummary => $"Marge/u: {GallyonsFormat.FormatSigned(MarginPerUnit)} | Total: {GallyonsFormat.FormatSigned(TotalPotentialMargin)}";

        public Color MarginColor => MarginPerUnit >= 0 ? Colors.LightGreen : AppColors.Danger;

        public bool IsBestMargin { get; set; }

        // Quantité de produits finis déjà fabriqués, possédés en stock (indépendante du
        // nombre "Fabricables" calculé à partir des ressources restantes). Si LinkedStock est
        // renseigné (Ressource vendue directement comme Produit), délègue entièrement à ce stock
        // partagé au lieu d'un compteur séparé.
        private int _quantityOwned;
        public int QuantityOwned
        {
            get => LinkedStock != null ? LinkedStock.QuantityOwned : _quantityOwned;
            set
            {
                if (LinkedStock != null)
                {
                    LinkedStock.QuantityOwned = value;
                    return;
                }

                if (_quantityOwned != value)
                {
                    _quantityOwned = value;
                    _quantityEdit.Discard();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(QuantityText));
                    OnPropertyChanged(nameof(TotalPotentialMargin));
                    OnPropertyChanged(nameof(MarginSummary));
                    QuantityChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        // Saisie au clavier différée (voir StockItemViewModel.QuantityText).
        private readonly DelayedTextCommit _quantityEdit = new();
        public string QuantityText
        {
            get => _quantityEdit.Draft ?? QuantityOwned.ToString();
            set => _quantityEdit.Edit(value, ApplyQuantityText, () => OnPropertyChanged(nameof(QuantityText)));
        }

        private void ApplyQuantityText(string text)
        {
            if (!DelayedTextCommit.TryParseNumber(text, out var parsed)) return;

            int newQuantity = (int)Math.Round(parsed);
            // Quantité saisie supérieure : ces unités sont "produites" (voir BusinessPage).
            if (newQuantity > QuantityOwned) UnitsProduced?.Invoke(this, newQuantity - QuantityOwned);
            QuantityOwned = newQuantity;
        }

        public event EventHandler<int>? UnitsProduced;

        // Prix de revente saisi avec séparateur de milliers ("135 900") : le brouillon tapé reste
        // intact pendant la saisie, la valeur n'est appliquée (et le champ reformaté) qu'après
        // une courte pause ou à la perte du focus.
        private readonly DelayedTextCommit _resalePriceEdit = new();
        public string ResalePriceText
        {
            get => _resalePriceEdit.Draft ?? GallyonsFormat.Format0(ResalePrice);
            set => _resalePriceEdit.Edit(value, ApplyResalePriceText, () => OnPropertyChanged(nameof(ResalePriceText)));
        }

        private void ApplyResalePriceText(string text)
        {
            if (DelayedTextCommit.TryParseNumber(text, out var parsed)) ResalePrice = (float)parsed;
        }

        public void CommitPendingEdit()
        {
            _quantityEdit.Commit(ApplyQuantityText, () => OnPropertyChanged(nameof(QuantityText)));
            _resalePriceEdit.Commit(ApplyResalePriceText, () => OnPropertyChanged(nameof(ResalePriceText)));
        }

        public event EventHandler? CategoryChanged;
        public event EventHandler? QuantityChanged;
    }

    // Une ressource physique nécessaire à la fabrication d'un produit : quantité déjà possédée
    // en stock face à la quantité nécessaire par unité fabriquée.
    public class ResourceRequirement
    {
        public string Name { get; set; } = "";
        public int Owned { get; set; }
        public int NeededPerUnit { get; set; }

        // Manque agrégé sur toute la chaîne de production (pas juste pour 1 unité) : 0 si ce
        // composant est déjà suffisant pour la cible de production calculée sur l'ensemble du
        // catalogue - dans ce cas, rien ne s'affiche.
        public int AggregateShortfall { get; set; }
    }
}
