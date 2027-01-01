using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SevenwandsConsoleTool
{
    // Quel prix d'une ressource utiliser : celui réellement pratiqué (Price), ou une borne de la
    // fourchette du marché (PriceMin/PriceMax).
    public enum PriceBound
    {
        Current,
        Min,
        Max
    }

    public static class PriceRange
    {
        // Une borne non saisie retombe sur le prix actuel ou sur l'autre borne, pour que le mini
        // ne dépasse jamais le maxi.
        public static float? Of(Ingredient ingredient, PriceBound bound) => bound switch
        {
            PriceBound.Min => ingredient.PriceMin ?? Lowest(ingredient.Price, ingredient.PriceMax),
            PriceBound.Max => ingredient.PriceMax ?? Highest(ingredient.Price, ingredient.PriceMin),
            _ => ingredient.Price
        };

        // Accepte les séparateurs de milliers affichés par l'application ("1 500", espaces
        // insécables comprises) et la virgule décimale. Vide = pas de prix (null) ; renvoie false
        // pour une saisie invalide ou partielle (ex: "-").
        public static bool TryParse(string? text, out float? price)
        {
            price = null;
            string cleaned = string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c))).Replace(',', '.');
            if (cleaned.Length == 0) return true;

            if (!float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) return false;
            price = parsed;
            return true;
        }

        public static bool IsValid(float? min, float? max)
            => !min.HasValue || !max.HasValue || min.Value <= max.Value;

        public static string Format(float? min, float? max, Func<float, string> format)
        {
            var parts = new List<string>();
            if (min.HasValue) parts.Add($"Mini: {format(min.Value)} G");
            if (max.HasValue) parts.Add($"Maxi: {format(max.Value)} G");
            return string.Join(" | ", parts);
        }

        private static float? Lowest(float? a, float? b)
            => a.HasValue && b.HasValue ? Math.Min(a.Value, b.Value) : a ?? b;

        private static float? Highest(float? a, float? b)
            => a.HasValue && b.HasValue ? Math.Max(a.Value, b.Value) : a ?? b;
    }

    public static class ResalePricing
    {
        // Pour une ressource aussi vendue comme produit, le prix de revente saisi côté Produits
        // est son prix de base (affichage côté Ressources et coût quand une recette la consomme) ;
        // la fourchette du marché ne joue alors plus. Sans revente, la ressource reste telle
        // quelle. Renvoie une copie : les prix enregistrés ne sont jamais modifiés.
        public static Dictionary<int, Ingredient> Apply(
            Dictionary<int, Ingredient> ingredients,
            IReadOnlyDictionary<int, float> resaleByIngredientId)
        {
            var priced = new Dictionary<int, Ingredient>(ingredients);
            foreach (var (id, resale) in resaleByIngredientId)
            {
                if (resale <= 0 || !ingredients.TryGetValue(id, out var ing) || !ing.Type.IsSellableAsProduct()) continue;
                priced[id] = new Ingredient(ing.Id, ing.Name ?? "", ing.Type, ing.Description ?? "", price: resale);
            }
            return priced;
        }
    }

    public static class RecipeCostCalculator
    {
        // Coût de fabrication d'une unité à partir d'une recette (Potion.Recipe ou
        // IngredientStock.ProductRecipe), ressources brutes ET produits/ressources-produits
        // intermédiaires inclus : un composant hérite du coût de fabrication de SA PROPRE
        // recette, calculé récursivement (ou de son prix s'il en a un).
        // "visiting" détecte les dépendances circulaires (préfixe P: pour un Potion, I: pour une
        // ressource-produit, les deux espaces d'ID pouvant se recouvrir) : la branche en cycle
        // est alors ignorée (coût 0 pour cette part) plutôt que de boucler indéfiniment.
        public static float Calculate(
            List<RecipeIngredient> recipe,
            Dictionary<int, Ingredient> ingredientsDict,
            Dictionary<int, Potion> potionsById,
            Dictionary<int, List<RecipeIngredient>> productRecipeByIngredientId,
            HashSet<string> visiting,
            PriceBound bound = PriceBound.Current)
        {
            float cost = 0f;
            foreach (var r in recipe)
            {
                if (r.Quantity <= 0) continue;

                if (r.PotionId.HasValue)
                {
                    if (!potionsById.TryGetValue(r.PotionId.Value, out var subProduct)) continue;
                    string key = $"P:{subProduct.Id}";
                    if (visiting.Add(key))
                    {
                        cost += Calculate(subProduct.Recipe, ingredientsDict, potionsById, productRecipeByIngredientId, visiting, bound) * r.Quantity;
                        visiting.Remove(key);
                    }
                }
                else if (ingredientsDict.TryGetValue(r.IngredientId, out var ing))
                {
                    string key = $"I:{r.IngredientId}";
                    bool added = visiting.Add(key);
                    // Déjà en cours de calcul (cycle) : seul un prix connu peut encore compter.
                    cost += (added
                        ? UnitCost(ing, ingredientsDict, potionsById, productRecipeByIngredientId, visiting, bound)
                        : PriceRange.Of(ing, bound) ?? 0) * r.Quantity;
                    if (added) visiting.Remove(key);
                }
            }

            return cost;
        }

        // Coût d'une unité de ressource : le prix global saisi en priorité ; sans lui, une
        // ressource-produit coûte ce que coûte sa recette (à toutes les bornes : sa fourchette du
        // marché est alors son prix de VENTE, pas son coût). L'appelant doit avoir placé la
        // ressource dans "visiting".
        public static float UnitCost(
            Ingredient ingredient,
            Dictionary<int, Ingredient> ingredientsDict,
            Dictionary<int, Potion> potionsById,
            Dictionary<int, List<RecipeIngredient>> productRecipeByIngredientId,
            HashSet<string> visiting,
            PriceBound bound = PriceBound.Current)
        {
            if (!ingredient.Price.HasValue
                && productRecipeByIngredientId.TryGetValue(ingredient.Id, out var recipe) && recipe.Count > 0)
            {
                return Calculate(recipe, ingredientsDict, potionsById, productRecipeByIngredientId, visiting, bound);
            }

            return PriceRange.Of(ingredient, bound) ?? 0;
        }
    }
}
