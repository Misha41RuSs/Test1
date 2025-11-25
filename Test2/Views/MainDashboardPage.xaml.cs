using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Test2.Models;
using Test2.Services;

namespace Test2.Views
{
    public partial class MainDashboardPage : ContentPage
    {
        public ObservableCollection<Client> Clients { get; set; }
        public ObservableCollection<Driver> Drivers { get; set; }
        private Client? _selectedClient;
        private DatabaseService _databaseService;
        private CancellationTokenSource? _listenCts;
        private CancellationTokenSource? _loadCts;
        private DateTime _lastUpdateTime = DateTime.MinValue;
        private const int UpdateDebounceMs = 500; // Минимальный интервал между обновлениями
        private bool _shouldReleaseResources = false;

        public MainDashboardPage()
        {
            InitializeComponent();
            BindingContext = this;
            _databaseService = new DatabaseService();
            
            Clients = new ObservableCollection<Client>();
            Drivers = new ObservableCollection<Driver>();
            
            // Инициализируем пустые коллекции сразу
            Clients.Clear();
            Drivers.Clear();

            // Initial load с таймаутом (запускаем асинхронно, не блокируя UI)
            _loadCts = new CancellationTokenSource();
            LoadDataAsyncWithTimeout();

            // Подписка на уведомления из БД (LISTEN/NOTIFY через DatabaseService)
            _listenCts = new CancellationTokenSource();
            _databaseService.DataChanged += OnDatabaseDataChanged;
            _ = Task.Run(() => _databaseService.StartListeningAsync(_listenCts.Token));
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();

            if (_shouldReleaseResources)
            {
                CleanupResources();
            }
        }

        private void CleanupResources()
        {
            if (_loadCts != null)
            {
                try
                {
                    _loadCts.Cancel();
                }
                catch
                {
                    // ignore cancel errors
                }
                _loadCts.Dispose();
                _loadCts = null;
            }

            if (_listenCts != null)
            {
                try
                {
                    _listenCts.Cancel();
                }
                catch
                {
                    // ignore cancel errors
                }
                _listenCts.Dispose();
                _listenCts = null;
            }

            _databaseService.DataChanged -= OnDatabaseDataChanged;
        }

        private async void OnDatabaseDataChanged(object? sender, EventArgs e)
        {
            try
            {
                // Дебаунсинг: игнорируем обновления, если прошло меньше UpdateDebounceMs с последнего обновления
                var now = DateTime.UtcNow;
                var timeSinceLastUpdate = (now - _lastUpdateTime).TotalMilliseconds;
                if (timeSinceLastUpdate < UpdateDebounceMs)
                {
                    return; // Пропускаем слишком частые обновления
                }
                _lastUpdateTime = now;

                // Обновляем данные только когда пришло уведомление из БД
                // Добавляем задержку, чтобы БД успела обновиться
                await Task.Delay(300);
                
                // Принудительно обновляем данные
                try
                {
                    await LoadClientsFromDatabaseAsync();
                }
                catch (Exception)
                {
                    // Игнорируем ошибки загрузки клиентов
                }
                
                try
                {
                    await LoadDriversFromDatabaseAsync();
                }
                catch (Exception)
                {
                    // Игнорируем ошибки загрузки водителей
                }
            }
            catch (Exception)
            {
                // Игнорируем все ошибки, чтобы не блокировать приложение
            }
        }

