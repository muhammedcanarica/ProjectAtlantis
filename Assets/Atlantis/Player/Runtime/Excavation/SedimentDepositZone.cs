using System.Globalization;
using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SedimentDepositZone : MonoBehaviour, IInteractable
    {
        private static readonly CultureInfo KilogramsCulture = CultureInfo.GetCultureInfo("tr-TR");
        [SerializeField] private ExcavationSite site;

        public void Configure(ExcavationSite region) => site = region;

        public string GetPrompt(PlayerInventory inventory) => "Tortuyu boşalt";

        public void Interact(PlayerInventory inventory)
        {
            if (inventory == null || site == null || site.Stock == null)
                return;

            long grams = site.Stock.DepositAll();
            if (grams == 0)
            {
                inventory.Report("Boşaltılacak tortu yok");
                return;
            }

            string amount = site.UsesArcadeMasks ? $"{Litres(grams, site.State.DensityKgPerM3)} L" : $"{Kilograms(grams)} kg";
            inventory.Report($"Tortu boşaltıldı ({amount})");
            inventory.RequestSave();
        }

        public static string Kilograms(long grams) => (grams / 1000m).ToString("0.0", KilogramsCulture);
        public static string Litres(long grams, int density) => (grams / (decimal)density).ToString("0.0", KilogramsCulture);
    }
}
