using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Creation;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.UI;

namespace InstagramDesktop.App.Views;

/// <summary>Makes a post, reel or story. Nothing leaves the PC before the user presses Share.</summary>
public sealed partial class CreatePage : Page, INativePage
{
    // Narrower than this, the tools stand under the picture.
    private const double RoomForBoth = 820;

    // Narrower than this, the buttons at the top get a line of their own.
    private const double RoomForActions = 640;
    private const int MostCollaborators = 5;
    private const int LookSide = 60;

    private static readonly (string Name, double Ratio)[] Shapes =
    [
        ("Original", 0), ("Square 1:1", 1), ("Portrait 4:5", 0.8), ("Tall 3:4", 0.75), ("Wide 16:9", 16.0 / 9), ("Full screen 9:16", CropArea.FullScreen),
    ];

    private static readonly (string Name, Color Color)[] Palette =
    [
        ("White", Color.FromArgb(255, 255, 255, 255)), ("Black", Color.FromArgb(255, 12, 16, 20)), ("Blue", Color.FromArgb(255, 74, 93, 249)),
        ("Green", Color.FromArgb(255, 88, 195, 34)), ("Yellow", Color.FromArgb(255, 253, 203, 92)), ("Orange", Color.FromArgb(255, 253, 141, 50)),
        ("Red", Color.FromArgb(255, 237, 73, 86)), ("Pink", Color.FromArgb(255, 209, 8, 105)), ("Purple", Color.FromArgb(255, 163, 7, 186)),
    ];

    private readonly Publisher _publisher = App.Services.GetRequiredService<Publisher>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly DispatcherTimer _coverTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<string, Slider> _sliders = [];

    // While the tools are filled in, what they report is not the user's doing.
    private bool _isFilling;
    private bool _isUpdatingCover;
    private bool _isReading;
    private StoryText? _text;
    private DraftItem? _looksOf;
    private (double X, double Y)? _tagAt;
    private Draft? _shown;

    public CreatePage()
    {
        InitializeComponent();
        var lists = App.Services.GetRequiredService<InstagramLists>();
        Shape.ItemsSource = Shapes.Select(shape => shape.Name).ToArray();
        Looks.ItemsSource = PictureLook.Presets.Select(preset => CreateLook(preset.Name)).ToArray();
        Colors.ItemsSource = Palette.Select(color => CreateSwatch(color.Name, color.Color)).ToArray();
        Colors.SelectedIndex = 0;
        foreach (var (name, least) in new[] { ("Brightness", -1), ("Contrast", -1), ("Saturation", -1), ("Warmth", -1), ("Fade", 0), ("Vignette", 0) })
        {
            var slider = _sliders[name] = new Slider { Header = name, Minimum = least * 100, Maximum = 100 };
            slider.ValueChanged += OnAdjusted;
            Sliders.Children.Add(slider);
        }

        foreach (var slider in new[] { StartSlider, EndSlider, CoverSlider })
        {
            slider.ThumbToolTipValueConverter = new SecondsConverter();
        }

        async Task<IReadOnlyList<Person>> FindPeopleAsync(string words) => [.. (await lists.SearchAsync(words.TrimStart('@'))).Select(hit => hit.Person).OfType<Person>()];
        Suggest.Attach<Person>(TagBox, nameof(Person.Username), FindPeopleAsync, AddTag);
        Suggest.Attach<Person>(CollaboratorBox, nameof(Person.Username), FindPeopleAsync, AddCollaborator);
        Suggest.Attach<Place>(PlaceBox, nameof(Place.Text), _publisher.FindPlacesAsync, place =>
        {
            Draft.Place = place;
            FillPost();
        });
        _coverTimer.Tick += async (_, _) =>
        {
            _coverTimer.Stop();
            await UpdateCoverAsync();
        };
        Show.WhileLoaded(this, () =>
        {
            _publisher.PropertyChanged += OnPublisherChanged;
            ShowDraft();
        }, () =>
        {
            _publisher.PropertyChanged -= OnPublisherChanged;
            _shown?.Items.CollectionChanged -= OnItemsChanged;
            _shown = null;
        });
        Unloaded += (_, _) => IsOnScreen = false;
    }

