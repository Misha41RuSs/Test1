using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TaxiBot.Models;
using TaxiBot.Services;

namespace TaxiBot
{
    internal class Program
    {
        private static readonly string BotToken = "8233820152:AAH844rD1dzAYjIkWpmdqQIQcgMeP2St9qE";
        private static TelegramBotClient _botClient = null!;
        private static DatabaseService _db = null!;
        
        // In-memory storage for user sessions (в production использовать Redis/БД)
        private static Dictionary<long, UserSession> _userSessions = new();

        // Public access to bot client for notifications
        public static TelegramBotClient? BotClient => _botClient;

        static async Task Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine("🚕 TaxiBot запускается...");

            _botClient = new TelegramBotClient(BotToken);
            _db = new DatabaseService();

            using var cts = new CancellationTokenSource();

            _botClient.StartReceiving(
                HandleUpdateAsync,
                HandleErrorAsync,
                new ReceiverOptions
                {
                    AllowedUpdates = Array.Empty<UpdateType>()
                },
                cancellationToken: cts.Token
            );

            var me = await _botClient.GetMeAsync();
            Console.WriteLine($"✅ Бот @{me.Username} запущен и готов к работе!");
            Console.WriteLine("Нажмите Ctrl+C для выхода.");

            // Graceful shutdown
            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            try
            {
                await Task.Delay(-1, cts.Token);
            }
            catch (TaskCanceledException)
            {
                Console.WriteLine("🛑 Бот остановлен.");
            }
        }

