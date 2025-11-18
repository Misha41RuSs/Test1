namespace Test2.Views
{
    public partial class RatingPage : ContentPage
    {
        public string RatingTitle { get; set; }
        private int currentRating = 0;
        private Dictionary<string, int> categoryRatings = new Dictionary<string, int>();

        public RatingPage(string contactName, string contactType)
        {
            InitializeComponent();
            RatingTitle = $"Rate {contactName} ({contactType})";
            BindingContext = this;
        }

        private void OnStarClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is string ratingStr)
            {
                int rating = int.Parse(ratingStr);
                UpdateStars(rating);
                currentRating = rating;
                RatingLabel.Text = $"Rating: {rating}/5 stars";
            }
        }

        private void OnCategoryStarClicked(object sender, EventArgs e)
        {
            if (sender is Button button && button.CommandParameter is string categoryStr)
            {
                string category = categoryStr.Substring(0, categoryStr.Length - 1);
                int rating = int.Parse(categoryStr.Substring(categoryStr.Length - 1));
                
                UpdateCategoryStars(category, rating);
                categoryRatings[category] = rating;
            }
        }

        private void UpdateStars(int rating)
        {
            var stars = new[] { Star1, Star2, Star3, Star4, Star5 };
            
            for (int i = 0; i < stars.Length; i++)
            {
                stars[i].Text = i < rating ? "★" : "☆";
            }
        }

        private void UpdateCategoryStars(string category, int rating)
        {
            var starButtons = new Button[5];
            
            switch (category)
            {
                case "Punct":
                    starButtons = new[] { Punct1, Punct2, Punct3, Punct4, Punct5 };
                    break;
                case "Service":
                    starButtons = new[] { Service1, Service2, Service3, Service4, Service5 };
                    break;
                case "Comm":
                    starButtons = new[] { Comm1, Comm2, Comm3, Comm4, Comm5 };
                    break;
            }

            for (int i = 0; i < starButtons.Length; i++)
            {
                starButtons[i].Text = i < rating ? "★" : "☆";
            }
        }

        private async void OnSubmitRatingClicked(object sender, EventArgs e)
        {
            if (currentRating == 0)
            {
                await DisplayAlert("Rating Required", "Please select an overall rating before submitting.", "OK");
                return;
            }

            string comments = CommentsEditor.Text?.Trim() ?? "";
            
            string message = $"Rating submitted!\n\nOverall: {currentRating}/5 stars\n";
            
            foreach (var category in categoryRatings)
            {
                string categoryName = category.Key switch
                {
                    "Punct" => "Punctuality",
                    "Service" => "Service Quality",
                    "Comm" => "Communication",
                    _ => category.Key
                };
                message += $"{categoryName}: {category.Value}/5 stars\n";
            }
            
            if (!string.IsNullOrEmpty(comments))
            {
                message += $"\nComments: {comments}";
            }

            await DisplayAlert("Rating Submitted", message, "OK");
            await Navigation.PopAsync();
        }
    }
}
