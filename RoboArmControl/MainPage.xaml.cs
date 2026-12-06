using Microsoft.Maui.Layouts;
using RoboArmControl.Services;
using RoboArmControl.ViewModels;

namespace RoboArmControl;

public partial class MainPage : ContentPage
{
    const double WideWidth = 900;
    const double TwoCardsWidth = 1100;
    const double JointGap = 12;

    bool? _wide;
    bool? _large;

    public MainPage()
    {
        InitializeComponent();
        BindingContext = new ArmViewModel(new BleTerminalService());
        SizeChanged += (s, e) => ApplyLayout();
    }

    void ApplyLayout()
    {
        if (Width <= 0) return;

        bool wide = Width >= WideWidth;
        if (_wide != wide)
        {
            _wide = wide;
            Root.ColumnDefinitions.Clear();
            Root.RowDefinitions.Clear();

            if (wide)
            {
                Root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
                Root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.6, GridUnitType.Star)));
                Root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Place(Header, 0, 0, 2);
                Place(LeftPanel, 1, 0, 1);
                Place(RightPanel, 1, 1, 1);
            }
            else
            {
                Root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
                Root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Place(Header, 0, 0, 1);
                Place(LeftPanel, 1, 0, 1);
                Place(RightPanel, 2, 0, 1);
            }
        }

        bool twoCards = Width >= TwoCardsWidth;
        if (_large != twoCards)
        {
            _large = twoCards;
            ApplySizes(twoCards);
        }

        foreach (var child in JointsFlex.Children)
        {
            if (child is not View card) continue;
            FlexLayout.SetBasis(card, new FlexBasis(twoCards ? 0.45f : 1f, true));
            FlexLayout.SetGrow(card, 1);
            card.Margin = twoCards ? new Thickness(JointGap / 2, 5) : new Thickness(0, 5);
        }
    }

    void ApplySizes(bool large)
    {
        Root.MaximumWidthRequest = large ? 1500 : 1200;
        Root.Padding = large ? new Thickness(40, 32) : new Thickness(24);

        Resources["TitleSize"] = large ? 40d : 30d;
        Resources["StatusSize"] = large ? 18d : 15d;
        Resources["CardTitleSize"] = large ? 22d : 17d;
        Resources["CaptionSize"] = large ? 15d : 13d;
        Resources["SmallSize"] = large ? 13d : 11d;
        Resources["ValueSize"] = large ? 30d : 20d;
        Resources["ButtonHeight"] = large ? 64d : 50d;
        Resources["ButtonFont"] = large ? 18d : 14d;
        Resources["RoundSize"] = large ? 54d : 40d;
        Resources["RoundCorner"] = large ? 27 : 20;
        Resources["RoundFont"] = large ? 26d : 20d;
        Resources["JointMinHeight"] = large ? 230d : 0d;
        Resources["CardPadding"] = large ? new Thickness(28, 24) : new Thickness(18, 14);
        Resources["RangePadding"] = large ? new Thickness(66, 0) : new Thickness(50, 0);
    }

    static void Place(View view, int row, int column, int columnSpan)
    {
        Grid.SetRow(view, row);
        Grid.SetColumn(view, column);
        Grid.SetColumnSpan(view, columnSpan);
    }
}
