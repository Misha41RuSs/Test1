using System.Collections.ObjectModel;
using Test2.Models;

namespace Test2.Views
{
    public partial class ChatPage : ContentPage
    {
        public ObservableCollection<ChatMessage> Messages { get; set; } = new();
        public string ChatTitle { get; set; } = string.Empty;

        public ChatPage(string contactName, string contactType)
        {
            InitializeComponent();
            ChatTitle = $"Chat with {contactName} ({contactType})";
            BindingContext = this;
            
            InitializeMessages();
        }

        private void InitializeMessages()
        {
            // Clear existing messages and add sample messages
            Messages.Clear();
            
            Messages.Add(new ChatMessage
            {
                Text = "Hello! I need a ride to the airport.",
                IsFromUser = false,
                Time = DateTime.Now.AddMinutes(-30).ToString("HH:mm"),
                BackgroundColor = Colors.LightGray,
                Margin = new Thickness(50, 5, 5, 5)
            });
            
            Messages.Add(new ChatMessage
            {
                Text = "Sure! I'll be there in 10 minutes.",
                IsFromUser = true,
                Time = DateTime.Now.AddMinutes(-25).ToString("HH:mm"),
                BackgroundColor = Colors.LightBlue,
                Margin = new Thickness(5, 5, 50, 5)
            });
            
            Messages.Add(new ChatMessage
            {
                Text = "Perfect! I'm waiting at the main entrance.",
                IsFromUser = false,
                Time = DateTime.Now.AddMinutes(-20).ToString("HH:mm"),
                BackgroundColor = Colors.LightGray,
                Margin = new Thickness(50, 5, 5, 5)
            });
            
            Messages.Add(new ChatMessage
            {
                Text = "I'm here! Look for a blue Toyota Camry.",
                IsFromUser = true,
                Time = DateTime.Now.AddMinutes(-15).ToString("HH:mm"),
                BackgroundColor = Colors.LightBlue,
                Margin = new Thickness(5, 5, 50, 5)
            });
        }

        private async void OnBackClicked(object sender, EventArgs e)
        {
            await Navigation.PopAsync();
        }

        private void OnSendMessageClicked(object sender, EventArgs e)
        {
            string messageText = MessageEntry.Text?.Trim() ?? string.Empty;
            
            if (!string.IsNullOrEmpty(messageText))
            {
                var newMessage = new ChatMessage
                {
                    Text = messageText,
                    IsFromUser = true,
                    Time = DateTime.Now.ToString("HH:mm"),
                    BackgroundColor = Colors.LightBlue,
                    Margin = new Thickness(5, 5, 50, 5)
                };

                Messages.Add(newMessage);
                MessageEntry.Text = string.Empty;

                // Scroll to bottom after a short delay to ensure the UI is updated
                Dispatcher.Dispatch(async () =>
                {
                    await Task.Delay(100); // Small delay to ensure UI is updated
                    MessagesCollectionView.ScrollTo(Messages.Count - 1, position: ScrollToPosition.End, animate: true);
                });
            }
        }
    }
}
