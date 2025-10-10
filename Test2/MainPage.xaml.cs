namespace Test2
{
    public partial class MainPage : ContentPage
    {
        int count = 0;
        bool isGayState = false;
        bool isLost = false;

        public MainPage()
        {
            InitializeComponent();
        }

        private void OnCounterClicked(object sender, EventArgs e)
        {
            if (isGayState && !isLost) 
            {
                if (--count < 0) 
                {
                    CounterBtn.Text = "Богдан это гей! Вы проиграли";
                    isLost = true;
                    gayLabel.Text = "Был Джавист а стал плюсист, стал неровный Богданист\nОнанист и Бесполист, члендрочист и хуйсосист";
                    return;
                }
                CounterBtn.Text = $"Режим Гея! Счет: {count}";
            }
            else if (!isLost)
            {
                count += 2;
                CounterBtn.Text = $"Clicked {count} times";
            }
            SemanticScreenReader.Announce(CounterBtn.Text);
            SemanticScreenReader.Announce(gayLabel.Text);
        }

        private void OnSwitchToggled(object sender, ToggledEventArgs e)
        {
            var switchControl = (Switch)sender;
            switchLabel.Text = switchControl.IsToggled ? "Режим Гея" : "Обычный режим";

            CheckIsGay(sender, e);
        }

        private void CheckIsGay(object sender, EventArgs e) {
            isGayState = isGay.IsToggled;
        }
    }
}
