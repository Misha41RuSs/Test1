namespace Test2.Models
{
    public class Driver
    {
        public int Id { get; set; }
        public Guid? DriverGuid { get; set; }  // Database driver_id
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public Color StatusColor { get; set; } = Colors.Gray;
        public Color StatusBackgroundColor { get; set; } = Colors.LightGray;
        public double Rating { get; set; } = 5.0;
        public string CarModel { get; set; } = string.Empty;
        public string LicensePlate { get; set; } = string.Empty;
        public DateTime LastActivity { get; set; } = DateTime.Now;
    }
}
