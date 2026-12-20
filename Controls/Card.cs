using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace SasCodeHub.Controls;

/// <summary>
/// Card control ported from TKCode.Arc 1.3.4 (<c>src/TKCode.Arc/Cards/Card/Card.cs</c> and
/// <c>Themes/CardTheme.axaml</c>, MIT). It keeps the Arc card surface, media, body, byline/footer and hover
/// lift + media zoom. The quick-look details overlay is left out because this app only uses the in-grid card.
/// <para>
/// The broken rounded-corner border of the original <c>arc:Card</c> is fixed in <c>Themes/CardTheme.axaml</c>:
/// the border is drawn on its own overlay Border (<c>PART_Border</c>) instead of on the clipped frame
/// (<c>PART_Frame</c>). Avalonia clips a Border — including its own 1px border stroke — to its CornerRadius
/// when ClipToBounds is true, which cuts the stroke into disconnected segments around the corner arcs.
/// </para>
/// </summary>
[TemplatePart(TitlePart, typeof(TextBlock))]
[TemplatePart(SurfacePart, typeof(Border))]
[TemplatePart(StatusPart, typeof(TextBlock))]
[PseudoClasses(HoverPseudoClass, HasMediaPseudoClass, HasDescriptionPseudoClass, HasContentPseudoClass, HasFooterPseudoClass,
    HasBylinePseudoClass, HasAvatarPseudoClass, HasMetaPseudoClass, HasStatusPseudoClass, HasActionPseudoClass)]
public class Card : ContentControl
{
    public const string TitlePart = "PART_Title";

    public const string SurfacePart = "PART_Surface";

    public const string StatusPart = "PART_Status";

    public const string HoverPseudoClass = ":hover";

    public const string HasMediaPseudoClass = ":has-media";

    public const string HasDescriptionPseudoClass = ":has-description";

    public const string HasContentPseudoClass = ":has-content";

    public const string HasFooterPseudoClass = ":has-footer";

    public const string HasBylinePseudoClass = ":has-byline";

    public const string HasAvatarPseudoClass = ":has-avatar";

    public const string HasMetaPseudoClass = ":has-meta";

    public const string HasStatusPseudoClass = ":has-status";

    public const string HasActionPseudoClass = ":has-action";

    /// <summary>Description line length in "0" widths (Arc: max-width 34ch).</summary>
    private const double DescriptionChars = 34;

    /// <summary>Heading (required).</summary>
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<Card, string?>(nameof(Title));

    /// <summary>Supporting line under the title (at most 34 characters per line).</summary>
    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<Card, string?>(nameof(Description));

    /// <summary>Image or visual at the top; it drifts in slightly while the card is pointed at.</summary>
    public static readonly StyledProperty<object?> MediaProperty =
        AvaloniaProperty.Register<Card, object?>(nameof(Media));

    /// <summary>Trailing footer control (a button); stays separately focusable and clickable over the card.</summary>
    public static readonly StyledProperty<object?> ActionProperty =
        AvaloniaProperty.Register<Card, object?>(nameof(Action));

    /// <summary>Small leading footer visual, such as the owner's avatar (shown in a 32px circle).</summary>
    public static readonly StyledProperty<object?> AvatarProperty =
        AvaloniaProperty.Register<Card, object?>(nameof(Avatar));

    /// <summary>Who the card belongs to, such as the owner's name.</summary>
    public static readonly StyledProperty<object?> MetaProperty =
        AvaloniaProperty.Register<Card, object?>(nameof(Meta));

    /// <summary>A short status under the meta ("1 天前").</summary>
    public static readonly StyledProperty<string?> StatusProperty =
        AvaloniaProperty.Register<Card, string?>(nameof(Status));

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    public object? Media { get => GetValue(MediaProperty); set => SetValue(MediaProperty, value); }

    public object? Action { get => GetValue(ActionProperty); set => SetValue(ActionProperty, value); }

    public object? Avatar { get => GetValue(AvatarProperty); set => SetValue(AvatarProperty, value); }

    public object? Meta { get => GetValue(MetaProperty); set => SetValue(MetaProperty, value); }

