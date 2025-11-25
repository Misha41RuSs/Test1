using Npgsql;
using System.Security.Cryptography;
using System.Text;

namespace Test2.Services
{
    public class DatabaseService
    {
        private readonly string _connectionString;
        private NpgsqlConnection? _listenConnection;

        // Событие, которое будет вызываться при NOTIFY из Postgres
        public event EventHandler? DataChanged;

        public DatabaseService()
        {
            // Connection string for local Docker Postgres with timeouts
            _connectionString = "Host=localhost;Port=6432;Database=taxi_service;Username=taxi_operator;Password=taxi_operator_password;SearchPath=taxi_service;Command Timeout=10;Timeout=5;Keepalive=30;Pooling=true;Minimum Pool Size=0;Maximum Pool Size=10";
        }

        /// <summary>
        /// Проверка соединения с БД
        /// </summary>
        public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(3)); // Максимум 3 секунды на проверку

                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync(cts.Token);
                
                await using var cmd = new NpgsqlCommand("SELECT 1", connection);
                cmd.CommandTimeout = 2;
                await cmd.ExecuteScalarAsync(cts.Token);
                
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Запуск LISTEN ride_updates; подписка на уведомления Postgres с автоматическим переподключением.
        /// </summary>
        public async Task StartListeningAsync(CancellationToken cancellationToken)
        {
            int reconnectDelay = 1000; // Начальная задержка 1 секунда
            const int maxReconnectDelay = 30000; // Максимальная задержка 30 секунд

            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    // Закрываем старое соединение, если оно есть
                    if (_listenConnection != null)
                    {
                        try
                        {
                            await _listenConnection.CloseAsync();
                            await _listenConnection.DisposeAsync();
                        }
                        catch
                        {
                            // Игнорируем ошибки при закрытии
                        }
                        _listenConnection = null;
                    }

                    _listenConnection = new NpgsqlConnection(_connectionString);
                    await _listenConnection.OpenAsync(cancellationToken);

                    _listenConnection.Notification += (sender, args) =>
                    {
                        // Любое уведомление по каналу ride_updates — обновляем данные
                        if (args.Channel == "ride_updates")
                        {
                            DataChanged?.Invoke(this, EventArgs.Empty);
                        }
                    };

                    await using (var listenCmd = new NpgsqlCommand("LISTEN ride_updates;", _listenConnection))
                    {
                        listenCmd.CommandTimeout = 10;
                        await listenCmd.ExecuteNonQueryAsync(cancellationToken);
                    }

                    // Сбрасываем задержку переподключения при успешном подключении
                    reconnectDelay = 1000;

                    // Ожидаем уведомления, пока не будет отмены или разрыва соединения
                    while (!cancellationToken.IsCancellationRequested)
                    {
                        try
                        {
                            await _listenConnection.WaitAsync(cancellationToken);
                        }
                        catch (NpgsqlException) when (!cancellationToken.IsCancellationRequested)
                        {
                            // Соединение разорвано, выходим из внутреннего цикла для переподключения
                            break;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // Нормальное завершение при отмене
                    break;
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // Ошибка подключения или работы, ждем перед переподключением
                    try
                    {
                        await Task.Delay(reconnectDelay, cancellationToken);
                        reconnectDelay = Math.Min(reconnectDelay * 2, maxReconnectDelay); // Экспоненциальная задержка
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }

            // Финальная очистка
            if (_listenConnection != null)
            {
                try
                {
                    await _listenConnection.CloseAsync();
                    await _listenConnection.DisposeAsync();
                }
                catch
                {
                    // Игнорируем ошибки при закрытии
                }
                _listenConnection = null;
            }
        }

        /// <summary>
        /// Authenticate operator by username and password using bcrypt from database
        /// </summary>
        public async Task<(bool success, string? fullName, string? role)> AuthenticateOperatorAsync(string username, string password)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();

                // Load pgcrypto extension functions
                await using var cmd = new NpgsqlCommand(
                    @"SELECT operator_id, full_name, role, password_hash 
                      FROM taxi_service.operators 
                      WHERE username = @username AND is_active = true
                      LIMIT 1",
                    connection);

                cmd.Parameters.AddWithValue("username", username);

                await using var reader = await cmd.ExecuteReaderAsync();
                
                if (await reader.ReadAsync())
                {
                    var storedHash = reader.GetString(3);
                    
                    // Close reader before executing another command
                    await reader.CloseAsync();

                    // Verify password using bcrypt via pgcrypto (public schema)
                    await using var verifyCmd = new NpgsqlCommand(
                        "SELECT @hash = public.crypt(@password, @hash)",
                        connection);
                    verifyCmd.Parameters.AddWithValue("password", password);
                    verifyCmd.Parameters.AddWithValue("hash", storedHash);

                    var isValid = (bool?)await verifyCmd.ExecuteScalarAsync();

                    if (isValid == true)
                    {
                        // Reopen reader to get user details
                        await using var detailsCmd = new NpgsqlCommand(
                            @"SELECT full_name, role 
                              FROM taxi_service.operators 
                              WHERE username = @username 
                              LIMIT 1",
                            connection);
                        detailsCmd.Parameters.AddWithValue("username", username);

                        await using var detailsReader = await detailsCmd.ExecuteReaderAsync();
                        if (await detailsReader.ReadAsync())
                        {
                            var fullName = detailsReader.GetString(0);
                            var role = detailsReader.GetString(1);

                            // Update last login timestamp
                            await detailsReader.CloseAsync();
                            await using var updateCmd = new NpgsqlCommand(
                                @"UPDATE taxi_service.operators 
                                  SET last_login_at = now() 
                                  WHERE username = @username",
                                connection);
                            updateCmd.Parameters.AddWithValue("username", username);
                            await updateCmd.ExecuteNonQueryAsync();

                            return (true, fullName, role);
                        }
                    }
                }

                return (false, null, null);
            }
            catch (Exception)
            {
                return (false, null, null);
            }
        }

