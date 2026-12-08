namespace Atlantis.Core
{
    public enum CompanionState { Held, Following, MovingToTarget, Digging, Waiting, Returning, Ridden }
    public enum CompanionOrder { Follow, Dig, Wait, Recall, PickUp }

    public static class CompanionCapacity
    {
        // D07: gemi kapasitesine bağlanacak.
        public static int Current => 2;
        public static bool CanDeploy(int active) => active < Current;
    }

    public static class CompanionOrders
    {
        public const int MinimumLevel = 4;

        public static bool TryResolve(CompanionState state, CompanionOrder order, bool inPickupRange,
            out CompanionState next)
        {
            if (state == CompanionState.Ridden)
            {
                next = state;
                return false;
            }
            next = order switch
            {
                CompanionOrder.Follow => CompanionState.Following,
                CompanionOrder.Dig => CompanionState.MovingToTarget,
                CompanionOrder.Wait when state != CompanionState.Held => CompanionState.Waiting,
                CompanionOrder.Recall when state != CompanionState.Held => CompanionState.Returning,
                CompanionOrder.PickUp when state != CompanionState.Held =>
                    inPickupRange ? CompanionState.Held : CompanionState.Returning,
                _ => state
            };
            return order is CompanionOrder.Follow or CompanionOrder.Dig ||
                state != CompanionState.Held && order is CompanionOrder.Wait or CompanionOrder.Recall or CompanionOrder.PickUp;
        }
    }
}
