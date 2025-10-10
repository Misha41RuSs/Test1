using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Exceptions;


namespace TaxiBot
{
    internal class Program
    {
        // Токен бота (потом можно вынести в appsettings.json)
        private static readonly string BotToken = "8233820152:AAH844rD1dzAYjIkWpmdqQIQcgMeP2St9qE";
        private static TelegramBotClient _botClient = null!;

        static async Task Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine("🚕 TaxiBot запускается...");

            _botClient = new TelegramBotClient(BotToken);

            using var cts = new CancellationTokenSource();

            _botClient.StartReceiving(
                HandleUpdateAsync,
                HandleErrorAsync,
                new Telegram.Bot.Polling.ReceiverOptions
                {
                    AllowedUpdates = Array.Empty<UpdateType>()
                },
                cancellationToken: cts.Token
            );

            var me = await _botClient.GetMeAsync();
            Console.WriteLine($"✅ Бот @{me.Username} запущен и готов к работе!");
            Console.WriteLine("Нажмите Ctrl+C для выхода.");

            await Task.Delay(-1, cts.Token); // держим процесс живым
        }

        // Обработка входящих сообщений
        private static async Task HandleUpdateAsync(ITelegramBotClient bot, 
            Update update, CancellationToken token)
        {
            if (update.Message is not { Text: { } messageText }) return;

            var chatId = update.Message.Chat.Id;
            Console.WriteLine($"📩 Сообщение от {chatId}: {messageText}");

            string responseText = messageText.ToLower() switch
            {
                "/start" => "👋 Привет! Я бот службы такси. Напиши адрес, откуда тебя забрать.",
                _ => $"Вы написали: {messageText}"
            };

            await bot.SendTextMessageAsync(
                chatId: chatId,
                text: responseText,
                cancellationToken: token
            );
        }

        // Обработка ошибок
        private static Task HandleErrorAsync(ITelegramBotClient bot, Exception exception, CancellationToken token)
        {
            Console.WriteLine($"❌ Ошибка: {exception.Message}");
            return Task.CompletedTask;
        }
    }
}