        /// <summary>
        /// Test database connection
        /// </summary>
        public async Task<bool> TestConnectionAsync()
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Get pending ride requests (clients waiting for driver assignment)
        /// </summary>
        public async Task<List<(Guid rideId, Guid clientId, string clientName, string phone, string pickupAddress, string dropoffAddress, decimal fare, string status)>> GetPendingRidesAsync()
        {
            var rides = new List<(Guid, Guid, string, string, string, string, decimal, string)>();

            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                
                // Открываем соединение с таймаутом
                using var openCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await connection.OpenAsync(openCts.Token);

                await using var cmd = new NpgsqlCommand(
                    @"SELECT r.ride_request_id, r.client_id, 
                             COALESCE(c.full_name, 'Клиент') as full_name,
                             COALESCE(c.phone, 'N/A') as phone,
                             r.pickup_address, 
                             COALESCE(r.dropoff_address, 'N/A') as dropoff_address,
                             r.fare_estimate,
                             r.status
                      FROM taxi_service.ride_requests r
                      LEFT JOIN taxi_service.clients c ON r.client_id = c.client_id
                      WHERE r.status IN ('pending', 'searching_driver', 'assigned', 'driver_en_route', 'client_on_board', 'completed')
                        AND r.status != 'cancelled'
                      ORDER BY r.requested_at DESC
                      LIMIT 50",
                    connection);
                
                cmd.CommandTimeout = 2; // Таймаут 2 секунды

                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    try
                    {
                        rides.Add((
                            reader.GetGuid(0),
                            reader.GetGuid(1),
                            reader.GetString(2),
                            reader.GetString(3),
                            reader.GetString(4),
                            reader.GetString(5),
                            reader.GetDecimal(6),
                            reader.GetString(7)
                        ));
                    }
                    catch
                    {
                        // Пропускаем проблемные записи
                        continue;
                    }
                }
            }
            catch (Exception)
            {
                // Optional: здесь можно добавить логирование в файл/телеметрию
                // Возвращаем пустой список при ошибке, чтобы не блокировать UI
            }

            return rides;
        }

        /// <summary>
        /// Get available drivers
        /// </summary>
        public async Task<List<(Guid driverId, string name, string phone, string status, double rating)>> GetAvailableDriversAsync()
        {
            var drivers = new List<(Guid, string, string, string, double)>();

            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                
                // Открываем соединение с таймаутом
                using var openCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await connection.OpenAsync(openCts.Token);

                await using var cmd = new NpgsqlCommand(
                    @"SELECT driver_id, full_name, phone, 
                             CAST(status AS TEXT) as status,
                             current_rating
                      FROM taxi_service.drivers
                      WHERE is_verified = true
                      ORDER BY current_rating DESC
                      LIMIT 50",
                    connection);
                
                cmd.CommandTimeout = 2; // Таймаут 2 секунды

                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    try
                    {
                        var driverId = reader.GetGuid(0);
                        var name = reader.GetString(1);
                        var phone = reader.GetString(2);
                        var status = reader.GetString(3);
                        var rating = Convert.ToDouble(reader.GetDecimal(4));

                        drivers.Add((driverId, name, phone, status, rating));
                    }
                    catch
                    {
                        // Пропускаем проблемные записи
                        continue;
                    }
                }
            }
            catch (Exception)
            {
                // Optional: здесь можно добавить логирование в файл/телеметрию
            }

            return drivers;
        }

        /// <summary>
        /// Assign driver to ride request
        /// </summary>
        public async Task<(bool success, Guid? rideId, long? telegramUserId)> AssignDriverToRideAsync(Guid rideRequestId, Guid driverId)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();

                // Update ride request status
                await using var updateCmd = new NpgsqlCommand(
                    @"UPDATE taxi_service.ride_requests 
                      SET status = 'assigned'
                      WHERE ride_request_id = @rideId 
                        AND status IN ('pending', 'searching_driver')
                      RETURNING client_id",
                    connection);
                updateCmd.Parameters.AddWithValue("rideId", rideRequestId);

                var clientIdObj = await updateCmd.ExecuteScalarAsync();
                if (clientIdObj == null)
                {
                    return (false, null, null);
                }

                var clientId = (Guid)clientIdObj;

                // Get Telegram user ID
                await using var getTgCmd = new NpgsqlCommand(
                    "SELECT telegram_user_id FROM taxi_service.clients WHERE client_id = @clientId",
                    connection);
                getTgCmd.Parameters.AddWithValue("clientId", clientId);

                var tgUserIdObj = await getTgCmd.ExecuteScalarAsync();
                var telegramUserId = tgUserIdObj as long?;

                // Insert driver assignment
                await using var assignCmd = new NpgsqlCommand(
                    @"INSERT INTO taxi_service.driver_assignments (ride_request_id, driver_id, assigned_at)
                      VALUES (@rideId, @driverId, now())",
                    connection);
                assignCmd.Parameters.AddWithValue("rideId", rideRequestId);
                assignCmd.Parameters.AddWithValue("driverId", driverId);
                await assignCmd.ExecuteNonQueryAsync();
                
                // Notify listeners (операторское приложение само слушает, но при назначении тоже шлём сигнал)
                await using (var notifyCmd = new NpgsqlCommand(
                                 "SELECT pg_notify('ride_updates', 'driver_assigned')",
                                 connection))
                {
                    await notifyCmd.ExecuteNonQueryAsync();
                }

                return (true, rideRequestId, telegramUserId);
            }
            catch (Exception)
            {
                return (false, null, null);
            }
        }

        /// <summary>
        /// Get driver info by ID
        /// </summary>
        public async Task<(string name, string phone)?> GetDriverInfoAsync(Guid driverId)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();

                await using var cmd = new NpgsqlCommand(
                    "SELECT full_name, phone FROM taxi_service.drivers WHERE driver_id = @driverId",
                    connection);
                cmd.Parameters.AddWithValue("driverId", driverId);

                await using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    return (reader.GetString(0), reader.GetString(1));
                }
            }
            catch (Exception)
            {
                // swallow or log elsewhere
            }

            return null;
        }

        /// <summary>
        /// Get driver car info by ID (make, plate number)
        /// </summary>
        public async Task<(string carMake, string plateNumber)?> GetDriverCarInfoAsync(Guid driverId)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();

                await using var cmd = new NpgsqlCommand(
                    "SELECT COALESCE(car_make, ''), COALESCE(plate_number, '') FROM taxi_service.drivers WHERE driver_id = @driverId",
                    connection);
                cmd.Parameters.AddWithValue("driverId", driverId);

                await using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    var carMake = reader.IsDBNull(0) ? "" : reader.GetString(0);
                    var plateNumber = reader.IsDBNull(1) ? "" : reader.GetString(1);
                    return (carMake, plateNumber);
                }
            }
            catch (Exception)
            {
                // swallow or log elsewhere
            }

            return null;
        }

        /// <summary>
        /// Get ride info including coordinates for time calculation
        /// </summary>
        public async Task<(decimal? pickupLat, decimal? pickupLon, decimal? dropoffLat, decimal? dropoffLon, int? estimatedTimeMinutes)?> GetRideInfoAsync(Guid rideId)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();

                await using var cmd = new NpgsqlCommand(
                    @"SELECT pickup_latitude, pickup_longitude, dropoff_latitude, dropoff_longitude
                      FROM taxi_service.ride_requests 
                      WHERE ride_request_id = @rideId",
                    connection);
                cmd.Parameters.AddWithValue("rideId", rideId);

                await using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    decimal? pickupLat = reader.IsDBNull(0) ? null : reader.GetDecimal(0);
                    decimal? pickupLon = reader.IsDBNull(1) ? null : reader.GetDecimal(1);
                    decimal? dropoffLat = reader.IsDBNull(2) ? null : reader.GetDecimal(2);
                    decimal? dropoffLon = reader.IsDBNull(3) ? null : reader.GetDecimal(3);

                    // Рассчитываем время на основе координат
                    int? estimatedTime = null;
                    if (pickupLat.HasValue && pickupLon.HasValue && dropoffLat.HasValue && dropoffLon.HasValue)
                    {
                        estimatedTime = CalculateEstimatedTime(
                            pickupLat.Value, pickupLon.Value, dropoffLat.Value, dropoffLon.Value);
                    }

                    return (pickupLat, pickupLon, dropoffLat, dropoffLon, estimatedTime);
                }
            }
            catch (Exception)
            {
                // swallow or log elsewhere
            }

            return null;
        }

        /// <summary>
        /// Calculate estimated time in minutes using Haversine formula
        /// </summary>
        private int CalculateEstimatedTime(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
        {
            const double R = 6371; // Earth radius in km
            var dLat = (double)(lat2 - lat1) * Math.PI / 180.0;
            var dLon = (double)(lon2 - lon1) * Math.PI / 180.0;
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos((double)lat1 * Math.PI / 180.0) * Math.Cos((double)lat2 * Math.PI / 180.0) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            var distance = R * c; // Distance in km

            // Средняя скорость в городе ~40 км/ч, добавляем 5 минут на ожидание
            var timeInHours = distance / 40.0;
            var timeInMinutes = (int)Math.Ceiling(timeInHours * 60) + 5;

            return Math.Max(timeInMinutes, 10); // Минимум 10 минут
        }

        /// <summary>
        /// Cancel ride request by operator
        /// </summary>
        public async Task<(bool success, long? telegramUserId)> CancelRideByOperatorAsync(Guid rideRequestId)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();

                // Get client's telegram ID before cancelling
                await using var getTgCmd = new NpgsqlCommand(
                    @"SELECT c.telegram_user_id
                      FROM taxi_service.ride_requests r
                      JOIN taxi_service.clients c ON r.client_id = c.client_id
                      WHERE r.ride_request_id = @rideId",
                    connection);
                getTgCmd.Parameters.AddWithValue("rideId", rideRequestId);

                var tgUserIdObj = await getTgCmd.ExecuteScalarAsync();
                var telegramUserId = tgUserIdObj as long?;

                // Cancel ride
                await using var cancelCmd = new NpgsqlCommand(
                    @"UPDATE taxi_service.ride_requests 
                      SET status = 'cancelled', cancelled_at = now()
                      WHERE ride_request_id = @rideId 
                        AND status NOT IN ('completed', 'cancelled')
                      RETURNING ride_request_id",
                    connection);
                cancelCmd.Parameters.AddWithValue("rideId", rideRequestId);

                var result = await cancelCmd.ExecuteScalarAsync();
                if (result != null)
                {
                    // Notify listeners
                    await using (var notifyCmd = new NpgsqlCommand(
                                     "SELECT pg_notify('ride_updates', 'cancel_ride')",
                                     connection))
                    {
                        await notifyCmd.ExecuteNonQueryAsync();
                    }

                    return (true, telegramUserId);
                }

                return (false, telegramUserId);
            }
            catch (Exception)
            {
                return (false, null);
            }
        }

        /// <summary>
        /// Get chat messages for a client
        /// </summary>
        public async Task<List<(string messageBody, string senderRole, DateTime sentAt)>> GetChatMessagesAsync(Guid clientId)
        {
            var messages = new List<(string, string, DateTime)>();

            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                
                // Открываем соединение с таймаутом
                using var openCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await connection.OpenAsync(openCts.Token);

                await using var cmd = new NpgsqlCommand(
                    @"SELECT message_body, sender_role, sent_at
                      FROM taxi_service.chat_messages
                      WHERE client_id = @clientId
                      ORDER BY sent_at ASC
                      LIMIT 100",
                    connection);
                cmd.Parameters.AddWithValue("clientId", clientId);
                cmd.CommandTimeout = 2; // Таймаут 2 секунды

                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    try
                    {
                        messages.Add((
                            reader.GetString(0),
                            reader.GetString(1),
                            reader.GetDateTime(2)
                        ));
                    }
                    catch
                    {
                        // Пропускаем проблемные записи
                        continue;
                    }
                }
            }
            catch
            {
                // Возвращаем пустой список при ошибке
                return new List<(string, string, DateTime)>();
            }

            return messages;
        }

        /// <summary>
        /// Send message from operator to client (saves to DB and sends via Telegram)
        /// </summary>
        public async Task<bool> SendMessageToClientAsync(Guid clientId, string messageText)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                
                // Открываем соединение с таймаутом
                using var openCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await connection.OpenAsync(openCts.Token);

                // Get client's telegram ID and ride request ID
                await using var getInfoCmd = new NpgsqlCommand(
                    @"SELECT c.telegram_user_id, r.ride_request_id
                      FROM taxi_service.clients c
                      LEFT JOIN taxi_service.ride_requests r ON r.client_id = c.client_id 
                        AND r.status NOT IN ('completed', 'cancelled')
                      WHERE c.client_id = @clientId
                      ORDER BY r.requested_at DESC
                      LIMIT 1",
                    connection);
                getInfoCmd.Parameters.AddWithValue("clientId", clientId);
                getInfoCmd.CommandTimeout = 2; // Таймаут 2 секунды

                long? telegramUserId = null;
                Guid? rideRequestId = null;

                await using (var reader = await getInfoCmd.ExecuteReaderAsync())
                {
                    if (await reader.ReadAsync())
                    {
                        telegramUserId = reader.IsDBNull(0) ? null : reader.GetInt64(0);
                        rideRequestId = reader.IsDBNull(1) ? null : reader.GetGuid(1);
                    }
                }

                // Save message to database
                await using var insertCmd = new NpgsqlCommand(
                    @"INSERT INTO taxi_service.chat_messages 
                      (client_id, ride_request_id, sender_role, message_body)
                      VALUES (@clientId, @rideId, 'operator', @message)",
                    connection);
                insertCmd.Parameters.AddWithValue("clientId", clientId);
                insertCmd.Parameters.AddWithValue("rideId", rideRequestId ?? (object)DBNull.Value);
                insertCmd.Parameters.AddWithValue("message", messageText);
                insertCmd.CommandTimeout = 2; // Таймаут 2 секунды
                await insertCmd.ExecuteNonQueryAsync();

                // Send via Telegram if we have telegram user ID
                if (telegramUserId.HasValue)
                {
                    var botToken = "8233820152:AAH844rD1dzAYjIkWpmdqQIQcgMeP2St9qE";
                    var apiUrl = $"https://api.telegram.org/bot{botToken}/sendMessage";

                    using var httpClient = new HttpClient();
                    var payload = new Dictionary<string, string>
                    {
                        { "chat_id", telegramUserId.Value.ToString() },
                        { "text", $"💬 Сообщение от оператора:\n\n{messageText}" }
                    };

                    using var content = new FormUrlEncodedContent(payload);
                    await httpClient.PostAsync(apiUrl, content);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}

