using HabitGrid.Presentation.Templates;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HabitGrid.WinUI.Pages.Onboarding;

/// <summary>Bước 2 — Chọn 1–3 chủ đề mục tiêu với lưới thẻ 2 cột đáp ứng, mô tả ngắn, badge chọn và bộ đếm X/3.</summary>
public sealed class GoalsStepView : UserControl
{
    private const double SingleColumnBelow = 380;

    private readonly OnboardingViewModel _vm;
    private readonly TextBlock _titleBlock;
    private readonly TextBlock _hintBlock;
    private readonly Border _counterBadge;
    private readonly TextBlock _counterText;
    private readonly StudioToastControl _limitBar;
    private readonly Grid _cardsGrid;
    private readonly Dictionary<HabitTopic, Button> _cards = [];
    private int _columns = 2;

    public GoalsStepView(OnboardingViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        IsTabStop = false;

        var root = new StackPanel
        {
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerText = new StackPanel { Spacing = 4 };
        _titleBlock = new TextBlock
        {
            Style = ResStyle("PageTitleStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        _hintBlock = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        headerText.Children.Add(_titleBlock);
        headerText.Children.Add(_hintBlock);
        header.Children.Add(headerText);

        _counterText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        };
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(_counterText, FontNumeralAlignment.Tabular);
        _counterBadge = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4, 10, 4),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top,
            Child = _counterText
        };
        Grid.SetColumn(_counterBadge, 1);
        header.Children.Add(_counterBadge);
        root.Children.Add(header);

        _limitBar = new StudioToastControl
        {
            Severity = InfoBarSeverity.Informational,
            IsOpen = false,
            IsClosable = true
        };
        root.Children.Add(_limitBar);

        _cardsGrid = new Grid
        {
            ColumnSpacing = 8,
            RowSpacing = 8,
            Margin = new Thickness(0, 2, 0, 0)
        };
        root.Children.Add(_cardsGrid);

        Content = root;

        SizeChanged += (_, e) =>
        {
            var nextCols = e.NewSize.Width > 0 && e.NewSize.Width < SingleColumnBelow ? 1 : 2;
            if (nextCols != _columns)
            {
                _columns = nextCols;
                RebuildCards();
            }
        };

        Refresh();
    }

    public event EventHandler? StateChanged;

    public void Refresh()
    {
        _titleBlock.Text = Ui.T("onboarding.goals.title");
        _hintBlock.Text = Ui.T("onboarding.goals.hint");
        UpdateCounter();
        RebuildCards();
    }

    private void UpdateCounter()
    {
        var count = _vm.SelectedTopics.Count;
        var hasSelection = count > 0;
        _counterText.Text = Ui.Loc.Format("onboarding.goals.counter", count, OnboardingViewModel.MaxTopics);
        _counterText.Foreground = hasSelection ? ResBrush("AccentBrandBrush") : ResBrush("TextSecondaryBrush");
        _counterBadge.Background = hasSelection ? ResBrush("AccentTintBrush") : ResBrush("Surface1Brush");
        _counterBadge.BorderBrush = hasSelection ? ResBrush("BorderActiveBrush") : ResBrush("BorderSubtleBrush");
    }

    private void RebuildCards()
    {
        _cardsGrid.Children.Clear();
        _cardsGrid.ColumnDefinitions.Clear();
        _cardsGrid.RowDefinitions.Clear();
        _cards.Clear();

        for (var c = 0; c < _columns; c++)
        {
            _cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var topics = OnboardingViewModel.AllTopics;
        var rowCount = (topics.Count + _columns - 1) / _columns;
        for (var r = 0; r < rowCount; r++)
        {
            _cardsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < topics.Count; i++)
        {
            var topic = topics[i];
            var card = BuildTopicCard(topic);
            Grid.SetRow(card, i / _columns);
            Grid.SetColumn(card, i % _columns);
            _cardsGrid.Children.Add(card);
            _cards[topic] = card;
        }
    }

    private Button BuildTopicCard(HabitTopic topic)
    {
        var selected = _vm.SelectedTopics.Contains(topic);
        var title = Ui.TopicTitle(topic);
        var desc = Ui.T($"onboarding.topic.desc.{topic.ToString().ToLowerInvariant()}");

        var content = new Grid { ColumnSpacing = 10 };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        content.Children.Add(new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Background = selected ? ResBrush("AccentBrandBrush") : ResBrush("AccentTintBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = TopicGlyph(topic),
                FontSize = 15,
                Foreground = selected ? ResBrush("OnGradientBrush") : ResBrush("AccentBrandBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        var textStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        textStack.Children.Add(new TextBlock
        {
            Text = desc,
            FontSize = 11.5,
            Foreground = ResBrush("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(textStack, 1);
        content.Children.Add(textStack);

        var checkBadge = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            VerticalAlignment = VerticalAlignment.Top,
            Background = selected ? ResBrush("AccentBrandBrush") : new SolidColorBrush(Colors.Transparent),
            BorderBrush = selected ? ResBrush("AccentBrandBrush") : ResBrush("BorderHoverBrush"),
            BorderThickness = new Thickness(1.5),
            Child = selected
                ? new FontIcon
                {
                    Glyph = "\uE73E",
                    FontSize = 10,
                    Foreground = ResBrush("OnGradientBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
                : null
        };
        Grid.SetColumn(checkBadge, 2);
        content.Children.Add(checkBadge);

        var card = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(12, 10, 10, 10),
            CornerRadius = (CornerRadius)Application.Current.Resources["MacControlRadius"],
            Background = selected ? ResBrush("AccentTintBrush") : ResBrush("CanvasBrush"),
            BorderBrush = selected ? ResBrush("AccentBrandBrush") : ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(1)
        };
        AutomationProperties.SetName(card, $"{title}. {desc}");

        card.Click += (_, _) =>
        {
            if (!_vm.ToggleTopic(topic))
            {
                _limitBar.Message = Ui.T("onboarding.limit.topics");
                _limitBar.IsOpen = true;
                return;
            }

            _limitBar.IsOpen = false;
            UpdateCounter();
            RebuildCards();
            if (_cards.TryGetValue(topic, out var updated))
            {
                Motion.SpringPop(updated, 0.95f);
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
        };

        return card;
    }

    internal static string TopicGlyph(HabitTopic topic) => topic switch
    {
        HabitTopic.Study => "\uE736",
        HabitTopic.Health => "\uE95E",
        HabitTopic.Fitness => "\uECAD",
        HabitTopic.Mind => "\uE706",
        HabitTopic.Creative => "\uE790",
        HabitTopic.Work => "\uE821",
        HabitTopic.Home => "\uE80F",
        _ => "\uEA18"
    };

    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
}