    public bool IsOnScreen
    {
        get;
        set
        {
            field = value;
            Crop.IsPlaying = value;
            Story.IsPlaying = value;
        }
    }

    private Draft Draft => _publisher.Draft;

    private DraftItem? Current => Strip.SelectedItem as DraftItem;

    public void GoToTopOrRefresh() => Panel.ChangeView(null, 0, null);

    public bool CloseTop() => false;

    /// <summary>Adds files to the draft. The ones that can't be used are named.</summary>
    internal async Task AddFilesAsync(IReadOnlyList<string> files)
    {
        if (_isReading || _publisher.Progress.Length > 0)
        {
            return;
        }

        _isReading = true;
        var draft = Draft;
        var problem = "";
        foreach (var file in files)
        {
            if (draft.Items.Count == Draft.MostItems)
            {
                problem = $"A post can have up to {Draft.MostItems} photos and videos.";
                break;
            }

            try
            {
                draft.Items.Add(await Pictures.ReadAsync(file));
            }
            catch (InstagramException ex)
            {
                problem = ex.Message;
            }
        }

        _isReading = false;
        if (problem.Length > 0)
        {
            _actions.Report(problem);
        }

        if (Current is null && draft == Draft && draft.Items.Count > 0)
        {
            Strip.SelectedIndex = 0;
        }
    }

    private void OnPublisherChanged(object? sender, PropertyChangedEventArgs e) => ShowDraft();

    private void ShowDraft()
    {
        if (_shown != Draft)
        {
            _shown?.Items.CollectionChanged -= OnItemsChanged;
            _shown = Draft;
            _shown.Items.CollectionChanged += OnItemsChanged;
            Strip.ItemsSource = Draft.Items;
            Kinds.SelectedItem = Draft.IsStory ? StoryKind : PostKind;
            FillPost();
            if (Draft.Items.Count > 0)
            {
                Strip.SelectedIndex = 0;
            }
        }

        ShowState();
    }

    private void ShowState()
    {
        var isBusy = _publisher.Progress.Length > 0;
        var hasItems = Draft.Items.Count > 0;
        Busy.Visibility = Show.When(isBusy);
        BusyText.Text = _publisher.Progress;
        Editor.Visibility = Show.When(hasItems);
        Empty.Visibility = Show.When(!hasItems);
        Hint.Text = Draft.IsStory
            ? "Each photo or video becomes a story of its own. Photos can have words and drawings."
            : "Up to 20 photos and videos make one post. A single video becomes a reel.";
        SavedDrafts.Visibility = Show.When(!hasItems && !isBusy && _publisher.Saved.Count > 0);
        Actions.Visibility = Show.When(hasItems && !isBusy);
        Kinds.IsEnabled = !isBusy;
        AddButton.Visibility = Show.When(Draft.Items.Count < Draft.MostItems);
        Crop.Visibility = Show.When(!Draft.IsStory);
        Story.Visibility = Show.When(Draft.IsStory);
        PostTools.Visibility = Show.When(!Draft.IsStory);
        ArrangeTools();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ShowState();
        FillItem();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var hasRoom = e.NewSize.Width >= RoomForBoth;
        var isOneLine = e.NewSize.Width >= RoomForActions;
        Grid.SetRow(Actions, isOneLine ? 0 : 1);
        Grid.SetColumn(Actions, isOneLine ? 2 : 0);
        Grid.SetColumnSpan(Actions, isOneLine ? 1 : 3);
        Actions.Margin = new Thickness(0, isOneLine ? 0 : 8, 0, 0);
        PanelColumn.Width = new GridLength(hasRoom ? 380 : 0);
        PanelRow.Height = hasRoom ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(Panel, hasRoom ? 1 : 0);
        Grid.SetRow(Panel, hasRoom ? 0 : 1);
        Panel.Padding = new Thickness(hasRoom ? 0 : 24, 0, 0, 0);
    }

