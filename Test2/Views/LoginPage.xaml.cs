using System.ComponentModel;
using Test2.Services;

namespace Test2.Views
{
    public partial class LoginPage : ContentPage
    {
        private readonly DatabaseService _databaseService;

        public LoginPage()
        {
            InitializeComponent();
            _databaseService = new DatabaseService();
        }

        private async void OnLoginClicked(object sender, EventArgs e)
        {
            string username = UsernameEntry.Text?.Trim() ?? string.Empty;
            string password = PasswordEntry.Text?.Trim() ?? string.Empty;

            // Simple validation
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
            {
                ShowError("Введите имя пользователя и пароль");
                return;
            }

            // Disable button during authentication
            LoginButton.IsEnabled = false;
            LoginButton.Text = "Проверка...";

            try
            {
                // Authenticate against database
                var (success, fullName, role) = await _databaseService.AuthenticateOperatorAsync(username, password);

                if (success)
            {
                // Hide error message
                ErrorMessage.IsVisible = false;
                
                    // Store user info (you can use Preferences or a static service)
                    Preferences.Set("CurrentOperatorName", fullName ?? username);
                    Preferences.Set("CurrentOperatorRole", role ?? "operator");

                    // Navigate to main dashboard
                    await Shell.Current.GoToAsync("//MainDashboard");
                }
                else
                {
                    ShowError("Неверное имя пользователя или пароль");
                }
            }
                catch (Exception ex)
                {
                ShowError($"Ошибка подключения к базе данных: {ex.Message}");
                }
            finally
            {
                // Re-enable button
                LoginButton.IsEnabled = true;
                LoginButton.Text = "Войти в систему";
            }
        }

        private void ShowError(string message)
        {
            ErrorMessage.Text = message;
            ErrorMessage.IsVisible = true;
        }
    }
}
