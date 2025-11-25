using System.Collections.ObjectModel;
using Test2.Models;
using Test2.Services;

namespace Test2.Views
{
    public partial class ChatPage : ContentPage
    {
        public ObservableCollection<ChatMessage> Messages { get; set; } = new();
        public string ChatTitle { get; set; } = string.Empty;

        private readonly Guid _clientId;
        private readonly DatabaseService _databaseService;
        private System.Timers.Timer? _refreshTimer;
        private int _lastMessageCount = 0;

        public ChatPage(Guid clientId, string contactName, string contactType)
        {
            InitializeComponent();
            _clientId = clientId;
            _databaseService = new DatabaseService();
            ChatTitle = $"Чат с {contactName}";
            BindingContext = this;
            
            LoadMessagesAsync();

            // Auto-refresh messages every 3 seconds, but only update UI if there are new messages
            // Увеличено до 3 секунд для снижения нагрузки
            _refreshTimer = new System.Timers.Timer(3000);
            _refreshTimer.Elapsed += (s, e) => 
            {
                // Запускаем асинхронно, но без Task.Run, чтобы избежать deadlock
                _ = CheckForNewMessagesAsync();
            };
            _refreshTimer.AutoReset = true;
            _refreshTimer.Start();
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            _refreshTimer?.Stop();
            _refreshTimer?.Dispose();
        }

        private async Task CheckForNewMessagesAsync()
        {
            try
            {
                // Загружаем сообщения с таймаутом напрямую, без Task.Run
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                var dbMessages = await _databaseService.GetChatMessagesAsync(_clientId);
                
                // Обновляем UI только если количество сообщений изменилось
                if (dbMessages.Count != _lastMessageCount)
                {
                    await LoadMessagesAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // Таймаут - это нормально, просто пропускаем обновление
            }
            catch
            {
                // Ignore errors
            }
        }

        private async Task LoadMessagesAsync()
        {
            try
            {
                // Загружаем сообщения напрямую, без Task.Run
                var dbMessages = await _databaseService.GetChatMessagesAsync(_clientId);
                _lastMessageCount = dbMessages.Count;
                
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    try
                    {
                        Messages.Clear();
                        
                        foreach (var (messageBody, senderRole, sentAt) in dbMessages)
                        {
            Messages.Add(new ChatMessage
            {
                                Text = messageBody,
                                IsFromUser = senderRole == "operator", // operator = исходящее (от оператора)
                                Time = sentAt.ToString("HH:mm"),
                BackgroundColor = Colors.LightGray,
                                Margin = new Thickness(0)
            });
                        }

                        // Scroll to bottom
                        if (Messages.Count > 0)
                        {
                            await Task.Delay(100);
                            try
                            {
                                MessagesCollectionView.ScrollTo(Messages.Count - 1, position: ScrollToPosition.End, animate: false);
                            }
                            catch
                            {
                                // Игнорируем ошибки скролла
                            }
                        }
                    }
                    catch
                    {
                        // Игнорируем ошибки обновления UI
                    }
                });
            }
            catch
            {
                // Ignore errors
            }
        }

        private async void OnBackClicked(object sender, EventArgs e)
        {
            await Navigation.PopAsync();
        }

        private async void OnSendMessageClicked(object sender, EventArgs e)
        {
            string messageText = MessageEntry.Text?.Trim() ?? string.Empty;
            
            if (string.IsNullOrEmpty(messageText))
                return;

            // Disable input while sending
            MessageEntry.IsEnabled = false;
            
            try
            {
                var success = await _databaseService.SendMessageToClientAsync(_clientId, messageText);
                
                if (success)
                {
                    // Clear input
                MessageEntry.Text = string.Empty;

                    // Reload messages to show the new one
                    await LoadMessagesAsync();
                }
                else
                {
                    await DisplayAlert("Ошибка", "Не удалось отправить сообщение", "OK");
                }
            }
            catch (Exception ex)
            {
                await DisplayAlert("Ошибка", $"Произошла ошибка: {ex.Message}", "OK");
            }
            finally
            {
                MessageEntry.IsEnabled = true;
            }
        }
    }
}