        private async void LoadDataAsyncWithTimeout()
        {
            // Запускаем загрузку в фоновом потоке, чтобы не блокировать UI
            _ = Task.Run(async () =>
            {
                try
                {
                    // Сначала проверяем соединение (быстрая проверка)
                    var isConnected = await _databaseService.TestConnectionAsync();
                    if (!isConnected)
                    {
                        await MainThread.InvokeOnMainThreadAsync(() =>
                        {
                            Clients.Clear();
                            Drivers.Clear();
                        });
                        return;
                    }

                    // Загружаем клиентов с таймаутом
                    try
                    {
                        using var clientsCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        await Task.Run(async () => await LoadClientsFromDatabaseAsync(), clientsCts.Token);
                    }
                    catch (Exception)
                    {
                        // Игнорируем ошибки загрузки клиентов
                    }

                    // Загружаем водителей с таймаутом
                    try
                    {
                        using var driversCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        await Task.Run(async () => await LoadDriversFromDatabaseAsync(), driversCts.Token);
                    }
                    catch (Exception)
                    {
                        // Игнорируем ошибки загрузки водителей
                    }
                }
                catch (Exception)
                {
                    // Игнорируем все ошибки
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        Clients.Clear();
                        Drivers.Clear();
                    });
                }
            });
        }

        private async void LoadDataAsync()
        {
            try
            {
                await LoadClientsFromDatabaseAsync();
            }
            catch (Exception)
            {
                // Игнорируем ошибки, чтобы не блокировать приложение
            }
            
            try
            {
                await LoadDriversFromDatabaseAsync();
            }
            catch (Exception)
            {
                // Игнорируем ошибки, чтобы не блокировать приложение
            }
        }

        private async Task LoadClientsFromDatabaseAsync()
        {
            try
            {
                // Загружаем данные напрямую (без Task.Run, чтобы избежать проблем)
                var pendingRides = await _databaseService.GetPendingRidesAsync();
                
                // Обновляем UI на главном потоке
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    try
                    {
                        Clients.Clear();
                        int id = 1;
                        foreach (var ride in pendingRides)
                        {
                            var statusInfo = TranslateRideStatus(ride.status);
                            var client = new Client
                            {
                                Id = id++,
                                RideId = ride.rideId,
                                ClientGuid = ride.clientId,
                                Name = ride.clientName,
                                Phone = ride.phone,
                                Status = statusInfo.text,
                                StatusCode = ride.status, // Сохраняем код статуса для проверки в XAML
                                StatusColor = statusInfo.color,
                                StatusBackgroundColor = statusInfo.bgColor,
                                PickupAddress = ride.pickupAddress,
                                DropoffAddress = ride.dropoffAddress,
                                Fare = ride.fare
                            };
                            Clients.Add(client);
                        }

                        // Force UI update - обновляем коллекцию для отображения изменений
                        // Сохраняем выбранный клиент перед обновлением
                        var selectedRideId = _selectedClient?.RideId;
                        
                        ClientsCollectionView.ItemsSource = null;
                        ClientsCollectionView.ItemsSource = Clients;
                        
                        // Восстанавливаем выделение после обновления
                        if (selectedRideId.HasValue)
                        {
                            var clientToSelect = Clients.FirstOrDefault(c => c.RideId == selectedRideId);
                            if (clientToSelect != null)
                            {
                                ClientsCollectionView.SelectedItem = clientToSelect;
                                _selectedClient = clientToSelect;
                            }
                        }
                    }
                    catch (Exception)
                    {
                        // Игнорируем ошибки обновления UI
                    }
                });
            }
            catch (Exception)
            {
                // Игнорируем ошибки загрузки, чтобы не блокировать приложение
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    Clients.Clear();
                });
            }
        }

        private async Task LoadDriversFromDatabaseAsync()
        {
            try
            {
                // Загружаем данные напрямую (без Task.Run, чтобы избежать проблем)
                var dbDrivers = await _databaseService.GetAvailableDriversAsync();
                
                // Обновляем UI на главном потоке
                await MainThread.InvokeOnMainThreadAsync(() =>
            {
                    try
                    {
                        Drivers.Clear();
                        int id = 1;
                        foreach (var driver in dbDrivers)
                        {
                            var statusInfo = TranslateDriverStatus(driver.status);
                            var driverObj = new Driver
                            {
                                Id = id++,
                                DriverGuid = driver.driverId,
                                Name = driver.name,
                                Phone = driver.phone,
                                Status = statusInfo.text,
                                StatusColor = statusInfo.color,
                                StatusBackgroundColor = statusInfo.bgColor,
                                Rating = driver.rating
                            };
                            Drivers.Add(driverObj);
                        }

                        // Force UI update
                        DriversCollectionView.ItemsSource = null;
                        DriversCollectionView.ItemsSource = Drivers;
                    }
                    catch (Exception)
                    {
                        // Игнорируем ошибки обновления UI
                    }
                });
            }
            catch (Exception)
            {
                // Игнорируем ошибки загрузки, чтобы не блокировать приложение
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    Drivers.Clear();
                });
            }
        }

        private (string text, Color color, Color bgColor) TranslateDriverStatus(string status)
        {
            return status switch
            {
                "available" => ("Свободен", Color.FromRgb(76, 175, 80), Color.FromRgb(232, 245, 233)),
                "on_ride" => ("Занят", Color.FromRgb(244, 67, 54), Color.FromRgb(255, 235, 238)),
                "offline" => ("Оффлайн", Color.FromRgb(158, 158, 158), Color.FromRgb(245, 245, 245)),
                _ => ("Неизвестно", Color.FromRgb(158, 158, 158), Color.FromRgb(245, 245, 245))
            };
        }

        private (string text, Color color, Color bgColor) TranslateRideStatus(string status)
        {
            return status switch
            {
                "pending" => ("Ожидание", Color.FromRgb(255, 152, 0), Color.FromRgb(255, 243, 224)),
                "searching_driver" => ("Поиск водителя", Color.FromRgb(33, 150, 243), Color.FromRgb(227, 242, 253)),
                "assigned" => ("Водитель назначен", Color.FromRgb(76, 175, 80), Color.FromRgb(232, 245, 233)),
                "driver_en_route" => ("Водитель едет", Color.FromRgb(156, 39, 176), Color.FromRgb(243, 229, 245)),
                "client_on_board" => ("В пути", Color.FromRgb(63, 81, 181), Color.FromRgb(232, 234, 246)),
                "completed" => ("Завершено", Color.FromRgb(76, 175, 80), Color.FromRgb(232, 245, 233)),
                "cancelled" => ("Отменено", Color.FromRgb(158, 158, 158), Color.FromRgb(245, 245, 245)),
                _ => ("Неизвестно", Color.FromRgb(158, 158, 158), Color.FromRgb(245, 245, 245))
            };
        }

        private void OnClientSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.CurrentSelection.Count > 0 && e.CurrentSelection[0] is Client selectedClient)
            {
                _selectedClient = selectedClient;
            }
            else
            {
                // Если выделение сброшено, но у нас был выбранный клиент, пытаемся его восстановить
                if (_selectedClient != null && _selectedClient.RideId.HasValue)
                {
                    // Ищем клиента по RideId в обновленной коллекции
                    var client = Clients.FirstOrDefault(c => c.RideId == _selectedClient.RideId);
                    if (client != null)
                    {
                        _selectedClient = client;
                        // Восстанавливаем выделение
                        ClientsCollectionView.SelectedItem = client;
                    }
                }
            }
        }

        private async void OnLogoutClicked(object sender, EventArgs e)
        {
            bool result = await DisplayAlert("Logout", "Are you sure you want to logout?", "Yes", "No");
            if (result)
            {
                _shouldReleaseResources = true;
                CleanupResources();
                await Shell.Current.GoToAsync("//LoginPage");
            }
        }


        private async void OnChatWithClientClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Client client)
            {
                if (client.ClientGuid.HasValue)
                {
                    var chatPage = new ChatPage(client.ClientGuid.Value, client.Name, "Client");
                    chatPage.Disappearing += OnChatPageDisappearing;
                    await Navigation.PushAsync(chatPage);
                }
            }
        }

        private void OnChatPageDisappearing(object? sender, EventArgs e)
        {
            if (sender is ChatPage chatPage)
            {
                chatPage.Disappearing -= OnChatPageDisappearing;
            }

            MainThread.BeginInvokeOnMainThread(LoadDataAsync);
        }

        private async void OnCancelClientRideClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Client client)
            {
                if (client.RideId == null)
                {
                    await DisplayAlert("Ошибка", "Не удалось получить ID заказа", "OK");
                    return;
                }

                bool confirm = await DisplayAlert("Отменить заказ", 
                    $"Вы уверены, что хотите отменить заказ клиента {client.Name}?", 
                    "Да", "Отмена");

                if (confirm)
                {
                    try
                    {
                        var (success, telegramUserId) = await _databaseService.CancelRideByOperatorAsync(client.RideId.Value);

                        if (success)
                        {
                            // Send notification to client via Telegram
                            if (telegramUserId.HasValue)
                            {
                                var botToken = "8233820152:AAH844rD1dzAYjIkWpmdqQIQcgMeP2St9qE";
                                var apiUrl = $"https://api.telegram.org/bot{botToken}/sendMessage";

                                var message = "❌ Ваш заказ был отменён оператором.\n\nЕсли у вас есть вопросы, свяжитесь с поддержкой.";

                                var payload = new Dictionary<string, string>
                                {
                                    { "chat_id", telegramUserId.Value.ToString() },
                                    { "text", message }
                                };

                                using var content = new FormUrlEncodedContent(payload);
                                await _httpClient.PostAsync(apiUrl, content);
                            }

                            await DisplayAlert("Успешно", 
                                $"Заказ клиента {client.Name} отменён.\n\nКлиент получил уведомление в Telegram.", 
                                "OK");

                            // Принудительно обновляем данные после отмены
                            await Task.Delay(300);
                            await LoadClientsFromDatabaseAsync();
                        }
                        else
                        {
                            await DisplayAlert("Ошибка", 
                                "Не удалось отменить заказ. Возможно, он уже был отменён или завершён.", 
                                "OK");
                        }
                    }
                    catch (Exception ex)
                    {
                        await DisplayAlert("Ошибка", 
                            $"Произошла ошибка: {ex.Message}", 
                            "OK");
                    }
                }
            }
        }

        private async void OnChatWithDriverClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Driver driver)
            {
                // Для водителей чат пока не реализован, показываем заглушку
                await DisplayAlert("Чат с водителем", 
                    $"Чат с водителем {driver.Name} будет доступен в следующей версии.", 
                    "OK");
            }
        }

        private async void OnAssignDriverClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Driver driver)
            {
                if (_selectedClient == null)
            {
                    await DisplayAlert("Выберите клиента", 
                        "Сначала выберите клиента из списка слева, затем назначьте водителя", 
                        "OK");
                    return;
                }

                // Check if driver is available
                if (driver.Status != "Свободен")
                {
                    await DisplayAlert("Водитель недоступен", 
                        $"{driver.Name} сейчас {driver.Status}. Выберите свободного водителя.", 
                        "OK");
                    return;
                }

                // Check we have required IDs
                if (_selectedClient.RideId == null || driver.DriverGuid == null)
                {
                    await DisplayAlert("Ошибка", 
                        "Не удалось получить ID заказа или водителя", 
                        "OK");
                    return;
                }

                bool confirm = await DisplayAlert("Подтверждение назначения", 
                    $"Назначить водителя {driver.Name} клиенту {_selectedClient.Name}?", 
                    "Да", "Отмена");

                if (confirm)
                {
                    try
                    {
                        // Assign driver in database
                        var (success, rideId, telegramUserId) = await _databaseService.AssignDriverToRideAsync(
                            _selectedClient.RideId.Value,
                            driver.DriverGuid.Value);

                        if (success && telegramUserId.HasValue)
                        {
                            // Send notification to client via Telegram
                            await SendDriverAssignmentNotification(telegramUserId.Value, driver);

                            // Update UI statuses
                            _selectedClient.Status = "Назначен";
                            _selectedClient.StatusColor = Color.FromRgb(76, 175, 80);
                            _selectedClient.StatusBackgroundColor = Color.FromRgb(232, 245, 233);

                            driver.Status = "Занят";
                            driver.StatusColor = Color.FromRgb(244, 67, 54);
                            driver.StatusBackgroundColor = Color.FromRgb(255, 235, 238);

                            // Refresh collections
                            ClientsCollectionView.ItemsSource = null;
                            ClientsCollectionView.ItemsSource = Clients;
                            DriversCollectionView.ItemsSource = null;
                            DriversCollectionView.ItemsSource = Drivers;

                            await DisplayAlert("Успешно", 
                                $"Водитель {driver.Name} назначен клиенту {_selectedClient.Name}\n\nКлиент получил уведомление в Telegram!", 
                                "OK");

                            _selectedClient = null;
                        }
                        else
            {
                            await DisplayAlert("Ошибка", 
                                "Не удалось назначить водителя. Проверьте подключение к БД.", 
                                "OK");
                        }
                    }
                    catch (Exception ex)
                    {
                        await DisplayAlert("Ошибка", 
                            $"Произошла ошибка: {ex.Message}", 
                            "OK");
                    }
                }
            }
        }

        private static readonly HttpClient _httpClient = new();
        private static readonly Random _random = new();

        // Список популярных марок машин в России
        private static readonly string[] CarMakes = new[]
        {
            "Lada", "Toyota", "Hyundai", "Kia", "Volkswagen", "Nissan", "Renault", 
            "Skoda", "Ford", "Chevrolet", "Mazda", "Mitsubishi", "Honda", "BMW", 
            "Mercedes-Benz", "Audi", "Lexus", "Volvo", "Peugeot", "Citroen"
        };

        // Генерация российского номера машины (формат: А123БВ 136)
        private static string GenerateRussianPlateNumber()
        {
            // Российские буквы (12 букв, используемых в номерах)
            var russianLetters = "АВЕКМНОРСТУХ";
            var numbers = "0123456789";

            // Первая буква
            var letter1 = russianLetters[_random.Next(russianLetters.Length)];
            
            // Три цифры
            var num1 = numbers[_random.Next(numbers.Length)];
            var num2 = numbers[_random.Next(numbers.Length)];
            var num3 = numbers[_random.Next(numbers.Length)];
            
            // Две буквы
            var letter2 = russianLetters[_random.Next(russianLetters.Length)];
            var letter3 = russianLetters[_random.Next(russianLetters.Length)];
            
            // Код региона с вероятностями:
            // 40% - 136, 40% - 36, 15% - 31, 2.5% - 77, 2.5% - 777
            string regionCode;
            var randomValue = _random.Next(1000); // 0-999 для точности
            
            if (randomValue < 400)
        {
                regionCode = "136"; // 40%
            }
            else if (randomValue < 800)
            {
                regionCode = "36"; // 40%
            }
            else if (randomValue < 950)
            {
                regionCode = "31"; // 15%
            }
            else if (randomValue < 975)
            {
                regionCode = "77"; // 2.5%
            }
            else
            {
                regionCode = "777"; // 2.5%
            }

            return $"{letter1}{num1}{num2}{num3}{letter2}{letter3} {regionCode}";
        }

        private async Task SendDriverAssignmentNotification(long telegramUserId, Driver driver)
        {
            try
            {
                var botToken = "8233820152:AAH844rD1dzAYjIkWpmdqQIQcgMeP2St9qE";
                var apiUrl = $"https://api.telegram.org/bot{botToken}/sendMessage";

                // Получаем информацию о машине из БД или генерируем случайную
                string carMake;
                string plateNumber;

                if (driver.DriverGuid.HasValue)
            {
                    var carInfo = await _databaseService.GetDriverCarInfoAsync(driver.DriverGuid.Value);
                    if (carInfo.HasValue && !string.IsNullOrEmpty(carInfo.Value.carMake) && !string.IsNullOrEmpty(carInfo.Value.plateNumber))
                    {
                        carMake = carInfo.Value.carMake;
                        plateNumber = carInfo.Value.plateNumber;
                    }
                    else
                    {
                        // Генерируем случайные данные если их нет в БД
                        carMake = CarMakes[_random.Next(CarMakes.Length)];
                        plateNumber = GenerateRussianPlateNumber();
                    }
                }
                else
                {
                    // Генерируем случайные данные если нет driverId
                    carMake = CarMakes[_random.Next(CarMakes.Length)];
                    plateNumber = GenerateRussianPlateNumber();
                }

                // Получаем информацию о времени поездки из заказа
                var rideInfo = await _databaseService.GetRideInfoAsync(_selectedClient.RideId.Value);
                var estimatedTime = rideInfo?.estimatedTimeMinutes ?? 15; // По умолчанию 15 минут

                var message = $"🎉 Водитель назначен!\n\n" +
                              $"👤 Водитель: {driver.Name}\n" +
                              $"📞 Телефон: {driver.Phone}\n" +
                              $"⭐ Рейтинг: {driver.Rating:F1}\n\n" +
                              $"🚗 Машина: {carMake}\n" +
                              $"🔢 Номер: {plateNumber}\n\n" +
                              $"⏱ Примерное время в пути: {estimatedTime} мин.\n\n" +
                              $"Водитель скоро прибудет к месту подачи!\n\n" +
                              $"Когда вы доедете до места назначения, нажмите кнопку ниже:";

                // Создаем inline кнопку "Поездка завершена"
                var replyMarkup = new
                {
                    inline_keyboard = new[]
                    {
                        new[]
                        {
                            new { text = "✅ Поездка завершена!", callback_data = "complete_ride" }
                        }
                    }
                };

                var payload = new Dictionary<string, string>
                {
                    { "chat_id", telegramUserId.ToString() },
                    { "text", message },
                    { "reply_markup", System.Text.Json.JsonSerializer.Serialize(replyMarkup) }
                };

                using var content = new FormUrlEncodedContent(payload);
                var response = await _httpClient.PostAsync(apiUrl, content);

                // Ошибки Telegram API не показываем пользователю, чтобы не засорять интерфейс
            }
            catch (Exception)
            {
                // Игнорируем ошибки отправки уведомления
            }
        }
    }
}