        private static async Task HandleUpdateAsync(ITelegramBotClient bot, Update update, CancellationToken token)
        {
            try
            {
                // Handle callback queries (кнопки)
                if (update.Type == UpdateType.CallbackQuery && update.CallbackQuery != null)
                {
                    await HandleCallbackQueryAsync(update.CallbackQuery, token);
                    return;
                }

                // Handle messages (текст или геопозиция)
                if (update.Message is not { } message)
                    return;

                var chatId = message.Chat.Id;
                var username = message.Chat.Username;
                var fullName = $"{message.Chat.FirstName} {message.Chat.LastName}".Trim();

                var messageText = message.Text;
                var hasText = !string.IsNullOrWhiteSpace(messageText);
                var hasLocation = message.Location is not null;

                if (hasText)
                {
                    Console.WriteLine($"📩 [{chatId}] @{username}: {messageText}");
                }
                else if (hasLocation)
                {
                    Console.WriteLine($"📍 [{chatId}] @{username}: location {message.Location!.Latitude:F5}, {message.Location.Longitude:F5}");
                }
                else
                {
                    // Игнорируем прочие типы сообщений
                    return;
                }

                // Update last seen
                await _db.UpdateLastSeenAsync(chatId);

                // Register or get client
                if (!_userSessions.ContainsKey(chatId))
                {
                    var clientId = await _db.RegisterOrGetClientAsync(chatId, username, fullName);
                    _userSessions[chatId] = new UserSession
                    {
                        TelegramUserId = chatId,
                        ClientId = clientId,
                        State = BotState.None,
                        LastActivity = DateTime.UtcNow
                    };
                }

                var session = _userSessions[chatId];
                session.LastActivity = DateTime.UtcNow;

                // Handle commands and button presses (только если есть текст)
                if (hasText && (messageText!.StartsWith("/") || IsButtonPress(messageText)))
                {
                    await HandleCommandAsync(chatId, messageText, session, token);
                    return;
                }

                // Handle state-based responses (текст или геопозиция)
                if (session.State != BotState.None)
                {
                    await HandleStateAsync(chatId, message, session, token);
        }
                else if (hasText)
                {
                    // Если клиент не в процессе заказа, но отправил текст - это сообщение оператору
                    await SaveClientMessageAndRespondAsync(chatId, messageText!, session, token);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка обработки: {ex.Message}");
            }
        }

        private static bool IsButtonPress(string message)
        {
            return message switch
            {
                "🚕 Заказать такси" => true,
                "📋 Мой заказ" => true,
                "❌ Отменить заказ" => true,
                "ℹ️ Помощь" => true,
                _ => false
            };
        }

        private static async Task HandleCommandAsync(long chatId, string command, UserSession session, CancellationToken token)
        {
            // Normalize button text to commands
            var normalizedCommand = command switch
            {
                "🚕 Заказать такси" => "/order",
                "📋 Мой заказ" => "/status",
                "❌ Отменить заказ" => "/cancel",
                "ℹ️ Помощь" => "/help",
                _ => command.ToLower()
            };

            switch (normalizedCommand)
            {
                case "/start":
                    await SendWelcomeMessageAsync(chatId, token);
                    break;

                case "/order":
                case "/заказать":
                    await StartOrderProcessAsync(chatId, session, token);
                    break;

                case "/status":
                case "/статус":
                    await ShowOrderStatusAsync(chatId, session, token);
                    break;

                case "/cancel":
                case "/отмена":
                    // Cancel active ride in database
                    var cancelled = await _db.CancelActiveRideAsync(session.ClientId);
                    
                    // Reset session
                    session.State = BotState.None;
                    session.PickupAddress = null;
                    session.DropoffAddress = null;
                    session.PickupLat = null;
                    session.PickupLon = null;
                    session.DropoffLat = null;
                    session.DropoffLon = null;
                    
                    if (cancelled)
                    {
                        await _botClient.SendTextMessageAsync(
                            chatId,
                            "❌ Заказ успешно отменён в базе данных.\n\nНажмите 🚕 Заказать такси для нового заказа.",
                            cancellationToken: token);
                    }
                    else
                    {
                        await _botClient.SendTextMessageAsync(
                            chatId,
                            "❌ Текущий процесс заказа отменён.\n\nНажмите 🚕 Заказать такси для нового заказа.",
                            cancellationToken: token);
                    }
                    break;

                case "/help":
                case "/помощь":
                    await SendHelpMessageAsync(chatId, token);
                    break;

                default:
                    await _botClient.SendTextMessageAsync(
                        chatId,
                        "❓ Неизвестная команда. Нажмите ℹ️ Помощь для справки.",
                        cancellationToken: token);
                    break;
            }
        }

        private static async Task HandleStateAsync(long chatId, Message message, UserSession session, CancellationToken token)
        {
            var messageText = message.Text;
            var location = message.Location;

            switch (session.State)
            {
                case BotState.WaitingForPickup:
                    if (location is not null)
                    {
                        session.PickupLat = location.Latitude;
                        session.PickupLon = location.Longitude;
                        session.PickupAddress = $"Точка на карте ({location.Latitude:F5}, {location.Longitude:F5})";
                    }
                    else if (!string.IsNullOrWhiteSpace(messageText))
                    {
                        session.PickupAddress = messageText;
                        session.PickupLat = null;
                        session.PickupLon = null;
                    }
                    else
                    {
                        await _botClient.SendTextMessageAsync(
                            chatId,
                            "❗ Пожалуйста, отправьте точку на карте или напишите адрес подачи.",
                            cancellationToken: token);
                        return;
                    }

                    session.State = BotState.WaitingForDropoff;

                    await _botClient.SendTextMessageAsync(
                        chatId,
                        $"✅ Место подачи принято: {session.PickupAddress}\n\n" +
                        "📍 Теперь отправьте точку назначения на карте (через скрепку → Геопозиция → Отправить выбранную точку)\n" +
                        "или напишите адрес назначения текстом.",
                        cancellationToken: token);
                    break;

                case BotState.WaitingForDropoff:
                    if (location is not null)
                    {
                        session.DropoffLat = location.Latitude;
                        session.DropoffLon = location.Longitude;
                        session.DropoffAddress = $"Точка на карте ({location.Latitude:F5}, {location.Longitude:F5})";
                    }
                    else if (!string.IsNullOrWhiteSpace(messageText))
                    {
                        session.DropoffAddress = messageText;
                        session.DropoffLat = null;
                        session.DropoffLon = null;
                    }
                    else
                    {
                        await _botClient.SendTextMessageAsync(
                            chatId,
                            "❗ Пожалуйста, отправьте точку на карте или напишите адрес назначения.",
                            cancellationToken: token);
                        return;
                    }

                    session.State = BotState.ConfirmingOrder;

                    decimal fare;
                    int etaMinutes;

                    if (session.PickupLat.HasValue && session.PickupLon.HasValue &&
                        session.DropoffLat.HasValue && session.DropoffLon.HasValue)
                    {
                        (fare, etaMinutes) = CalculateFareByCoordinates(
                            session.PickupLat.Value,
                            session.PickupLon.Value,
                            session.DropoffLat.Value,
                            session.DropoffLon.Value);
                    }
                    else
                    {
                        fare = CalculateFare(session.PickupAddress!, session.DropoffAddress!);
                        etaMinutes = 15; // простая оценка, если нет координат
                    }

                    var confirmMessage = $"📋 Подтвердите заказ:\n\n" +
                                       $"🟢 Откуда: {session.PickupAddress}\n" +
                                       $"🔴 Куда: {session.DropoffAddress}\n\n" +
                                       $"💰 Примерная стоимость: {fare:F2} ₽\n" +
                                       $"⏱ Примерное время в пути: {etaMinutes} мин.\n\n" +
                                       "Подтвердить заказ?";

                    var keyboard = new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("✅ Подтвердить", $"confirm_{fare}"),
                            InlineKeyboardButton.WithCallbackData("❌ Отменить", "cancel")
                        }
                    });

