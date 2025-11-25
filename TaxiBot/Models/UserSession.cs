namespace TaxiBot.Models
{
    public enum BotState
    {
        None,
        WaitingForPickup,
        WaitingForDropoff,
        ConfirmingOrder
    }

    public class UserSession
    {
        public long TelegramUserId { get; set; }
        public Guid ClientId { get; set; }
        public BotState State { get; set; }
        public string? PickupAddress { get; set; }
        public string? DropoffAddress { get; set; }
        public double? PickupLat { get; set; }
        public double? PickupLon { get; set; }
        public double? DropoffLat { get; set; }
        public double? DropoffLon { get; set; }
        public DateTime LastActivity { get; set; }
    }
}

