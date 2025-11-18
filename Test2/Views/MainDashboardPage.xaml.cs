using System.Collections.ObjectModel;
using Test2.Models;

namespace Test2.Views
{
    public partial class MainDashboardPage : ContentPage
    {
        public ObservableCollection<Client> Clients { get; set; }
        public ObservableCollection<Driver> Drivers { get; set; }

        public MainDashboardPage()
        {
            InitializeComponent();
            BindingContext = this;
            
            InitializeData();
        }

        private void InitializeData()
        {
            // Initialize clients
            Clients = new ObservableCollection<Client>
            {
                new Client { Id = 1, Name = "John Smith", Phone = "+1-555-0101", Status = "Waiting", StatusColor = Colors.Orange },
                new Client { Id = 2, Name = "Sarah Johnson", Phone = "+1-555-0102", Status = "In Ride", StatusColor = Colors.Green },
                new Client { Id = 3, Name = "Mike Wilson", Phone = "+1-555-0103", Status = "Completed", StatusColor = Colors.Blue },
                new Client { Id = 4, Name = "Emily Davis", Phone = "+1-555-0104", Status = "Waiting", StatusColor = Colors.Orange },
                new Client { Id = 5, Name = "David Brown", Phone = "+1-555-0105", Status = "Cancelled", StatusColor = Colors.Red }
            };

            // Initialize drivers
            Drivers = new ObservableCollection<Driver>
            {
                new Driver { Id = 1, Name = "Alex Rodriguez", Phone = "+1-555-0201", Status = "Available", StatusColor = Colors.Green, Rating = 4.8 },
                new Driver { Id = 2, Name = "Maria Garcia", Phone = "+1-555-0202", Status = "Busy", StatusColor = Colors.Red, Rating = 4.9 },
                new Driver { Id = 3, Name = "James Lee", Phone = "+1-555-0203", Status = "Available", StatusColor = Colors.Green, Rating = 4.7 },
                new Driver { Id = 4, Name = "Lisa Chen", Phone = "+1-555-0204", Status = "Offline", StatusColor = Colors.Gray, Rating = 4.6 },
                new Driver { Id = 5, Name = "Robert Taylor", Phone = "+1-555-0205", Status = "Available", StatusColor = Colors.Green, Rating = 4.5 }
            };

            ClientsCollectionView.ItemsSource = Clients;
            DriversCollectionView.ItemsSource = Drivers;
        }

        private async void OnLogoutClicked(object sender, EventArgs e)
        {
            bool result = await DisplayAlert("Logout", "Are you sure you want to logout?", "Yes", "No");
            if (result)
            {
                await Shell.Current.GoToAsync("//LoginPage");
            }
        }

        private async void OnAddClientClicked(object sender, EventArgs e)
        {
            string name = await DisplayPromptAsync("Add Client", "Enter client name:");
            if (!string.IsNullOrEmpty(name))
            {
                string phone = await DisplayPromptAsync("Add Client", "Enter phone number:");
                if (!string.IsNullOrEmpty(phone))
                {
                    var newClient = new Client
                    {
                        Id = Clients.Count + 1,
                        Name = name,
                        Phone = phone,
                        Status = "Waiting",
                        StatusColor = Colors.Orange
                    };
                    Clients.Add(newClient);
                }
            }
        }

        private async void OnAddDriverClicked(object sender, EventArgs e)
        {
            string name = await DisplayPromptAsync("Add Driver", "Enter driver name:");
            if (!string.IsNullOrEmpty(name))
            {
                string phone = await DisplayPromptAsync("Add Driver", "Enter phone number:");
                if (!string.IsNullOrEmpty(phone))
                {
                    var newDriver = new Driver
                    {
                        Id = Drivers.Count + 1,
                        Name = name,
                        Phone = phone,
                        Status = "Available",
                        StatusColor = Colors.Green,
                        Rating = 5.0
                    };
                    Drivers.Add(newDriver);
                }
            }
        }

        private async void OnChatWithClientClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Client client)
            {
                await Navigation.PushAsync(new ChatPage(client.Name, "Client"));
            }
        }

        private async void OnChatWithDriverClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Driver driver)
            {
                await Navigation.PushAsync(new ChatPage(driver.Name, "Driver"));
            }
        }

        private async void OnRateClientClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Client client)
            {
                await Navigation.PushAsync(new RatingPage(client.Name, "Client"));
            }
        }

        private async void OnRateDriverClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is Driver driver)
            {
                await Navigation.PushAsync(new RatingPage(driver.Name, "Driver"));
            }
        }
    }
}