                    await _botClient.SendTextMessageAsync(
                        chatId,
                        confirmMessage,
                        replyMarkup: keyboard,
                        cancellationToken: token);
                    break;

                default:
                    await _botClient.SendTextMessageAsync(
                        chatId,
                        "Используйте /order чтобы заказать такси.",
                        cancellationToken: token);
                    break;
            }
        }

        private static async Task HandleCallbackQueryAsync(CallbackQuery callbackQuery, CancellationToken token)
        {
            var chatId = callbackQuery.Message!.Chat.Id;
            var data = callbackQuery.Data!;

            // Answer callback to remove "loading" state
            await _botClient.AnswerCallbackQueryAsync(callbackQuery.Id, cancellationToken: token);

            // Если сессии нет, создаем её
            if (!_userSessions.ContainsKey(chatId))
            {
                var username = callbackQuery.From?.Username;
                var fullName = $"{callbackQuery.From?.FirstName} {callbackQuery.From?.LastName}".Trim();
                var clientId = await _db.RegisterOrGetClientAsync(chatId, username, fullName);
                _userSessions[chatId] = new UserSession
                {
                    TelegramUserId = chatId,
                    ClientId = clientId,
                    State = BotState.None,
                    LastActivity = DateTime.UtcNow
                };
            }

            var session = _userSessions[chatId];
            session.LastActivity = DateTime.UtcNow;

            // Убеждаемся, что клиент зарегистрирован в базе
            try
            {
                var clientId = await _db.RegisterOrGetClientAsync(chatId, callbackQuery.From?.Username, 
                    $"{callbackQuery.From?.FirstName} {callbackQuery.From?.LastName}".Trim());
                session.ClientId = clientId; // Обновляем ClientId на случай, если он изменился
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка регистрации клиента: {ex.Message}");
                await _botClient.EditMessageTextAsync(
                    chatId,
                    callbackQuery.Message.MessageId,
                    "❌ Ошибка: не удалось зарегистрировать клиента. Пожалуйста, попробуйте позже.",
                    cancellationToken: token);
                return;
            }

            if (data.StartsWith("confirm_"))
            {
                try
                {
                    var fareStr = data.Replace("confirm_", "");
                    if (!decimal.TryParse(fareStr, out var fare))
                    {
                        await _botClient.EditMessageTextAsync(
                            chatId,
                            callbackQuery.Message.MessageId,
                            "❌ Ошибка: неверная стоимость заказа. Пожалуйста, создайте заказ заново.",
                            cancellationToken: token);
                        return;
                    }

                    // Проверяем, что все необходимые данные есть
                    if (string.IsNullOrEmpty(session.PickupAddress))
                    {
                        await _botClient.EditMessageTextAsync(
                            chatId,
                            callbackQuery.Message.MessageId,
                            "❌ Ошибка: не указан адрес подачи. Пожалуйста, создайте заказ заново.",
                            cancellationToken: token);
                        return;
                    }

                    // Save to database
                    var rideId = await _db.CreateRideRequestAsync(
                        session.ClientId,
                        session.PickupAddress,
                        session.DropoffAddress,
                        fare,
                        session.PickupLat,
                        session.PickupLon,
                        session.DropoffLat,
                        session.DropoffLon);

                    Console.WriteLine($"✅ Создан заказ {rideId} от клиента {session.ClientId}");

                    await _botClient.EditMessageTextAsync(
                        chatId,
                        callbackQuery.Message.MessageId,
                        $"✅ Заказ #{rideId.ToString()[..8]} создан!\n\n" +
                        $"🟢 Откуда: {session.PickupAddress}\n" +
                        $"🔴 Куда: {session.DropoffAddress ?? "Не указано"}\n" +
                        $"💰 Стоимость: {fare:F2} ₽\n\n" +
                        $"⏳ Ожидайте, оператор назначит водителя...\n" +
                        $"Используйте /status для проверки статуса.",
                        cancellationToken: token);

                    // Reset session
                    session.State = BotState.None;
                    session.PickupAddress = null;
                    session.DropoffAddress = null;
                    session.PickupLat = null;
                    session.PickupLon = null;
                    session.DropoffLat = null;
                    session.DropoffLon = null;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка при создании заказа: {ex.Message}");
                    Console.WriteLine($"Stack trace: {ex.StackTrace}");
                    
                    try
                    {
                        await _botClient.EditMessageTextAsync(
                            chatId,
                            callbackQuery.Message.MessageId,
                            "❌ Произошла ошибка при создании заказа. Пожалуйста, попробуйте создать заказ заново.",
                            cancellationToken: token);
                    }
                    catch
                    {
                        // Если не удалось отредактировать сообщение, отправляем новое
                        await _botClient.SendTextMessageAsync(
                            chatId,
                            "❌ Произошла ошибка при создании заказа. Пожалуйста, попробуйте создать заказ заново.",
                            cancellationToken: token);
                    }
                }
            }
            else if (data == "cancel")
            {
                session.State = BotState.None;
                session.PickupAddress = null;
                session.DropoffAddress = null;
                session.PickupLat = null;
                session.PickupLon = null;
                session.DropoffLat = null;
                session.DropoffLon = null;

                await _botClient.EditMessageTextAsync(
                    chatId,
                    callbackQuery.Message.MessageId,
                    "❌ Заказ отменён.",
                    cancellationToken: token);
            }
            else if (data == "complete_ride")
            {
                var completed = await _db.CompleteRideAsync(session.ClientId);
                if (completed)
                {
                    await _botClient.EditMessageTextAsync(
                        chatId,
                        callbackQuery.Message.MessageId,
                        "✅ Поездка завершена!\n\nСпасибо за использование нашего сервиса такси! 🚕",
                        cancellationToken: token);
                }
                else
                {
                    await _botClient.AnswerCallbackQueryAsync(
                        callbackQuery.Id,
                        "Не удалось завершить поездку. Возможно, она уже завершена.",
                        cancellationToken: token);
                }
            }
        }

        private static async Task SendWelcomeMessageAsync(long chatId, CancellationToken token)
        {
            var welcomeMessage = "🚕 Добро пожаловать в службу такси!\n\n" +
                               "Я помогу вам заказать машину быстро и удобно.\n\n" +
                               "Используйте кнопки ниже для управления:";

            var keyboard = new ReplyKeyboardMarkup(new[]
            {
                new KeyboardButton[] { "🚕 Заказать такси", "📋 Мой заказ" },
                new KeyboardButton[] { "❌ Отменить заказ", "ℹ️ Помощь" }
            })
            {
                ResizeKeyboard = true
            };

            await _botClient.SendTextMessageAsync(
                chatId,
                welcomeMessage,
                replyMarkup: keyboard,
                cancellationToken: token);
        }

        private static async Task StartOrderProcessAsync(long chatId, UserSession session, CancellationToken token)
        {
            // Check if there's an active order
            var activeRide = await _db.GetActiveRideAsync(session.ClientId);
            if (activeRide.HasValue)
            {
                await _botClient.SendTextMessageAsync(
                    chatId,
                    $"⚠️ У вас уже есть активный заказ!\n" +
                    $"Статус: {TranslateStatus(activeRide.Value.status)}\n\n" +
                    $"Используйте /status для подробностей.",
                    cancellationToken: token);
                return;
            }

            session.State = BotState.WaitingForPickup;
            session.PickupAddress = null;
            session.DropoffAddress = null;
            session.PickupLat = null;
            session.PickupLon = null;
            session.DropoffLat = null;
            session.DropoffLon = null;

            await _botClient.SendTextMessageAsync(
                chatId,
                "🚕 Начинаем оформление заказа!\n\n" +
                "📍 Откуда вас забрать?\n" +
                "Отправьте точку на карте через скрепку → Геопозиция → Отправить выбранную точку\n" +
                "или напишите адрес подачи текстом.",
                cancellationToken: token);
        }

        private static async Task ShowOrderStatusAsync(long chatId, UserSession session, CancellationToken token)
        {
            var activeRide = await _db.GetActiveRideAsync(session.ClientId);
            if (!activeRide.HasValue)
            {
                await _botClient.SendTextMessageAsync(
                    chatId,
                    "📭 У вас нет активных заказов.\n\nИспользуйте /order чтобы заказать такси.",
                    cancellationToken: token);
                return;
            }

            var status = TranslateStatus(activeRide.Value.status);
            var statusText = $"📋 Ваш заказ #{activeRide.Value.rideId.ToString()[..8]}\n\n" +
                            $"Статус: {status}\n\n";

            // Если водитель назначен, показываем кнопку "Поездка завершена"
            InlineKeyboardMarkup? keyboard = null;
            if (activeRide.Value.status == "assigned" || activeRide.Value.status == "driver_en_route" || activeRide.Value.status == "client_on_board")
            {
                keyboard = new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("✅ Поездка завершена!", "complete_ride")
                    }
                });
                statusText += "Когда вы доедете до места назначения, нажмите кнопку ниже:";
            }
            else
            {
                statusText += "Оператор обрабатывает ваш заказ.";
            }

            await _botClient.SendTextMessageAsync(
                chatId,
                statusText,
                replyMarkup: keyboard,
                cancellationToken: token);
        }

        private static async Task SaveClientMessageAndRespondAsync(long chatId, string messageText, UserSession session, CancellationToken token)
        {
            // Сохраняем сообщение клиента в БД
            var saved = await _db.SaveClientMessageAsync(session.ClientId, messageText);
            
            if (saved)
            {
                await _botClient.SendTextMessageAsync(
                    chatId,
                    "✅ Ваше сообщение отправлено оператору. Он ответит вам в ближайшее время.",
                    cancellationToken: token);
            }
            else
            {
                await _botClient.SendTextMessageAsync(
                    chatId,
                    "❌ Не удалось отправить сообщение. Попробуйте позже.",
                    cancellationToken: token);
            }
        }

        private static async Task SendHelpMessageAsync(long chatId, CancellationToken token)
        {
            var helpMessage = "ℹ️ Помощь по боту\n\n" +
                            "🎛 Используйте кнопки:\n\n" +
                            "🚕 Заказать такси - Создать новый заказ\n" +
                            "📋 Мой заказ - Проверить статус\n" +
                            "❌ Отменить заказ - Отменить текущий заказ\n" +
                            "ℹ️ Помощь - Эта справка\n\n" +
                            "💡 Как заказать такси:\n" +
                            "1. Нажмите 🚕 Заказать такси\n" +
                            "2. Отправьте точку подачи на карте (скрепка → Геопозиция → Отправить выбранную точку)\n" +
                            "3. Отправьте точку назначения на карте или введите адрес текстом\n" +
                            "4. Ознакомьтесь с примерной стоимостью и временем поездки и подтвердите заказ\n\n" +
                            "⏳ Оператор назначит вам водителя!\n" +
                            "Вы получите уведомление о назначении.";

            await _botClient.SendTextMessageAsync(chatId, helpMessage, cancellationToken: token);
        }

        private static decimal CalculateFare(string pickupAddress, string dropoffAddress)
        {
            // Простой алгоритм расчёта (в production использовать API карт)
            var baseFare = 150m; // базовый тариф
            var perKmRate = 25m; // за км

            // Примитивная оценка расстояния по длине адреса (заглушка)
            var estimatedDistance = (pickupAddress.Length + dropoffAddress.Length) / 20m;
            estimatedDistance = Math.Max(1, Math.Min(estimatedDistance, 50)); // 1-50 км

            return baseFare + (estimatedDistance * perKmRate);
        }

        private static (decimal fare, int durationMinutes) CalculateFareByCoordinates(
            double pickupLat,
            double pickupLon,
            double dropoffLat,
            double dropoffLon)
        {
            var distanceKm = GetDistanceKm(pickupLat, pickupLon, dropoffLat, dropoffLon);

            // Ограничим адекватным диапазоном
            distanceKm = Math.Max(1.0, Math.Min(distanceKm, 80.0));

            var baseFare = 150m;
            var perKmRate = 25m;

            var fare = baseFare + (decimal)distanceKm * perKmRate;

            var avgSpeedKmH = 40.0; // средняя скорость в городе
            var durationMinutes = (int)Math.Ceiling(distanceKm / avgSpeedKmH * 60.0);
            durationMinutes = Math.Max(durationMinutes, 5);

            return (fare, durationMinutes);
        }

        private static double GetDistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371.0; // радиус Земли

            static double ToRad(double angle) => Math.PI * angle / 180.0;

            var dLat = ToRad(lat2 - lat1);
            var dLon = ToRad(lon2 - lon1);

            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return R * c;
        }

        private static string TranslateStatus(string status)
        {
            return status switch
            {
                "pending" => "⏳ Ожидание обработки",
                "searching_driver" => "🔍 Ищем водителя",
                "assigned" => "✅ Водитель назначен",
                "driver_en_route" => "🚗 Водитель едет к вам",
                "client_on_board" => "🚕 В пути",
                "completed" => "✅ Завершено",
                "cancelled" => "❌ Отменено",
                _ => status
            };
        }

        private static Task HandleErrorAsync(ITelegramBotClient bot, Exception exception, CancellationToken token)
        {
            Console.WriteLine($"❌ Ошибка: {exception.Message}");
            if (exception.StackTrace != null)
                Console.WriteLine(exception.StackTrace);
            return Task.CompletedTask;
        }
    }
}
