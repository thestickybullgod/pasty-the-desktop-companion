using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace Pasty.Desktop.Character;

/// <summary>How the user answered a tip.</summary>
public enum TipResponse
{
    Action,
    HowDidYouKnow,
    NotNow,
    Never,
    /// <summary>Closed with the X.</summary>
    Closed,
    /// <summary>Faded away unanswered.</summary>
    TimedOut,
}

/// <summary>
/// The speech bubble: typewriter text, thinking dots and the ask box. It's its own small window
/// that sits above Pasty, so no large invisible window ever covers the desktop.
/// </summary>
public partial class BubbleWindow : Window
{
    private const int CharsPerTick = 2;

    private readonly DispatcherTimer _typewriter = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly DispatcherTimer _autoHide = new();
    private readonly DispatcherTimer _dots = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private string _fullText = "";
    private int _shown;
    private int _dotPhase;

    public BubbleWindow()
    {
        InitializeComponent();
        StyleAskBox(spooky: false);
        StyleTipButtons(spooky: false);

        _typewriter.Tick += (_, _) => TypeNext();
        _autoHide.Tick += (_, _) =>
        {
            _autoHide.Stop();
            if (IsAsking) return;
            var wasTip = IsShowingTip;
            HideBubble();
            if (wasTip) TipResponded?.Invoke(this, TipResponse.TimedOut);
        };
        _dots.Tick += (_, _) => AnimateDots();

        CloseButton.Click += (_, _) => Dismiss();
        SendButton.Click += (_, _) => Submit();
        TipActionButton.Click += (_, _) => AnswerTip(TipResponse.Action);
        TipHowButton.Click += (_, _) => AnswerTip(TipResponse.HowDidYouKnow);
        TipNotNowButton.Click += (_, _) => AnswerTip(TipResponse.NotNow);
        TipNeverButton.Click += (_, _) => AnswerTip(TipResponse.Never);
        AskBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Submit(); e.Handled = true; }
            else if (e.Key == Key.Escape) { Dismiss(); e.Handled = true; }
        };
        SizeChanged += (_, _) => Reposition();
    }

    /// <summary>Supplies the point (physical pixels) the tail should touch: just above Pasty's head.</summary>
    public Func<(PixelPoint Anchor, PixelRect WorkArea)?>? AnchorProvider { get; set; }

    /// <summary>
    /// Halloween Edition: a black, candlelit bubble with orange trim instead of tooltip yellow.
    /// Colours stay high-contrast and nothing flickers.
    /// </summary>
    public bool Spooky
    {
        set
        {
            var (fill, stroke, text, accent) = value
                ? ("#1C1410", "#FF8A1C", "#FFE8CC", "#FF9F1C")
                : ("#FFFDE7", "#B9A867", "#2B2B2B", "#8A7D4A");
            var fillBrush = new SolidColorBrush(Color.Parse(fill));
            var strokeBrush = new SolidColorBrush(Color.Parse(stroke));
            Card.Background = fillBrush;
            Card.BorderBrush = strokeBrush;
            Card.BoxShadow = BoxShadows.Parse(value ? "0 0 14 1 #66FF8A1C" : "0 2 12 0 #40000000");
            Tail.Fill = fillBrush;
            Tail.Stroke = strokeBrush;
            Message.Foreground = new SolidColorBrush(Color.Parse(text));
            CloseGlyph.Stroke = new SolidColorBrush(Color.Parse(accent));
            foreach (var dot in new[] { Dot1, Dot2, Dot3 })
                dot.Fill = new SolidColorBrush(Color.Parse(accent));
            SendButton.Background = new SolidColorBrush(Color.Parse(value ? "#FF7A1A" : "#14A99A"));
            StyleAskBox(value);
            StyleTipButtons(value);
        }
    }

    /// <summary>
    /// The Fluent theme restyles a TextBox per state (hover, focus) from theme resources, so in dark mode
    /// a focused box turned dark while its text stayed dark: invisible typing. Pin every state to the
    /// bubble's own palette instead, whatever the OS theme.
    /// </summary>
    private void StyleAskBox(bool spooky)
    {
        var (background, focused, text, placeholder, border, borderFocused, selection) = spooky
            ? ("#2A1F18", "#33261D", "#FFE8CC", "#B89A7A", "#7A4A1C", "#FF8A1C", "#80FF8A1C")
            : ("#FFFFFF", "#FFFFFF", "#1F1F1F", "#8A8A8A", "#C9BB80", "#14A99A", "#6614A99A");

        IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));
        var resources = AskBox.Resources;
        foreach (var state in new[] { "", "PointerOver", "Focused", "Disabled" })
        {
            resources["TextControlBackground" + state] = Brush(state == "Focused" ? focused : background);
            resources["TextControlForeground" + state] = Brush(text);
            resources["TextControlPlaceholderForeground" + state] = Brush(placeholder);
            resources["TextControlBorderBrush" + state] = Brush(state == "Focused" ? borderFocused : border);
        }
        resources["TextControlSelectionHighlightColor"] = Brush(selection);
        AskBox.Foreground = Brush(text);
        AskBox.CaretBrush = Brush(text);
        AskBox.SelectionForegroundBrush = Brush(text);
    }

    /// <summary>
    /// Tip buttons get the same treatment as the ask box: every Fluent button state pinned to the
    /// bubble's palette, so hover can't turn them dark-on-dark. The action button is filled.
    /// </summary>
    private void StyleTipButtons(bool spooky)
    {
        var (fill, fillHover, fillText, plain, plainHover, text, border) = spooky
            ? ("#FF7A1A", "#FF9440", "#1C1410", "#2A1F18", "#3A2B20", "#FFE8CC", "#7A4A1C")
            : ("#14A99A", "#18BFAE", "#FFFFFF", "#FFFDE7", "#F3EDC8", "#2B2B2B", "#C9BB80");

        IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));
        foreach (var button in new[] { TipActionButton, TipHowButton, TipNotNowButton, TipNeverButton })
        {
            var primary = button == TipActionButton;
            foreach (var state in new[] { "", "PointerOver", "Pressed" })
            {
                var hover = state.Length > 0;
                button.Resources["ButtonBackground" + state] = Brush(primary ? (hover ? fillHover : fill) : (hover ? plainHover : plain));
                button.Resources["ButtonForeground" + state] = Brush(primary ? fillText : text);
                button.Resources["ButtonBorderBrush" + state] = Brush(primary ? fill : border);
            }
            button.Background = Brush(primary ? fill : plain);
            button.Foreground = Brush(primary ? fillText : text);
            button.BorderBrush = Brush(primary ? fill : border);
        }
    }

    public event EventHandler? FinishedTyping;

    /// <summary>The user answered the tip on screen (or let it fade).</summary>
    public event EventHandler<TipResponse>? TipResponded;

    /// <summary>A tip with its buttons is on screen.</summary>
    public bool IsShowingTip => TipPanel.IsVisible && IsVisible;

    public event EventHandler<string>? Asked;

    public event EventHandler? Dismissed;

    public bool IsAsking => AskPanel.IsVisible && IsVisible;

    public bool IsShowing => IsVisible && Root.Opacity > 0;

    /// <summary>Reduced motion: show the whole message at once instead of typing it out.</summary>
    public bool InstantText { get; set; }

    public void ShowMessage(string text) => ShowText(text, tip: false);

    private void ShowText(string text, bool tip)
    {
        StopDots();
        _autoHide.Stop();
        AskPanel.IsVisible = false;
        TipPanel.IsVisible = tip;
        Message.IsVisible = true;
        _fullText = text;
        _shown = InstantText ? text.Length : 0;
        Message.Text = "";
        ShowBubble();
        if (InstantText) TypeNext();
        else _typewriter.Start();
    }

    public void ShowThinking()
    {
        _typewriter.Stop();
        _autoHide.Stop();
        AskPanel.IsVisible = false;
        TipPanel.IsVisible = false;
        Message.IsVisible = false;
        Dots.IsVisible = true;
        _dots.Start();
        ShowBubble();
    }

    public void ShowAsk(string prompt)
    {
        StopDots();
        _typewriter.Stop();
        _autoHide.Stop();
        Message.Text = prompt;
        Message.IsVisible = true;
        TipPanel.IsVisible = false;
        AskPanel.IsVisible = true;
        AskBox.Text = "";
        ShowBubble();
        Activate();
        Dispatcher.UIThread.Post(() => AskBox.Focus(), DispatcherPriority.Input);
    }

    /// <summary>
    /// A tip: the message plus its buttons. It stays up longer than a remark, and buttons are there
    /// from the start so nobody has to wait for the typing to finish to say "not now".
    /// </summary>
    /// <param name="actionLabel">Label for the button that opens the relevant setting, or null for none.</param>
    /// <param name="offerHow">Show "How did you know?" (hidden once it has been answered).</param>
    /// <param name="offerDismissals">Show "Not now" and "Never this tip" (off for one-time offers).</param>
    public void ShowTip(string text, string? actionLabel, bool offerHow, bool offerDismissals = true)
    {
        TipActionButton.Content = actionLabel;
        TipActionButton.IsVisible = actionLabel is not null;
        TipHowButton.IsVisible = offerHow;
        TipNotNowButton.IsVisible = TipNeverButton.IsVisible = offerDismissals;
        ShowText(text, tip: true);
    }

    private void AnswerTip(TipResponse response)
    {
        if (!IsShowingTip) return;
        _autoHide.Stop();
        TipPanel.IsVisible = false;
        TipResponded?.Invoke(this, response);
    }

    public void HideBubble()
    {
        _typewriter.Stop();
        _autoHide.Stop();
        StopDots();
        if (!IsVisible) return;
        Root.Opacity = 0;
        DispatcherTimer.RunOnce(() =>
        {
            // Only hide if nothing re-showed the bubble during the fade.
            if (Root.Opacity == 0) Hide();
        }, TimeSpan.FromMilliseconds(170));
    }

    /// <summary>Move to sit above Pasty. Called on show, on resize, and whenever Pasty moves.</summary>
    public void Reposition()
    {
        if (AnchorProvider?.Invoke() is not var (anchor, work)) return;

        var scaling = RenderScaling;
        var width = (int)Math.Ceiling(Bounds.Width * scaling);
        var height = (int)Math.Ceiling(Bounds.Height * scaling);
        if (width == 0 || height == 0) return;

        // The tail is drawn slightly right of centre; line its tip up with the anchor.
        var x = anchor.X - width / 2 - (int)(4 * scaling);
        var y = anchor.Y - height;
        x = Math.Clamp(x, work.X, Math.Max(work.X, work.Right - width));
        y = Math.Max(y, work.Y);
        Position = new PixelPoint(x, y);
    }

    private void ShowBubble()
    {
        if (!IsVisible) Show();
        Reposition();
        Root.Opacity = 1;
    }

    private void TypeNext()
    {
        _shown = Math.Min(_fullText.Length, _shown + CharsPerTick);
        if (_shown < _fullText.Length && char.IsHighSurrogate(_fullText[_shown - 1]))
            _shown++; // never split an emoji in half
        Message.Text = _fullText[.._shown];
        if (_shown < _fullText.Length) return;

        _typewriter.Stop();
        // Reading time: generous, so a long reply doesn't vanish mid-sentence. Tips wait longer: they ask a question.
        var reading = Math.Clamp(2500 + _fullText.Length * 55, 4000, 20000);
        _autoHide.Interval = TimeSpan.FromMilliseconds(TipPanel.IsVisible ? Math.Max(reading, 30000) : reading);
        _autoHide.Start();
        FinishedTyping?.Invoke(this, EventArgs.Empty);
    }

    private void AnimateDots()
    {
        _dotPhase = (_dotPhase + 1) % 6;
        Dot1.Opacity = _dotPhase is 0 or 5 ? 1 : 0.3;
        Dot2.Opacity = _dotPhase is 1 or 4 ? 1 : 0.3;
        Dot3.Opacity = _dotPhase is 2 or 3 ? 1 : 0.3;
    }

    private void StopDots()
    {
        _dots.Stop();
        Dots.IsVisible = false;
    }

    private void Submit()
    {
        var text = AskBox.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;
        Asked?.Invoke(this, text);
    }

    private void Dismiss()
    {
        var wasTip = IsShowingTip;
        HideBubble();
        if (wasTip) TipResponded?.Invoke(this, TipResponse.Closed);
        Dismissed?.Invoke(this, EventArgs.Empty);
    }
}
