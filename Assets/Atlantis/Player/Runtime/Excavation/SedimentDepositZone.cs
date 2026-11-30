using System.Globalization;
using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SedimentDepositZone : MonoBehaviour, IInteractable
    {
        private static readonly CultureInfo KilogramsCulture = CultureInfo.GetCultureInfo("tr-TR");
        [SerializeField] private ExcavationSite site;
        [SerializeField] private BoatSedimentProcessor boat;

        public void Configure(ExcavationSite region, BoatSedimentProcessor storage = null)
        {
            site = region;
            boat = storage;
        }

        public string GetPrompt(PlayerInventory inventory) => boat == null ? "Tortuyu boşalt" :
            boat.State.RawGrams >= boat.State.CapacityGrams ? "Tekne deposu dolu" : "Tortuyu tekneye aktar";

        public void Interact(PlayerInventory inventory)
        {
            if (inventory == null || site == null || site.Stock == null)
                return;

            bool hadSediment = site.Stock.Grams > 0;
            long grams = boat != null ? boat.Deposit(inventory) : site.Stock.DepositAll();
            if (grams == 0)
            {
                inventory.Report(boat != null && hadSediment ? "Tekne deposu dolu" : "Boşaltılacak tortu yok");
                return;
            }

            string amount = site.UsesArcadeMasks ? $"{Litres(grams, site.State.DensityKgPerM3)} L" : $"{Kilograms(grams)} kg";
            if (boat != null)
                inventory.Report(site.Stock.Grams > 0
                    ? $"Tekne deposu doldu · {amount} aktarıldı, kalanı çantada"
                    : $"Tekneye tortu aktarıldı ({amount})");
            else
            {
                inventory.Report($"Tortu boşaltıldı ({amount})");
                inventory.RequestSave();
            }
        }

        public static string Kilograms(long grams) => (grams / 1000m).ToString("0.0", KilogramsCulture);
        public static string Litres(long grams, int density) => (grams / (decimal)density).ToString("0.0", KilogramsCulture);
    }
}
