using Npgsql;

namespace TaxiBot.Services
{
    public class DatabaseService
    {
        private readonly string _connectionString;

        public DatabaseService()
        {
            _connectionString = "Host=localhost;Port=6432;Database=taxi_service;Username=taxi_operator;Password=taxi_operator_password;SearchPath=taxi_service";
        }

        /// <summary>
        /// Register or get existing client by Telegram ID
        /// </summary>
        public async Task<Guid> RegisterOrGetClientAsync(long telegramUserId, string? username, string? fullName)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            // Check if client exists
            await using var checkCmd = new NpgsqlCommand(
                "SELECT client_id FROM taxi_service.clients WHERE telegram_user_id = @tgId",
                connection);
            checkCmd.Parameters.AddWithValue("tgId", telegramUserId);

            var existingId = await checkCmd.ExecuteScalarAsync();
            if (existingId != null)
            {
                return (Guid)existingId;
            }

            // Insert new client
            await using var insertCmd = new NpgsqlCommand(
                @"INSERT INTO taxi_service.clients (telegram_user_id, telegram_username, full_name, last_seen_at)
                  VALUES (@tgId, @username, @fullName, now())
                  RETURNING client_id",
                connection);
            insertCmd.Parameters.AddWithValue("tgId", telegramUserId);
            insertCmd.Parameters.AddWithValue("username", username ?? (object)DBNull.Value);
            insertCmd.Parameters.AddWithValue("fullName", fullName ?? (object)DBNull.Value);

            var newId = await insertCmd.ExecuteScalarAsync();
            return (Guid)newId!;
        }