    public string? Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }

    private TextBlock? _description;
    private double _measuredFontSize;
    private FontFamily? _measuredFontFamily;

    static Card()
    {
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<Card>(AutomationControlType.Group);
        FocusableProperty.OverrideDefaultValue<Card>(false);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _description = e.NameScope.Find<TextBlock>("PART_Description");
        _measuredFontSize = 0;
        _measuredFontFamily = null;
        UpdateSlots();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty)
        {
            AutomationProperties.SetName(this, change.GetNewValue<string?>() ?? string.Empty);
        }
        else if (change.Property == MediaProperty || change.Property == ActionProperty || change.Property == AvatarProperty ||
                 change.Property == MetaProperty)
        {
            // Slot controls belong to the card logically so DataContext, styles and resources keep flowing from here.
            if (change.OldValue is ILogical { LogicalParent: var parent } oldLogical && ReferenceEquals(parent, this))
            {
                LogicalChildren.Remove(oldLogical);
            }
            if (change.NewValue is ILogical { LogicalParent: null } newLogical)
            {
                LogicalChildren.Add(newLogical);
            }
            UpdateSlots();
        }
        else if (change.Property == ContentProperty || change.Property == DescriptionProperty || change.Property == StatusProperty)
        {
            UpdateSlots();
        }
    }

    /// <summary>Shows and hides the optional template parts through the <c>:has-*</c> pseudo-classes.</summary>
    private void UpdateSlots()
    {
        var hasMedia = Media is not null;
        var hasAvatar = Avatar is not null;
        var hasMeta = Meta is not null;
        var hasStatus = !string.IsNullOrEmpty(Status);
        var hasAction = Action is not null;
        var hasFooter = hasAvatar || hasMeta || hasStatus || hasAction;
        var hasDescription = !string.IsNullOrEmpty(Description);
        var hasContent = Content is not null;

        PseudoClasses.Set(HasMediaPseudoClass, hasMedia);
        PseudoClasses.Set(HasDescriptionPseudoClass, hasDescription);
        PseudoClasses.Set(HasContentPseudoClass, hasContent);
        PseudoClasses.Set(HasFooterPseudoClass, hasFooter);
        PseudoClasses.Set(HasBylinePseudoClass, hasAvatar || hasMeta || hasStatus);
        PseudoClasses.Set(HasAvatarPseudoClass, hasAvatar);
        PseudoClasses.Set(HasMetaPseudoClass, hasMeta);
        PseudoClasses.Set(HasStatusPseudoClass, hasStatus);
        PseudoClasses.Set(HasActionPseudoClass, hasAction);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Arc caps the description at 34ch: measured from the "0" glyph of its own font.
        if (_description is { } description &&
            (!description.FontSize.Equals(_measuredFontSize) || !ReferenceEquals(description.FontFamily, _measuredFontFamily)))
        {
            _measuredFontSize = description.FontSize;
            _measuredFontFamily = description.FontFamily;
            var zero = new FormattedText("0", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(description.FontFamily), description.FontSize, null);
            description.MaxWidth = Math.Ceiling(zero.WidthIncludingTrailingWhitespace * DescriptionChars);
        }
        return base.MeasureOverride(availableSize);
    }

    // Pointer hover, ported from Arc's Card: only a mouse lifts the card (Arc's hover only answers a fine pointer).
    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type == PointerType.Mouse)
        {
            SetHover(true);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        // A child that captures the pointer (a text box, a drop-down) makes Avalonia clear the pointer-over chain although
        // the pointer has not left the card; keeping the hover then stops the lift from replaying when the capture ends.
        if (IsPointerInsideWithCapturedDescendant(e))
        {
            return;
        }
        SetHover(false);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        // While a descendant holds the capture, the exit that was skipped above never comes again: end the hover once the
        // pointer has actually left the card.
        if (PseudoClasses.Contains(HoverPseudoClass) && e.Pointer.Captured is Visual captured && !ReferenceEquals(captured, this)
            && !new Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            SetHover(false);
        }
    }

    private bool IsPointerInsideWithCapturedDescendant(PointerEventArgs e)
        => e.Pointer.Captured is Visual captured
            && !ReferenceEquals(captured, this)
            && this.IsVisualAncestorOf(captured)
            && new Rect(Bounds.Size).Contains(e.GetPosition(this));

    private void SetHover(bool hovered)
    {
        if (PseudoClasses.Contains(HoverPseudoClass) == hovered)
        {
            return;
        }
        PseudoClasses.Set(HoverPseudoClass, hovered);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new CardAutomationPeer(this);

    private sealed class CardAutomationPeer(Card owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string? GetNameCore() => ((Card)Owner).Title ?? base.GetNameCore();

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}