    private void OnKindChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        Draft.IsStory = Kinds.SelectedItem == StoryKind;
        ShowState();
        FillItem();
    }

    private void OnItemSelected(object sender, SelectionChangedEventArgs e)
    {
        // Moving one in the row takes it out for a moment.
        if (Current is null && Draft.Items.Count > 0)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (Current is null && Draft.Items.Count > 0)
                {
                    Strip.SelectedIndex = 0;
                }
            });
        }

        _text = null;
        _tagAt = null;
        FillItem();
    }

    private void ArrangeTools()
    {
        var isVideo = Current?.IsVideo == true;
        CropTools.Visibility = Show.When(!Draft.IsStory);
        PhotoTools.Visibility = Show.When(!isVideo);
        VideoTools.Visibility = Show.When(isVideo);
        StoryTools.Visibility = Show.When(Draft.IsStory && !isVideo);
        TextTools.Visibility = Show.When(_text is not null);
        Description.Visibility = Show.When(!Draft.IsStory && !isVideo);
        TagTools.Visibility = Show.When(!Draft.IsStory);
        TagHint.Visibility = Show.When(!isVideo);
    }

    /// <summary>Shows what is set for the selected photo or video.</summary>
    private void FillItem()
    {
        Crop.Item = Draft.IsStory ? null : Current;
        Story.Item = Draft.IsStory ? Current : null;
        ArrangeTools();
        if (Current is not { } item)
        {
            return;
        }

        _isFilling = true;
        Crop.Ratio = Draft.ActualRatio;
        ItemTitle.Text = $"{(item.IsVideo ? "Video" : "Photo")} {Draft.Items.IndexOf(item) + 1} of {Draft.Items.Count}";
        Shape.SelectedIndex = Math.Max(0, Array.FindIndex(Shapes, shape => shape.Ratio == Draft.Ratio));
        ZoomSlider.Value = item.Zoom;
        Looks.SelectedIndex = PictureLook.Presets.ToList().FindIndex(preset => preset.Look == item.Look);
        FillSliders(item.Look);
        ShowLooks(item);
        StartSlider.Maximum = EndSlider.Maximum = CoverSlider.Maximum = Math.Max(item.Seconds, 0.1);
        StartSlider.Value = item.Start;
        EndSlider.Value = item.End;
        CoverSlider.Value = item.Cover;
        SoundSwitch.IsOn = !item.IsMuted;
        Description.Text = item.Description;
        PenSwitch.IsOn = false;
        Story.Pen = null;
        _isFilling = false;
        FillTags();
    }

    private static StackPanel CreateLook(string name)
    {
        var look = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new Border { Width = LookSide, Height = LookSide, CornerRadius = new CornerRadius(6), Child = new Image { Stretch = Stretch.UniformToFill } },
                new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12, Text = name },
            },
        };
        AutomationProperties.SetName(look, name);
        return look;
    }

    /// <summary>Shows the photo itself with each look.</summary>
    private void ShowLooks(DraftItem item)
    {
        if (item.IsVideo || item == _looksOf)
        {
            return;
        }

        _looksOf = item;
        foreach (var (look, sample) in ((StackPanel[])Looks.ItemsSource).Zip(Pictures.Samples(item, LookSide * 2)))
        {
            ((Image)((Border)look.Children[0]).Child).Source = sample;
        }
    }

    private void FillSliders(PictureLook look)
    {
        _sliders["Brightness"].Value = look.Brightness * 100;
        _sliders["Contrast"].Value = look.Contrast * 100;
        _sliders["Saturation"].Value = look.Saturation * 100;
        _sliders["Warmth"].Value = look.Warmth * 100;
        _sliders["Fade"].Value = look.Fade * 100;
        _sliders["Vignette"].Value = look.Vignette * 100;
    }

    /// <summary>Shows what is set for the whole post.</summary>
    private void FillPost()
    {
        if (Caption.Text != Draft.Caption)
        {
            Caption.Text = Draft.Caption;
        }

        HideLikes.IsChecked = Draft.HidesLikes;
        NoComments.IsChecked = Draft.DisablesComments;
        AiLabel.IsChecked = Draft.IsAi;
        PlaceList.Children.Clear();
        PlaceBox.Visibility = Show.When(Draft.Place is null);
        if (Draft.Place is { } place)
        {
            PlaceList.Children.Add(CreateRow(place.Text, () => Draft.Place = null, FillPost));
        }

        CollaboratorList.Children.Clear();
        CollaboratorBox.Visibility = Show.When(Draft.Collaborators.Count < MostCollaborators);
        foreach (var person in Draft.Collaborators)
        {
            CollaboratorList.Children.Add(CreateRow(person.Username, () => Draft.Collaborators.Remove(person), FillPost));
        }
    }

    private void FillTags()
    {
        TagList.Children.Clear();
        foreach (var tag in Current?.Tags ?? [])
        {
            TagList.Children.Add(CreateRow(tag.Person.Username, () => Current?.Tags.Remove(tag), FillTags));
        }

        Crop.ShowTags();
    }

    private static Grid CreateRow(string text, Action remove, Action refill)
    {
        var button = new Button { HorizontalAlignment = HorizontalAlignment.Right, Content = new FontIcon { FontSize = 12, Glyph = "\uE711" }, Style = (Style)Application.Current.Resources["IconButtonStyle"] };
        AutomationProperties.SetName(button, $"Remove {text}");
        button.Click += (_, _) =>
        {
            remove();
            refill();
        };
        return new Grid { Children = { new TextBlock { Margin = new Thickness(0, 0, 48, 0), VerticalAlignment = VerticalAlignment.Center, Text = text, TextTrimming = TextTrimming.CharacterEllipsis }, button } };
    }

    private static Ellipse CreateSwatch(string name, Color color)
    {
        var swatch = new Ellipse { Width = 24, Height = 24, Fill = new SolidColorBrush(color), Stroke = new SolidColorBrush(Microsoft.UI.Colors.Gray), StrokeThickness = 1 };
        AutomationProperties.SetName(swatch, name);
        ToolTipService.SetToolTip(swatch, name);
        return swatch;
    }

    private void AddTag(Person person)
    {
        if (Current is { } item && item.Tags.All(tag => tag.Person.Id != person.Id))
        {
            var (x, y) = _tagAt ?? (0.5, 0.5);
            item.Tags.Add(new PersonTag(person, x, y));
            _tagAt = null;
            FillTags();
        }
    }

    private void AddCollaborator(Person person)
    {
        if (Draft.Collaborators.Count < MostCollaborators && Draft.Collaborators.All(other => other.Id != person.Id))
        {
            Draft.Collaborators.Add(person);
            FillPost();
        }
    }

    private void OnPicturePressed(double x, double y)
    {
        if (Current is { IsVideo: false })
        {
            _tagAt = (x, y);
            TagBox.Focus(FocusState.Programmatic);
        }
    }

    private void OnCropMoved()
    {
        if (Current is { } item)
        {
            _isFilling = true;
            ZoomSlider.Value = item.Zoom;
            _isFilling = false;
            if (item is { IsVideo: false, Look.Vignette: > 0 })
            {
                UpdatePhoto(item);
            }
        }
    }

    private void OnShapeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isFilling || Shape.SelectedIndex < 0)
        {
            return;
        }

        Draft.Ratio = Shapes[Shape.SelectedIndex].Ratio;
        if (Draft.Ratio == CropArea.FullScreen && Draft.Items is not [{ IsVideo: true }])
        {
            // Instagram takes this shape for a reel only.
            _actions.Report("Full screen is for a single video. This post stays at 3:4.");
            Draft.Ratio = CropArea.Tallest;
            FillItem();
            return;
        }

        Crop.Ratio = Draft.ActualRatio;
    }

    private void OnZoomChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isFilling)
        {
            Current?.Zoom = e.NewValue;
        }
    }

    private void OnLookChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isFilling && Looks.SelectedIndex >= 0 && Current is { } item)
        {
            item.Look = PictureLook.Presets[Looks.SelectedIndex].Look;
            _isFilling = true;
            FillSliders(item.Look);
            _isFilling = false;
            UpdatePhoto(item);
        }
    }

    private void OnAdjusted(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isFilling && Current is { } item)
        {
            double Of(string name) => _sliders[name].Value / 100;
            item.Look = new(Of("Brightness"), Of("Contrast"), Of("Saturation"), Of("Warmth"), Of("Fade"), Of("Vignette"));
            _isFilling = true;
            Looks.SelectedIndex = PictureLook.Presets.ToList().FindIndex(preset => preset.Look == item.Look);
            _isFilling = false;
            UpdatePhoto(item);
        }
    }

    private void UpdatePhoto(DraftItem item)
    {
        Pictures.UpdatePhoto(item, Draft.IsStory ? (double)item.Width / item.Height : Draft.ActualRatio);
        if (Draft.IsStory)
        {
            Story.ShowAll();
        }
    }

    private void OnStartChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isFilling && Current is { } item)
        {
            // At least one second stays.
            item.Start = Math.Min(e.NewValue, Math.Max(0, item.End - 1));
            StartSlider.Value = item.Start;
            Crop.Seek(item.Start);
        }
    }

    private void OnEndChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isFilling && Current is { } item)
        {
            item.End = Math.Max(e.NewValue, Math.Min(item.Seconds, item.Start + 1));
            EndSlider.Value = item.End;
            Crop.Seek(Math.Max(item.Start, item.End - 1));
        }
    }

    private void OnCoverChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isFilling && Current is { } item)
        {
            item.Cover = e.NewValue;
            Crop.Seek(item.Cover);
            _coverTimer.Stop();
            _coverTimer.Start();
        }
    }

    private async Task UpdateCoverAsync()
    {
        if (_isUpdatingCover || Current is not { IsVideo: true } item)
        {
            return;
        }

        _isUpdatingCover = true;
        try
        {
            double shown;
            do
            {
                shown = item.Cover;
                await Pictures.UpdateCoverAsync(item);
            }
            while (shown != item.Cover);
        }
        catch (Exception ex) when (ex is COMException or IOException)
        {
            _actions.Report("This moment can't be the cover.");
        }

        _isUpdatingCover = false;
    }

    private void OnSoundToggled(object sender, RoutedEventArgs e)
    {
        if (!_isFilling)
        {
            Current?.IsMuted = !SoundSwitch.IsOn;
            Crop.ShowSound();
            Story.ShowSound();
        }
    }

    private void OnDescriptionChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isFilling)
        {
            Current?.Description = Description.Text.Trim();
        }
    }

    private void OnCaptionChanged(object sender, TextChangedEventArgs e)
    {
        Draft.Caption = Caption.Text.ReplaceLineEndings("\n");
        CaptionLeft.Text = $"{Caption.Text.Length:N0} of {Caption.MaxLength:N0}";
    }

    private void OnEmojiClick(object sender, RoutedEventArgs e) => EmojiPicker.Open(EmojiButton, emoji =>
    {
        var at = Caption.SelectionStart;
        Caption.Text = Caption.Text.Insert(at, emoji);
        Caption.SelectionStart = at + emoji.Length;
        Caption.Focus(FocusState.Programmatic);
    });

    private void OnOptionClick(object sender, RoutedEventArgs e)
    {
        Draft.HidesLikes = HideLikes.IsChecked == true;
        Draft.DisablesComments = NoComments.IsChecked == true;
        Draft.IsAi = AiLabel.IsChecked == true;
    }

    private Color ChosenColor => Palette[Math.Max(0, Colors.SelectedIndex)].Color;

    private void OnAddTextClick(object sender, RoutedEventArgs e)
    {
        if (Current is { } item)
        {
            // The next ones stand under the first.
            var text = new StoryText { Text = "Your words", Color = ChosenColor, Y = Math.Min(1680, 600 + (item.Texts.Count * 210)) };
            item.Texts.Add(text);
            Story.ShowText(text);
            OnTextPicked(text);
            TextBoxForStory.Focus(FocusState.Programmatic);
            TextBoxForStory.SelectAll();
        }
    }

    private void OnTextPicked(StoryText text)
    {
        _text = text;
        _isFilling = true;
        TextBoxForStory.Text = text.Text;
        TextSize.Value = text.Size;
        PatchBox.IsChecked = text.HasPatch;
        Colors.SelectedIndex = Array.FindIndex(Palette, color => color.Color == text.Color);
        _isFilling = false;
        ArrangeTools();
    }

    private void ChangeText(Action<StoryText> change)
    {
        if (!_isFilling && _text is { } text)
        {
            change(text);
            Story.ShowText(text);
        }
    }

    private void OnStoryTextChanged(object sender, TextChangedEventArgs e) => ChangeText(text => text.Text = TextBoxForStory.Text.ReplaceLineEndings("\n"));

    private void OnTextSizeChanged(object sender, RangeBaseValueChangedEventArgs e) => ChangeText(text => text.Size = e.NewValue);

    private void OnPatchClick(object sender, RoutedEventArgs e) => ChangeText(text => text.HasPatch = PatchBox.IsChecked == true);

    private void OnRemoveTextClick(object sender, RoutedEventArgs e)
    {
        if (_text is { } text)
        {
            Story.RemoveText(text);
            _text = null;
            ArrangeTools();
        }
    }

    private void OnColorClick(object sender, ItemClickEventArgs e)
    {
        // The selection follows the click.
        Colors.SelectedItem = e.ClickedItem;
        ChangeText(text => text.Color = ChosenColor);
        if (PenSwitch.IsOn)
        {
            Story.Pen = ChosenColor;
        }
    }

    private void OnPenToggled(object sender, RoutedEventArgs e) => Story.Pen = PenSwitch.IsOn ? ChosenColor : null;

    private void OnUndoClick(object sender, RoutedEventArgs e) => Story.Undo();

    private void OnBackgroundClick(object sender, RoutedEventArgs e)
    {
        Current?.Background = ChosenColor;
        Story.ShowAll();
    }

    private async void OnChooseClick(object sender, RoutedEventArgs e) => await AddFilesAsync(await FilePicker.PickAsync(allowsMany: true, [.. Pictures.PhotoTypes, .. Pictures.VideoTypes]));

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Add";
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            await AddFilesAsync([.. (await e.DataView.GetStorageItemsAsync()).OfType<StorageFile>().Select(file => file.Path)]);
        }
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (Current is { } item)
        {
            Draft.Items.Remove(item);
        }
    }

    private async void OnStartOverClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Start over?", Draft.SavedAs is null ? "This throws away what you have made here. Your own files stay." : "This throws away what you have changed since you saved this draft. The saved draft stays.", "Start over"))
        {
            _publisher.StartOver();
        }
    }

    private async void OnSaveDraftClick(object sender, RoutedEventArgs e)
    {
        if (_isReading)
        {
            // The files that are still read would be missing.
            _actions.Report("Your files are still being read. Try again in a moment.");
            return;
        }

        await _publisher.SaveDraftAsync();
    }

    private async void OnShareClick(object sender, RoutedEventArgs e)
    {
        var what = Draft.IsStory ? Draft.Items.Count > 1 ? $"{Draft.Items.Count} stories" : "story" : Draft.Items is [{ IsVideo: true }] ? "reel" : "post";
        if (!await Show.ConfirmAsync(this, $"Share your {what}?", $"It will be on Instagram for everyone who can see your {(Draft.IsStory ? "stories" : "posts")}.", "Share"))
        {
            return;
        }

        var stories = new Dictionary<DraftItem, (string, int, int)>();
        if (Draft.IsStory)
        {
            ShareButton.IsEnabled = false;
            try
            {
                foreach (var item in Draft.Items.Where(item => !item.IsVideo).ToArray())
                {
                    // Only what is on screen can be drawn.
                    Strip.SelectedItem = item;
                    stories[item] = await Story.SaveAsync();
                }
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                _actions.Report("Your story could not be drawn. Keep the window open and try again.");
                return;
            }
            finally
            {
                ShareButton.IsEnabled = true;
            }
        }

        await _publisher.ShareAsync(stories);
    }

    private sealed partial class SecondsConverter : Microsoft.UI.Xaml.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language) => TimeSpan.FromSeconds((double)value).ToString(@"m\:ss\.f");

        public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
    }
}
