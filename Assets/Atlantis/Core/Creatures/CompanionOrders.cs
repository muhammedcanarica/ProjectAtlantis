namespace Atlantis.Core
{
    // Values through Ridden are persisted by ATL-C02 A.
    public enum CompanionState
    {
        Held, Following, MovingToTarget, Digging, Waiting, Returning, Ridden,
        Assigned, BurrowingToCell, GoingToDelivery, Delivering, ReturningToArea
    }
    public enum CompanionOrder { Follow, Dig, Wait, Recall, PickUp, Assign }

    public static class CompanionCapacity
    {
        // ATL-C04 limits fleet purchases by the ship level (ShipGrowthDefinition); deployment stays unlimited.
        public static int Current => int.MaxValue;
        public static bool CanDeploy(int active) => true;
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
                CompanionOrder.Assign => CompanionState.Assigned,
                CompanionOrder.Wait when state != CompanionState.Held => CompanionState.Waiting,
                CompanionOrder.Recall when state != CompanionState.Held => CompanionState.Returning,
                CompanionOrder.PickUp when state != CompanionState.Held =>
                    inPickupRange ? CompanionState.Held : CompanionState.Returning,
                _ => state
            };
            return order is CompanionOrder.Follow or CompanionOrder.Dig or CompanionOrder.Assign ||
                state != CompanionState.Held && order is CompanionOrder.Wait or CompanionOrder.Recall or CompanionOrder.PickUp;
        }

        public static bool IsAreaPhase(CompanionState state) =>
            (int)state >= (int)CompanionState.Assigned && (int)state <= (int)CompanionState.ReturningToArea;
    }
}
