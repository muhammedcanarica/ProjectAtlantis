using System.Globalization;
using Atlantis.Core;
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
            !GameplayRules.LegacySystems ? "Kumu gemiye teslim et" :
            boat.State.RawGrams >= boat.State.CapacityGrams ? "Tekne deposu dolu" : "Tortuyu tekneye aktar";

        public void Interact(PlayerInventory inventory)
        {
            if (inventory == null || site == null || site.Stock == null)
                return;

            if (boat != null && !GameplayRules.LegacySystems)
            {
                long delivered = boat.Deposit(inventory, out long paidLitres, out long earned);
                if (delivered > 0 || earned > 0)
                {
                    string litres = delivered > 0 ? Litres(delivered, boat.Density) :
                        paidLitres.ToString(KilogramsCulture);
                    string remaining = site.Stock.Grams > 0 ? " · Kalan kum sende" : "";
                    inventory.Report($"Kum teslim edildi · {litres} L · +{earned}{remaining}");
                }
                else
                    inventory.Report(site.Stock.Grams > 0 ? "Gemi deposu dolu" : "Teslim edilecek kum yok");
                return;
            }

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
