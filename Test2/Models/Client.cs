namespace Test2.Models
{
    public class Client
    {
        public int Id { get; set; }
        public Guid? RideId { get; set; }
        public Guid? ClientGuid { get; set; }  // Database client_id
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string StatusCode { get; set; } = string.Empty; // Для проверки в XAML (completed, cancelled и т.д.)
        public Color StatusColor { get; set; } = Colors.Gray;
        public Color StatusBackgroundColor { get; set; } = Colors.LightGray;
        public double Rating { get; set; } = 5.0;
        public DateTime LastActivity { get; set; } = DateTime.Now;
        
        // Additional fields for taxi orders
        public string? PickupAddress { get; set; }
        public string? DropoffAddress { get; set; }
        public decimal? Fare { get; set; }
        
        public string AddressDisplay => !string.IsNullOrEmpty(PickupAddress) 
            ? $"📍 {PickupAddress}" 
            : Phone;
    }
}