        /// <summary>
        /// Create a new ride request
        /// </summary>
        public async Task<Guid> CreateRideRequestAsync(
            Guid clientId,
            string pickupAddress,
            string? dropoffAddress,
            decimal fareEstimate,
            double? pickupLat = null,
            double? pickupLon = null,
            double? dropoffLat = null,
            double? dropoffLon = null)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var cmd = new NpgsqlCommand(
                @"INSERT INTO taxi_service.ride_requests 
                  (client_id, pickup_address, pickup_latitude, pickup_longitude, 
                   dropoff_address, dropoff_latitude, dropoff_longitude, fare_estimate, status)
                  VALUES (@clientId, @pickup, @pickupLat, @pickupLon, @dropoff, @dropoffLat, @dropoffLon, @fare, 'pending')
                  RETURNING ride_request_id",
                connection);

            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("pickup", pickupAddress);
            cmd.Parameters.AddWithValue("pickupLat", pickupLat ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("pickupLon", pickupLon ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("dropoff", dropoffAddress ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("dropoffLat", dropoffLat ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("dropoffLon", dropoffLon ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("fare", fareEstimate);

            var rideIdObj = await cmd.ExecuteScalarAsync();
            
            if (rideIdObj == null)
            {
                throw new Exception("Не удалось создать заказ: не получен ID заказа из базы данных");
            }

            var rideId = (Guid)rideIdObj;

            // Очищаем старые сообщения чата для этого клиента при создании нового заказа
            try
            {
                await using (var clearChatCmd = new NpgsqlCommand(
                                 @"DELETE FROM taxi_service.chat_messages 
                                   WHERE client_id = @clientId",
                                 connection))
                {
                    clearChatCmd.Parameters.AddWithValue("clientId", clientId);
                    await clearChatCmd.ExecuteNonQueryAsync();
                }
            }
            catch
            {
                // Игнорируем ошибки очистки чата, чтобы не блокировать создание заказа
            }

            // Notify listeners (операторское приложение) об изменениях
            try
            {
                await using (var notifyCmd = new NpgsqlCommand(
                                 "SELECT pg_notify('ride_updates', 'new_ride')",
                                 connection))
                {
                    await notifyCmd.ExecuteNonQueryAsync();
                }
            }
            catch
            {
                // Игнорируем ошибки NOTIFY, чтобы не блокировать создание заказа
            }

            return rideId;
        }

        /// <summary>
        /// Get client's active ride request
        /// </summary>
        public async Task<(Guid? rideId, string status)?> GetActiveRideAsync(Guid clientId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var cmd = new NpgsqlCommand(
                @"SELECT ride_request_id, status 
                  FROM taxi_service.ride_requests 
                  WHERE client_id = @clientId 
                    AND status IN ('pending', 'searching_driver', 'assigned', 'driver_en_route', 'client_on_board')
                  ORDER BY requested_at DESC
                  LIMIT 1",
                connection);
            cmd.Parameters.AddWithValue("clientId", clientId);

            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return (reader.GetGuid(0), reader.GetString(1));
            }
            return null;
        }

        /// <summary>
        /// Update last seen timestamp
        /// </summary>
        public async Task UpdateLastSeenAsync(long telegramUserId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var cmd = new NpgsqlCommand(
                "UPDATE taxi_service.clients SET last_seen_at = now() WHERE telegram_user_id = @tgId",
                connection);
            cmd.Parameters.AddWithValue("tgId", telegramUserId);
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>
        /// Cancel active ride request
        /// </summary>
        public async Task<bool> CancelActiveRideAsync(Guid clientId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var cmd = new NpgsqlCommand(
                @"UPDATE taxi_service.ride_requests 
                  SET status = 'cancelled', cancelled_at = now()
                  WHERE client_id = @clientId 
                    AND status IN ('pending', 'searching_driver', 'assigned', 'driver_en_route', 'client_on_board')
                  RETURNING ride_request_id",
                connection);
            cmd.Parameters.AddWithValue("clientId", clientId);

            var result = await cmd.ExecuteScalarAsync();

            if (result != null)
            {
                await using (var notifyCmd = new NpgsqlCommand(
                                 "SELECT pg_notify('ride_updates', 'cancel_ride')",
                                 connection))
                {
                    await notifyCmd.ExecuteNonQueryAsync();
                }
                return true;
            }

            return false;
        }

        /// <summary>
        /// Get Telegram user ID by ride request ID
        /// </summary>
        public async Task<long?> GetTelegramUserIdByRideAsync(Guid rideRequestId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var cmd = new NpgsqlCommand(
                @"SELECT c.telegram_user_id
                  FROM taxi_service.ride_requests r
                  JOIN taxi_service.clients c ON r.client_id = c.client_id
                  WHERE r.ride_request_id = @rideId",
                connection);
            cmd.Parameters.AddWithValue("rideId", rideRequestId);

            var result = await cmd.ExecuteScalarAsync();
            return result as long?;
        }

        /// <summary>
        /// Complete ride request by client
        /// </summary>
        public async Task<bool> CompleteRideAsync(Guid clientId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            // Используем транзакцию для гарантии атомарности
            await using var transaction = await connection.BeginTransactionAsync();
            try
            {
                await using var cmd = new NpgsqlCommand(
                    @"UPDATE taxi_service.ride_requests 
                      SET status = 'completed', completed_at = now()
                      WHERE client_id = @clientId 
                        AND status IN ('assigned', 'driver_en_route', 'client_on_board', 'searching_driver')
                      RETURNING ride_request_id",
                    connection, transaction);
                cmd.Parameters.AddWithValue("clientId", clientId);

                var result = await cmd.ExecuteScalarAsync();
                if (result != null)
                {
                    // Отправляем NOTIFY в той же транзакции
                    await using (var notifyCmd = new NpgsqlCommand(
                                     "SELECT pg_notify('ride_updates', 'ride_completed')",
                                     connection, transaction))
                    {
                        await notifyCmd.ExecuteNonQueryAsync();
                    }
                    
                    await transaction.CommitAsync();
                    
                    // Дополнительный NOTIFY после коммита для гарантии доставки
                    await using (var notifyCmd2 = new NpgsqlCommand(
                                     "SELECT pg_notify('ride_updates', 'ride_completed')",
                                     connection))
                    {
                        await notifyCmd2.ExecuteNonQueryAsync();
                    }
                    
                    return true;
                }

                await transaction.RollbackAsync();
                return false;
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return false;
            }
        }

        /// <summary>
        /// Save client message to database
        /// </summary>
        public async Task<bool> SaveClientMessageAsync(Guid clientId, string messageText)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();

                // Get active ride request ID if exists
                await using var getRideCmd = new NpgsqlCommand(
                    @"SELECT ride_request_id
                      FROM taxi_service.ride_requests
                      WHERE client_id = @clientId
                        AND status NOT IN ('completed', 'cancelled')
                      ORDER BY requested_at DESC
                      LIMIT 1",
                    connection);
                getRideCmd.Parameters.AddWithValue("clientId", clientId);

                var rideIdObj = await getRideCmd.ExecuteScalarAsync();
                var rideId = rideIdObj as Guid?;

                // Insert message
                await using var insertCmd = new NpgsqlCommand(
                    @"INSERT INTO taxi_service.chat_messages 
                      (client_id, ride_request_id, sender_role, message_body)
                      VALUES (@clientId, @rideId, 'client', @message)",
                    connection);
                insertCmd.Parameters.AddWithValue("clientId", clientId);
                insertCmd.Parameters.AddWithValue("rideId", rideId ?? (object)DBNull.Value);
                insertCmd.Parameters.AddWithValue("message", messageText);
                await insertCmd.ExecuteNonQueryAsync();

                // Notify listeners about new message
                await using (var notifyCmd = new NpgsqlCommand(
                                 "SELECT pg_notify('ride_updates', 'new_message')",
                                 connection))
                {
                    await notifyCmd.ExecuteNonQueryAsync();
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

