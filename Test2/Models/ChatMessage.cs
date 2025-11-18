namespace Test2.Models
{
    public class ChatMessage
    {
        public string Text { get; set; } = string.Empty;
        public bool IsFromUser { get; set; }
        public string Time { get; set; } = string.Empty;
        public Color BackgroundColor { get; set; } = Colors.LightGray;
        public Thickness Margin { get; set; } = new Thickness(5);
    }
}
