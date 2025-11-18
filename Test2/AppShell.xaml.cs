using Test2.Views;

namespace Test2
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();
            
            // Register routes for modal pages
            Routing.RegisterRoute("ChatPage", typeof(ChatPage));
            Routing.RegisterRoute("RatingPage", typeof(RatingPage));
        }
    }
}
