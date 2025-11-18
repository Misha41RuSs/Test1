using System.ComponentModel;

namespace Test2.Views
{
    public partial class LoginPage : ContentPage
    {
        public LoginPage()
        {
            InitializeComponent();
        }

        private async void OnLoginClicked(object sender, EventArgs e)
        {
            string username = UsernameEntry.Text?.Trim() ?? string.Empty;
            string password = PasswordEntry.Text?.Trim() ?? string.Empty;

            // Simple validation
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
            {
                ShowError("Please enter both username and password");
                return;
            }

            // Check credentials (login: login, password: pass)
            if (username == "login" && password == "pass")
            {
                // Hide error message
                ErrorMessage.IsVisible = false;
                
                try
                {
                    // Navigate to main dashboard using Shell
                    await Shell.Current.GoToAsync("//MainDashboard");
                }
                catch (Exception ex)
                {
                    ShowError($"Navigation error: {ex.Message}");
                }
            }
            else
            {
                ShowError("Invalid username or password");
            }
        }

        private void ShowError(string message)
        {
            ErrorMessage.Text = message;
            ErrorMessage.IsVisible = true;
        }
    }
}
