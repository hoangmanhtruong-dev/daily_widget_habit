using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages.Habits;

/// <summary>Thanh công cụ hợp nhất tự xuống dòng: Active/Archived, Cards/Matrix, Tìm kiếm, Giờ, Lĩnh vực, Thẻ (Tag), Sắp xếp.</summary>
public sealed class HabitsToolbar : UserControl
{
    private readonly HabitsViewModel _vm;
    private readonly Button _activeBtn;
    private readonly Button _archivedBtn;
    private readonly Button _cardsBtn;
    private readonly Button _matrixBtn;
    private readonly TextBox _searchBox;
    private readonly ComboBox _timeBox;
    private readonly ComboBox _areaBox;
    private readonly Button _manageAreasBtn;
    private readonly ComboBox _tagBox;
    private readonly ComboBox _sortBox;
    private readonly HashSet<string> _knownTags = new(StringComparer.OrdinalIgnoreCase);
    private bool _syncing;
    private bool _matrixView;
    private string? _selectedTag;

    public HabitsToolbar(HabitsViewModel vm)
    {
        _vm = vm;
        IsTabStop = false;

        _activeBtn = MakeSegmentButton();
        _activeBtn.Click += (_, _) =>
        {
            if (_vm.ShowArchived)
            {
                _vm.ShowArchived = false;
            }
            Refresh();
            ViewModeChanged?.Invoke(this, _matrixView);
        };

        _archivedBtn = MakeSegmentButton();
        _archivedBtn.Click += (_, _) =>
        {
            if (!_vm.ShowArchived)
            {
                _vm.ShowArchived = true;
            }
            Refresh();
            ViewModeChanged?.Invoke(this, _matrixView);
        };

        _cardsBtn = MakeSegmentButton();
        _cardsBtn.Click += (_, _) =>
        {
            _matrixView = false;
            Refresh();
            ViewModeChanged?.Invoke(this, false);
        };

        _matrixBtn = MakeSegmentButton();
        _matrixBtn.Click += (_, _) =>
        {
            _matrixView = true;
            Refresh();
            ViewModeChanged?.Invoke(this, true);
        };

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        tabs.Children.Add(_activeBtn);
        tabs.Children.Add(_archivedBtn);
        var tabsContainer = new Border
        {
            Style = (Style)Application.Current.Resources["SubHubSegmentedBar"],
            VerticalAlignment = VerticalAlignment.Center,
            Child = tabs
        };

        var views = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        views.Children.Add(_cardsBtn);
        views.Children.Add(_matrixBtn);
        var viewsContainer = new Border
        {
            Style = (Style)Application.Current.Resources["SubHubSegmentedBar"],
            VerticalAlignment = VerticalAlignment.Center,
            Child = views
        };

        _searchBox = new TextBox
        {
            MinWidth = 176,
            Width = 216,
            MaxLength = 60,
            VerticalAlignment = VerticalAlignment.Center
        };
        _searchBox.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _vm.SearchQuery = _searchBox.Text ?? string.Empty;
            }
        };

        _timeBox = new ComboBox { MinWidth = 128, VerticalAlignment = VerticalAlignment.Center };
        _timeBox.SelectionChanged += (_, _) =>
        {
            if (_syncing || _timeBox.SelectedIndex < 0)
            {
                return;
            }

            _vm.TimeFilter = _timeBox.SelectedIndex switch
            {
                1 => TimeOfDay.Morning,
                2 => TimeOfDay.Afternoon,
                3 => TimeOfDay.Evening,
                4 => TimeOfDay.Anytime,
                _ => null
            };
        };

        _areaBox = new ComboBox { MinWidth = 136, VerticalAlignment = VerticalAlignment.Center };
        _areaBox.SelectionChanged += (_, _) =>
        {
            if (_syncing || _areaBox.SelectedIndex < 0)
            {
                return;
            }

            _vm.AreaFilterId = _areaBox.SelectedIndex == 0 || _areaBox.SelectedIndex - 1 >= _vm.Areas.Count
                ? null
                : _vm.Areas[_areaBox.SelectedIndex - 1].Id;
        };

        _manageAreasBtn = new Button
        {
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(10, 6, 10, 6),
            MinHeight = 32,
            VerticalAlignment = VerticalAlignment.Center,
            Content = new FontIcon { Glyph = "\uE8EC", FontSize = 13 }
        };
        _manageAreasBtn.Click += (_, _) => ManageAreasRequested?.Invoke(this, EventArgs.Empty);

        var areaGroup = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        areaGroup.Children.Add(_areaBox);
        areaGroup.Children.Add(_manageAreasBtn);

        _tagBox = new ComboBox { MinWidth = 118, VerticalAlignment = VerticalAlignment.Center };
        _tagBox.SelectionChanged += (_, _) =>
        {
            if (_syncing || _tagBox.SelectedIndex < 0)
            {
                return;
            }

            _selectedTag = _tagBox.SelectedIndex == 0
                ? null
                : _tagBox.SelectedItem as string;
            TagFilterChanged?.Invoke(this, _selectedTag);
        };

        _sortBox = new ComboBox { MinWidth = 142, VerticalAlignment = VerticalAlignment.Center };
        _sortBox.SelectionChanged += (_, _) =>
        {
            if (_syncing || _sortBox.SelectedIndex < 0)
            {
                return;
            }

            _vm.SortMode = (HabitsSortMode)_sortBox.SelectedIndex;
        };

        var wrap = new Controls.WrapPanel
        {
            HorizontalSpacing = 8,
            VerticalSpacing = 8
        };
        wrap.Children.Add(tabsContainer);
        wrap.Children.Add(viewsContainer);
        wrap.Children.Add(_searchBox);
        wrap.Children.Add(_timeBox);
        wrap.Children.Add(areaGroup);
        wrap.Children.Add(_tagBox);
        wrap.Children.Add(_sortBox);

        Content = new Border
        {
            Style = (Style)Application.Current.Resources["BentoModuleBorder"],
            Padding = new Thickness(12, 10, 12, 10),
            Child = wrap
        };

        Refresh();
    }

    public bool IsMatrixView
    {
        get => _matrixView;
        set
        {
            _matrixView = value;
            Refresh();
        }
    }

    public string? SelectedTag
    {
        get => _selectedTag;
        set
        {
            _selectedTag = string.IsNullOrWhiteSpace(value) ? null : value;
            Refresh();
            TagFilterChanged?.Invoke(this, _selectedTag);
        }
    }

    public event EventHandler<bool>? ViewModeChanged;

    public event EventHandler<string?>? TagFilterChanged;

    public event EventHandler? ManageAreasRequested;

    public void Refresh()
    {
        _syncing = true;
        try
        {
            var activeText = Ui.T("habits.filter.active");
            var archivedText = _vm.ArchivedCount > 0
                ? $"{Ui.T("habits.filter.archived")} · {_vm.ArchivedCount}"
                : Ui.T("habits.filter.archived");
            _activeBtn.Content = activeText;
            _archivedBtn.Content = archivedText;
            AutomationProperties.SetName(_activeBtn, activeText);
            AutomationProperties.SetName(_archivedBtn, archivedText);
            ApplySegmentVisual(_activeBtn, isActive: !_vm.ShowArchived);
            ApplySegmentVisual(_archivedBtn, isActive: _vm.ShowArchived);

            var cardsText = Ui.T("habits.view.cards");
            var matrixText = Ui.T("habits.view.matrix");
            _cardsBtn.Content = cardsText;
            _matrixBtn.Content = matrixText;
            AutomationProperties.SetName(_cardsBtn, cardsText);
            AutomationProperties.SetName(_matrixBtn, matrixText);
            _matrixBtn.IsEnabled = true;
            ApplySegmentVisual(_cardsBtn, isActive: !_matrixView);
            ApplySegmentVisual(_matrixBtn, isActive: _matrixView);

            var searchPlaceholder = Ui.T("habits.search.placeholder");
            _searchBox.PlaceholderText = searchPlaceholder;
            AutomationProperties.SetName(_searchBox, searchPlaceholder);
            if (_searchBox.Text != _vm.SearchQuery)
            {
                _searchBox.Text = _vm.SearchQuery;
            }

            _timeBox.Items.Clear();
            _timeBox.Items.Add(Ui.T("habits.filter.allTimes"));
            _timeBox.Items.Add(Ui.GroupTitle(TimeOfDay.Morning));
            _timeBox.Items.Add(Ui.GroupTitle(TimeOfDay.Afternoon));
            _timeBox.Items.Add(Ui.GroupTitle(TimeOfDay.Evening));
            _timeBox.Items.Add(Ui.GroupTitle(TimeOfDay.Anytime));
            _timeBox.SelectedIndex = _vm.TimeFilter switch
            {
                TimeOfDay.Morning => 1,
                TimeOfDay.Afternoon => 2,
                TimeOfDay.Evening => 3,
                TimeOfDay.Anytime => 4,
                _ => 0
            };
            AutomationProperties.SetName(_timeBox, Ui.T("habits.filter.allTimes"));

            _areaBox.Items.Clear();
            _areaBox.Items.Add(Ui.T("habits.filter.allAreas"));
            var selectedAreaIdx = 0;
            for (var i = 0; i < _vm.Areas.Count; i++)
            {
                var a = _vm.Areas[i];
                _areaBox.Items.Add(a.Name);
                if (_vm.AreaFilterId == a.Id)
                {
                    selectedAreaIdx = i + 1;
                }
            }
            _areaBox.SelectedIndex = selectedAreaIdx;
            AutomationProperties.SetName(_areaBox, Ui.T("habits.filter.allAreas"));

            var manageLabel = Ui.T("area.manage");
            AutomationProperties.SetName(_manageAreasBtn, manageLabel);
            ToolTipService.SetToolTip(_manageAreasBtn, manageLabel);

            foreach (var item in _vm.Items)
            {
                foreach (var tag in item.Habit.Tags)
                {
                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        _knownTags.Add(tag.Trim());
                    }
                }
            }

            _tagBox.Items.Clear();
            var allTagsLabel = Ui.Loc.Language == "vi" ? "Tất cả thẻ" : "All tags";
            _tagBox.Items.Add(allTagsLabel);
            var orderedTags = _knownTags.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();
            var selectedTagIdx = 0;
            for (var i = 0; i < orderedTags.Count; i++)
            {
                _tagBox.Items.Add(orderedTags[i]);
                if (_selectedTag is not null && string.Equals(_selectedTag, orderedTags[i], StringComparison.OrdinalIgnoreCase))
                {
                    selectedTagIdx = i + 1;
                }
            }
            if (selectedTagIdx == 0 && _selectedTag is not null)
            {
                _selectedTag = null;
            }
            _tagBox.SelectedIndex = selectedTagIdx;
            AutomationProperties.SetName(_tagBox, Ui.T("editor.tags"));

            _sortBox.Items.Clear();
            _sortBox.Items.Add(Ui.T("habits.sort.custom"));
            _sortBox.Items.Add(Ui.T("habits.sort.streak"));
            _sortBox.Items.Add(Ui.T("habits.sort.rate"));
            _sortBox.Items.Add(Ui.T("habits.sort.name"));
            _sortBox.SelectedIndex = (int)_vm.SortMode;
            AutomationProperties.SetName(_sortBox, Ui.T("habits.sort.custom"));
        }
        finally
        {
            _syncing = false;
        }
    }

    private static Button MakeSegmentButton() => new()
    {
        CornerRadius = new CornerRadius(7),
        Padding = new Thickness(11, 5, 11, 5),
        MinHeight = 28,
        MinWidth = 0,
        FontSize = 12,
        BorderThickness = new Thickness(1),
        UseSystemFocusVisuals = true
    };

    private static void ApplySegmentVisual(Button button, bool isActive)
    {
        button.Background = isActive
            ? (Brush)Application.Current.Resources["AccentTintBrush"]
            : new SolidColorBrush(Colors.Transparent);
        button.BorderBrush = isActive
            ? (Brush)Application.Current.Resources["BorderActiveBrush"]
            : new SolidColorBrush(Colors.Transparent);
        button.Foreground = (Brush)Application.Current.Resources[isActive ? "AccentBrandBrush" : "TextSecondaryBrush"];
        button.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
    }
}
