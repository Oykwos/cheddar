using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Cheddar.Core;

namespace Cheddar.Windows.UI;

/// <summary>A control whose height depends on the width it gets (wrapped text, cards…).</summary>
internal interface IFlexHeight {
    int HeightFor(int width);
}

internal static class Px {
    public static int S(this Control control, int logical) => (int)Math.Round(logical * control.DeviceDpi / 96f);
    public static float Sf(this Control control, float logical) => logical * control.DeviceDpi / 96f;

    public static GraphicsPath Rounded(RectangleF r, float radius) {
        var d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Vertical stack: every visible child gets the full width, one below the other.</summary>
internal class Stack : Panel, IFlexHeight {
    private int _gap = 12;

    public int Gap {
        get => _gap;
        set {
            if (_gap == value) return;
            _gap = Math.Max(0, value);
            PerformLayout();
            Parent?.PerformLayout();
        }
    }

    public Stack() {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    public int HeightFor(int width) {
        var innerWidth = Math.Max(1, width - Padding.Horizontal);
        var height = Padding.Vertical;
        var visibleCount = 0;
        foreach (Control child in Controls) {
            if (!child.Visible) continue;
            if (visibleCount++ > 0) height += this.S(Gap);
            height += ChildHeight(child, innerWidth);
        }
        return height;
    }

    private static int ChildHeight(Control child, int width) {
        if (child is IFlexHeight flex) return flex.HeightFor(width);
        if (child.AutoSize) return child.GetPreferredSize(new Size(width, 0)).Height;
        return child.Height;
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        PerformLayout();
        Parent?.PerformLayout();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e) {
        base.OnLayout(e);
        var innerWidth = Math.Max(1, ClientSize.Width - Padding.Horizontal);
        var y = Padding.Top;
        var visibleCount = 0;
        foreach (Control child in Controls) {
            if (!child.Visible) continue;
            if (visibleCount++ > 0) y += this.S(Gap);
            var height = ChildHeight(child, innerWidth);
            child.SetBounds(Padding.Left, y, innerWidth, height);
            y += height;
        }
    }
}

/// <summary>A rounded card with a thin border, like the groups of Windows 11 Settings.</summary>
internal sealed class Card : Stack {
    private readonly Theme _theme;

    public Card(Theme theme) {
        _theme = theme;
        BackColor = theme.Background;
        Gap = 10;
        UpdateDpiMetrics();
    }

    private void UpdateDpiMetrics() {
        Padding = new Padding(this.S(20), this.S(16), this.S(20), this.S(16));
        PerformLayout();
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        UpdateDpiMetrics();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        UpdateDpiMetrics();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Px.Rounded(rect, this.Sf(8));
        using (var fill = new SolidBrush(_theme.Card)) g.FillPath(fill, path);
        using var pen = new Pen(_theme.CardBorder);
        g.DrawPath(pen, path);
    }
}

/// <summary>Label that wraps to the width it gets.</summary>
internal sealed class TextBlock : Label, IFlexHeight {
    public TextBlock(string text, Font font, Color color, Color back) {
        Text = text;
        Font = font;
        ForeColor = color;
        BackColor = back;
        AutoSize = false;
        UseMnemonic = false;
    }

    public int HeightFor(int width) {
        if (string.IsNullOrEmpty(Text)) return 0;
        var size = new Size(Math.Max(1, width), int.MaxValue);
        const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        if (IsHandleCreated) {
            using var graphics = CreateGraphics();
            return TextRenderer.MeasureText(graphics, Text, Font, size, flags).Height + this.S(2);
        }
        return TextRenderer.MeasureText(Text, Font, size, flags).Height + 2;
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        Parent?.PerformLayout();
        Invalidate();
    }
}

/// <summary>A row of a settings card: title and description on the left, a control on the right.</summary>
internal sealed class SettingRow : Control, IFlexHeight {
    private readonly TextBlock _title;
    private readonly TextBlock? _description;
    private readonly Control? _control;

    /// <param name="header">Page header style: big title on the page background.</param>
    public SettingRow(Theme theme, string title, string? description, Control? control, bool header = false) {
        var back = header ? theme.Background : theme.Card;
        BackColor = back;
        _title = new TextBlock(title, header ? Theme.Semibold(20f) : Theme.Ui(10f), theme.Text, back);
        Controls.Add(_title);
        if (!string.IsNullOrEmpty(description)) {
            _description = new TextBlock(description, header ? Theme.Ui(10f) : Theme.Ui(8.75f), theme.Muted, back);
            Controls.Add(_description);
        }
        if (control is not null) {
            _control = control;
            Controls.Add(control);
        }
    }

    public void SetDescription(string text) {
        if (_description is null) return;
        _description.Text = text;
        Parent?.PerformLayout();
    }

    private int ControlWidth => _control is null ? 0 : (_control.AutoSize ? _control.GetPreferredSize(Size.Empty).Width : _control.Width);
    private int ControlHeight => _control is null ? 0 : (_control.AutoSize ? _control.GetPreferredSize(Size.Empty).Height : _control.Height);
    private int TextWidth(int width) => Math.Max(this.S(120), width - (_control is null ? 0 : ControlWidth + this.S(24)));

    public int HeightFor(int width) {
        var tw = TextWidth(width);
        var text = _title.HeightFor(tw) + (_description?.HeightFor(tw) ?? 0);
        return Math.Max(text, ControlHeight) + this.S(4);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        PerformLayout();
        Parent?.PerformLayout();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent) {
        base.OnLayout(levent);
        var tw = TextWidth(Width);
        var th = _title.HeightFor(tw);
        var dh = _description?.HeightFor(tw) ?? 0;
        var textTop = Math.Max(0, (Height - th - dh) / 2);
        _title.SetBounds(0, textTop, tw, th);
        _description?.SetBounds(0, textTop + th, tw, dh);
        if (_control is not null) {
            var cw = ControlWidth;
            var ch = ControlHeight;
            _control.SetBounds(Width - cw, (Height - ch) / 2, cw, ch);
        }
    }
}

/// <summary>On/off switch drawn like the Windows 11 toggle. It is still a CheckBox for keyboard and screen readers.</summary>
internal sealed class ToggleSwitch : CheckBox {
    private readonly Theme _theme;

    public ToggleSwitch(Theme theme, bool value) {
        _theme = theme;
        Checked = value;
        AutoSize = false;
        UpdateDpiMetrics();
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
        BackColor = theme.Card;
    }

    private void UpdateDpiMetrics() {
        Size = new Size(this.S(44), this.S(22));
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        UpdateDpiMetrics();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        UpdateDpiMetrics();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(1, 1, Width - 3, Height - 3);
        using var track = Px.Rounded(rect, rect.Height / 2);
        var on = Checked;
        var enabled = Enabled;
        var trackColor = on ? Theme.Accent : _theme.Card;
        if (!enabled) trackColor = Color.FromArgb(110, trackColor);
        using (var fill = new SolidBrush(trackColor)) g.FillPath(fill, track);
        if (!on) {
            using var pen = new Pen(_theme.Muted, Math.Max(1f, this.Sf(1)));
            g.DrawPath(pen, track);
        }
        var knob = rect.Height - this.Sf(8);
        var x = on ? rect.Right - knob - this.Sf(4) : rect.X + this.Sf(4);
        var knobColor = on ? Theme.AccentText : _theme.Muted;
        using (var brush = new SolidBrush(enabled ? knobColor : Color.FromArgb(120, knobColor)))
            g.FillEllipse(brush, x, rect.Y + this.Sf(4), knob, knob);
        if (Focused && ShowFocusCues) {
            using var focus = new Pen(_theme.Text) { DashStyle = DashStyle.Dot };
            g.DrawPath(focus, track);
        }
    }
}

/// <summary>Native WinForms navigation button with custom painting.</summary>
internal sealed class NavButton : Button {
    private readonly Theme _theme;
    private readonly string _glyph;
    private readonly string _label;
    private bool _selected;
    private bool _hovered;

    public NavButton(Theme theme, string glyph, string text) {
        _theme = theme;
        _glyph = glyph;
        _label = text;
        Text = text;
        AccessibleName = text;
        AccessibleRole = AccessibleRole.PageTab;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Font = Theme.Semibold(10f);
        UpdateDpiMetrics();
        Cursor = Cursors.Hand;
        TabStop = true;
        BackColor = theme.Sidebar;
        ForeColor = theme.Text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    private void UpdateDpiMetrics() {
        Padding = new Padding(this.S(12), 0, this.S(8), 0);
        Margin = new Padding(this.S(8), this.S(3), this.S(8), this.S(3));
        Height = this.S(44);
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        UpdateDpiMetrics();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        UpdateDpiMetrics();
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    public bool Selected {
        get => _selected;
        set {
            if (_selected == value) return;
            _selected = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(_theme.Sidebar);

        var bounds = new RectangleF(1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2));
        if (_selected || _hovered) {
            using var path = Px.Rounded(bounds, this.Sf(8));
            using var back = new SolidBrush(_selected ? _theme.Selected : _theme.Hover);
            g.FillPath(back, path);
        }

        var iconColor = _selected ? Theme.Accent : _theme.Muted;
        using var iconFont = Theme.Icons(12f);
        using var textFont = Theme.Semibold(10f);
        var iconRect = new Rectangle(this.S(9), this.S(2), this.S(32), Math.Max(1, Height - this.S(4)));
        TextRenderer.DrawText(g, _glyph, iconFont, iconRect, iconColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var textLeft = this.S(48);
        var textRect = new Rectangle(textLeft, 0, Math.Max(1, Width - textLeft - this.S(12)), Height);
        TextRenderer.DrawText(g, _label, textFont, textRect, _theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (Focused && ShowFocusCues) {
            using var focus = new Pen(_theme.Text) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(focus, this.S(3), this.S(3), Math.Max(1, Width - this.S(7)), Math.Max(1, Height - this.S(7)));
        }
    }
}

/// <summary>One connected device and the battery readings displayed by Cheddar.</summary>
internal sealed record DeviceView(
    string Id,
    string Name,
    string Brand,
    string Identifier,
    DriverStatus Status,
    int? Percent,
    bool? Charging,
    bool Stale,
    DateTime? Updated,
    DeviceKind Kind = DeviceKind.Mouse,
    string? HelpUrl = null,
    IReadOnlyList<BatteryComponentReading>? Components = null);

/// <summary>A compact, double-buffered device card drawn in one pass to avoid child-control flicker.</summary>
internal sealed class DeviceCard : Control, IFlexHeight {
    private readonly Theme _theme;
    private readonly Func<int> _threshold;
    private readonly bool _flat;
    private readonly float _layoutScale;
    private DeviceView _view;

    private Font? _nameFont;
    private Font? _metaFont;
    private Font? _percentFont;
    private Font? _compactPercentFont;
    private Font? _footerFont;
    private Font? _iconFont;
    private Font? _componentPercentFont;
    private int _fontsDpi;
    private int _logoClicks;
    private Rectangle _mouseGlyphHitArea;

    public DeviceCard(Theme theme, DeviceView view, Func<int> threshold,
        bool flat = false, float layoutScale = 1f) {
        _theme = theme;
        _view = view;
        _threshold = threshold;
        _flat = flat;
        _layoutScale = Math.Clamp(layoutScale, 1f, 2f);

        BackColor = flat ? theme.Background : theme.Card;
        ForeColor = theme.Text;
        Margin = Padding.Empty;
        AccessibleName = view.Name;
        AccessibleRole = AccessibleRole.Grouping;

        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Opaque, true);

        CreateFonts();
    }

    public DeviceView View {
        get => _view;
        set {
            var oldCount = _view.Components?.Count ?? 0;
            var newCount = value.Components?.Count ?? 0;
            var oldMulti = oldCount > 1;
            var newMulti = newCount > 1;

            _view = value;
            AccessibleName = value.Name;
            AccessibleDescription = newMulti
                ? string.Join(", ", value.Components!.Select(c => $"{c.Name}: {c.Percent}%"))
                : value.Percent is { } percent ? $"{percent}%" : "Battery level unavailable";

            if (oldCount != newCount || oldMulti != newMulti)
                Parent?.PerformLayout();

            Invalidate();
        }
    }

    public int HeightFor(int width) {
        var count = _view.Components is { Count: > 1 } parts ? parts.Count : 0;
        if (count == 0) return ScalePx(_flat ? 116 : 136);
        return ScalePx((_flat ? 62 : 78) + count * 36 + 26);
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        // This control paints its full client area in one buffered pass.
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        EnsureFontsForCurrentDpi();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        EnsureFontsForCurrentDpi(force: true);
        Parent?.PerformLayout();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        if (Width <= 0 || Height <= 0) return;

        EnsureFontsForCurrentDpi();

        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (!_flat) {
            var cardRect = new RectangleF(0.5f, 0.5f,
                Math.Max(1, Width - 1.5f), Math.Max(1, Height - 1.5f));
            using var cardPath = Px.Rounded(cardRect, ScalePxF(9));
            using (var fill = new SolidBrush(_theme.Card)) g.FillPath(fill, cardPath);
            using (var border = new Pen(_theme.CardBorder)) g.DrawPath(border, cardPath);
        }

        var components = _view.Components is { Count: > 1 } parts ? parts : null;
        var hasMultipleBatteries = components is not null;
        int? iconPercent = hasMultipleBatteries
            ? (int)Math.Round(components!.Average(c => c.Percent))
            : _view.Percent;

        var inset = _flat ? 0 : ScalePx(16);
        var headerTop = ScalePx(_flat ? 8 : 12);
        var deviceIconSize = ScalePx(40);
        var deviceIconRect = new Rectangle(inset + ScalePx(4), headerTop,
            deviceIconSize, deviceIconSize);

        // Mouse/keyboard badge.
        var iconTint = iconPercent is { } level
            ? BatteryLevelColor(level)
            : _theme.Muted;
        using (var iconBack = new SolidBrush(Color.FromArgb(_theme.Dark ? 58 : 38, iconTint)))
            g.FillEllipse(iconBack, deviceIconRect);

        var deviceGlyph = _view.Kind == DeviceKind.Keyboard
            ? Theme.GlyphKeyboard
            : Theme.GlyphMouse;
        var glyphBoxSize = ScalePx(32);
        var opticalOffsetX = ScalePx(1);
        var opticalOffsetY = ScalePx(1);

        var glyphRect = new Rectangle(
            deviceIconRect.X + (deviceIconRect.Width - glyphBoxSize) / 2 + opticalOffsetX,
            deviceIconRect.Y + (deviceIconRect.Height - glyphBoxSize) / 2 + opticalOffsetY,
            glyphBoxSize,
            glyphBoxSize);

        _mouseGlyphHitArea = Rectangle.Intersect(glyphRect, deviceIconRect);

        TextRenderer.DrawText(g, deviceGlyph, _iconFont!, glyphRect, _theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.SingleLine);
        _mouseGlyphHitArea = Rectangle.Intersect(glyphRect, deviceIconRect);
        TextRenderer.DrawText(g, deviceGlyph, _iconFont!, glyphRect, _theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

        var rightMargin = ScalePx(_flat ? 10 : 12);
        var rightEdge = Math.Max(1, Width - inset - rightMargin);
        var batteryIconWidth = ScalePx(hasMultipleBatteries ? 38 : 25);
        var batteryIconHeight = ScalePx(hasMultipleBatteries ? 24 : 17);
        Rectangle batteryIconRect;
        Rectangle percentRect = Rectangle.Empty;
        Font? percentFont = null;
        string? percentText = null;

        if (hasMultipleBatteries) {
            batteryIconRect = new Rectangle(
                rightEdge - batteryIconWidth,
                headerTop + Math.Max(0, (deviceIconSize - batteryIconHeight) / 2),
                batteryIconWidth,
                batteryIconHeight);
        }
        else {
            percentText = _view.Percent is { } pct ? $"{pct}%" : "--";
            var compact = Width < ScalePx(390);
            percentFont = compact ? _compactPercentFont! : _percentFont!;
            var textFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            var measured = TextRenderer.MeasureText(g, percentText, percentFont,
                Size.Empty, textFlags);
            var iconGap = ScalePx(7);
            var availableRight = Math.Max(1,
                rightEdge - deviceIconRect.Right - ScalePx(14));
            var percentWidth = Math.Max(1, Math.Min(measured.Width + ScalePx(6),
                availableRight - batteryIconWidth - iconGap));
            batteryIconRect = new Rectangle(
                rightEdge - percentWidth - iconGap - batteryIconWidth,
                headerTop + Math.Max(0, (deviceIconSize - batteryIconHeight) / 2),
                batteryIconWidth,
                batteryIconHeight);
            percentRect = new Rectangle(
                batteryIconRect.Right + iconGap,
                headerTop + ScalePx(2),
                Math.Max(1, rightEdge - (batteryIconRect.Right + iconGap)),
                Math.Max(ScalePx(26), measured.Height + ScalePx(5)));
        }

        DrawBatteryIcon(g, batteryIconRect, _view.Stale);

        var nameLeft = deviceIconRect.Right + ScalePx(12);
        var nameRight = Math.Max(nameLeft + ScalePx(24), batteryIconRect.Left - ScalePx(12));
        var nameWidth = Math.Max(1, nameRight - nameLeft);
        var measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        var nameHeight = Math.Max(ScalePx(18),
            TextRenderer.MeasureText(g, "Ag", _nameFont!, Size.Empty, measureFlags).Height + ScalePx(2));
        var deviceNameRect = new Rectangle(nameLeft, headerTop + ScalePx(2), nameWidth, nameHeight);
        var nameFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, _view.Name, _nameFont!, deviceNameRect, _theme.Text,
            nameFlags | (hasMultipleBatteries ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));

        var subtitle = string.IsNullOrWhiteSpace(_view.Brand)
            ? _view.Identifier
            : $"{_view.Brand} · {_view.Identifier}";
        var subtitleRect = new Rectangle(nameLeft, deviceNameRect.Bottom + ScalePx(1),
            nameWidth, ScalePx(17));
        TextRenderer.DrawText(g, subtitle, _metaFont!, subtitleRect, _theme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            (hasMultipleBatteries ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));

        if (!hasMultipleBatteries && percentText is not null && percentFont is not null) {
            TextRenderer.DrawText(g, percentText, percentFont, percentRect,
                _view.Stale ? _theme.Muted : _theme.Text,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
        var barInset = ScalePx(_flat ? 8 : 10);
        var barLeft = barInset;
        var barWidth = Math.Max(1, Width - barInset * 2);
        var barHeight = Math.Max(ScalePx(9), 7);

        if (components is null) {
            var barTop = headerTop + deviceIconSize + ScalePx(10);
            DrawBatteryBar(g,
                new RectangleF(barLeft, barTop, barWidth, barHeight),
                _view.Percent ?? 0, _view.Stale);

            DrawFooter(g, new Rectangle(inset + ScalePx(2),
                (int)(barTop + barHeight + ScalePx(7)),
                Math.Max(1, Width - (inset + ScalePx(2)) * 2), ScalePx(18)));
        }
        else {
            var rowTop = headerTop + deviceIconSize + ScalePx(8);
            var labelHeight = ScalePx(16);
            foreach (var component in components) {
                var componentName = component.Name + (component.Charging == true ? "  ⚡" : "");
                var labelLeft = barLeft;
                var labelRight = Width - barInset;
                var percentLabel = $"{component.Percent}%";
                var componentPercentSize = TextRenderer.MeasureText(g, percentLabel,
                    _componentPercentFont!, Size.Empty, measureFlags);
                var componentPercentRect = new Rectangle(
                    Math.Max(labelLeft, labelRight - componentPercentSize.Width - ScalePx(4)),
                    rowTop,
                    Math.Max(1, Math.Min(labelRight - labelLeft,
                        componentPercentSize.Width + ScalePx(6))),
                    labelHeight);
                var componentNameRect = new Rectangle(labelLeft, rowTop,
                    Math.Max(1, componentPercentRect.Left - labelLeft - ScalePx(8)),
                    labelHeight);

                TextRenderer.DrawText(g, componentName, _metaFont!, componentNameRect,
                    _theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, percentLabel, _componentPercentFont!, componentPercentRect,
                    _view.Stale ? _theme.Muted : _theme.Text,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

                var componentBarTop = rowTop + labelHeight + ScalePx(3);
                DrawBatteryBar(g,
                    new RectangleF(barLeft, componentBarTop, barWidth, Math.Max(ScalePx(9), 7)),
                    component.Percent, _view.Stale);
                rowTop += ScalePx(36);
            }

            DrawFooter(g, new Rectangle(inset + ScalePx(2),
                Height - ScalePx(24),
                Math.Max(1, Width - (inset + ScalePx(2)) * 2), ScalePx(18)));
        }

        if (_flat) {
            using var divider = new Pen(Color.FromArgb(_theme.Dark ? 85 : 65, _theme.CardBorder));
            g.DrawLine(divider, 0, Height - 1, Width, Height - 1);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);

        if (_view.Kind != DeviceKind.Mouse ||
            !_mouseGlyphHitArea.Contains(e.Location))
            return;

        _logoClicks++;

        if (_logoClicks == 1) {
            _logoClicks = 0;
            ShowEasterEgg();
        }
    }

    private void ShowEasterEgg() {
        using var dialog = new Form {
            Text = "Cheddar",
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            BackColor = _theme.Background,
            Size = new Size(this.S(390), this.S(190)),
            Padding = new Padding(this.S(2)),
            MinimizeBox = false,
            MaximizeBox = false,
        };
        var header = new Panel { Dock = DockStyle.Top, Height = this.S(42), BackColor = _theme.Sidebar };
        var heading = new Label {
            Text = "A quick tactical timeout",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(this.S(14), 0, 0, 0),
            Font = Theme.Semibold(10.5f),
            ForeColor = _theme.Text,
            BackColor = _theme.Sidebar,
        };
        var close = new Button {
            Text = "×",
            Dock = DockStyle.Right,
            Width = this.S(42),
            FlatStyle = FlatStyle.Flat,
            Font = Theme.Ui(16f),
            ForeColor = _theme.Text,
            BackColor = _theme.Sidebar,
            TabStop = false,
        };
        close.FlatAppearance.BorderSize = 0;
        close.FlatAppearance.MouseOverBackColor = _theme.Hover;
        close.Click += (_, _) => dialog.Close();
        header.Controls.Add(heading);
        header.Controls.Add(close);
        var message = new Label {
            Text = "Why are you clicking me",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = Theme.Semibold(12f),
            ForeColor = _theme.Text,
            BackColor = _theme.Background,
            Padding = new Padding(this.S(20)),
        };
        var footer = new Panel {
            Dock = DockStyle.Bottom,
            Height = this.S(54),
            BackColor = _theme.Background,
        };

        var ok = new Button {
            Text = "Press to Go Away",
            Size = new Size(this.S(104), this.S(30)),
            Location = new Point(
                (dialog.ClientSize.Width - this.S(104)) / 2,
                this.S(10)),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Theme.AccentText,
            Font = Theme.Semibold(9f),
            Cursor = Cursors.Hand,
        };

        ok.FlatAppearance.BorderSize = 0;
        ok.Click += (_, _) => dialog.Close();
        footer.Controls.Add(ok);
        dialog.Controls.Add(message);
        dialog.Controls.Add(footer);
        dialog.Controls.Add(header);
        dialog.Paint += (_, e) => {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(Color.FromArgb(_theme.Dark ? 105 : 125, Theme.Accent), this.Sf(1.2f));
            e.Graphics.DrawRectangle(pen, 1, 1, dialog.Width - 3, dialog.Height - 3);
        };
        dialog.ShowDialog(this);
    }



    private void DrawBatteryIcon(Graphics g, Rectangle bounds, bool stale) {
        if (bounds.Width < 6 || bounds.Height < 6) return;

        var capWidth = Math.Max(2, ScalePx(3));
        var body = new RectangleF(
            bounds.X,
            bounds.Y + ScalePxF(1),
            Math.Max(3, bounds.Width - capWidth - ScalePx(1)),
            Math.Max(3, bounds.Height - ScalePx(2)));
        var radius = Math.Min(body.Height * 0.24f, ScalePxF(4));
        var alpha = stale ? 135 : 205;
        var lineWidth = Math.Max(1f, ScalePxF(1.35f));

        // Outline-only Apple-style battery symbol. The inside intentionally stays
        // transparent: charge level is shown by the larger bars below the header.
        using var outlinePath = Px.Rounded(body, radius);
        using var outline = new Pen(Color.FromArgb(alpha, _theme.Muted), lineWidth);
        g.DrawPath(outline, outlinePath);

        var terminal = new RectangleF(
            body.Right + ScalePxF(1),
            body.Y + body.Height * 0.32f,
            capWidth,
            body.Height * 0.36f);
        using var terminalPath = Px.Rounded(terminal, capWidth / 2f);
        using var terminalPen = new Pen(Color.FromArgb(alpha, _theme.Muted), lineWidth);
        g.DrawPath(terminalPen, terminalPath);
    }

    private void DrawBatteryBar(Graphics g, RectangleF bounds, int percent, bool stale) {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        using (var trackPath = Px.Rounded(bounds, bounds.Height / 2f))
        using (var trackBrush = new SolidBrush(_theme.Track))
            g.FillPath(trackBrush, trackPath);

        DrawGradientFill(g, bounds, percent, stale);
    }

    private static Color BatteryRed => Color.FromArgb(225, 67, 67);
    private static Color BatteryAmber => Color.FromArgb(235, 170, 55);
    private static Color BatteryGreen => Color.FromArgb(56, 185, 105);

    private static Color BatteryLevelColor(int percent) {
        var value = Math.Clamp(percent, 0, 100);
        if (value <= 50) return Blend(BatteryRed, BatteryAmber, value / 50f);
        return Blend(BatteryAmber, BatteryGreen, (value - 50) / 50f);
    }

    private static Color Blend(Color a, Color b, float amount) {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * amount),
            (int)(a.G + (b.G - a.G) * amount),
            (int)(a.B + (b.B - a.B) * amount));
    }

    private void DrawGradientFill(Graphics g, RectangleF bounds, int percent, bool stale) {
        var value = Math.Clamp(percent, 0, 100);
        if (value <= 0 || bounds.Width <= 0 || bounds.Height <= 0) return;

        var fillWidth = Math.Min(bounds.Width,
            Math.Max(bounds.Height, bounds.Width * value / 100f));
        var fillRect = new RectangleF(bounds.X, bounds.Y, fillWidth, bounds.Height);
        var fillRadius = Math.Min(fillRect.Height / 2f, fillRect.Width / 2f);
        using var fillPath = Px.Rounded(fillRect, fillRadius);

        var alpha = stale ? 150 : 255;
        using var gradient = new LinearGradientBrush(
            bounds, Color.FromArgb(alpha, BatteryRed), Color.FromArgb(alpha, BatteryGreen),
            LinearGradientMode.Horizontal);
        gradient.InterpolationColors = new ColorBlend {
            Colors = new[] {
                Color.FromArgb(alpha, BatteryRed),
                Color.FromArgb(alpha, BatteryAmber),
                Color.FromArgb(alpha, BatteryGreen),
            },
            Positions = new[] { 0f, 0.52f, 1f },
        };
        g.FillPath(gradient, fillPath);
    }

    private void DrawFooter(Graphics g, Rectangle bounds) {
        var footerParts = new List<string>();
        if (_view.Charging == true) footerParts.Add(L.T("charging ⚡"));
        if (_view.Stale) footerParts.Add(L.T("asleep"));
        if (_view.HelpUrl is not null && _view.Percent is null)
            footerParts.Add(L.T("Battery not supported yet"));
        else if (_view.Updated is { } updated)
            footerParts.Add(L.T("Last reading: {0}", updated.ToString("t", System.Globalization.CultureInfo.CurrentCulture)));
        else
            footerParts.Add(L.T("Waiting for the first reading…"));

        TextRenderer.DrawText(g, string.Join("  ·  ", footerParts), _footerFont!, bounds,
            _theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }

    private int ScalePx(int logical) => this.S((int)Math.Round(logical * _layoutScale));
    private float ScalePxF(float logical) => this.Sf(logical * _layoutScale);

    private Font CreateDpiFont(string family, float pointSize) {
        var pixelSize = pointSize * DeviceDpi / 72f;
        return new Font(family, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private void CreateFonts() {
        DisposeFonts();
        _nameFont = CreateDpiFont(Theme.UiSemibold, 11.5f);
        _metaFont = CreateDpiFont(Theme.UiFamily, 9f);
        _percentFont = CreateDpiFont(Theme.UiSemibold, 19f);
        _compactPercentFont = CreateDpiFont(Theme.UiSemibold, 16f);
        _footerFont = CreateDpiFont(Theme.UiFamily, 8.5f);
        _iconFont = CreateDpiFont(Theme.IconFamily, 18f);
        _componentPercentFont = CreateDpiFont(Theme.UiSemibold, 9f);
        _fontsDpi = DeviceDpi;
    }

    private void EnsureFontsForCurrentDpi(bool force = false) {
        if (force || _fontsDpi != DeviceDpi || _nameFont is null)
            CreateFonts();
    }

    private void DisposeFonts() {
        _nameFont?.Dispose();
        _metaFont?.Dispose();
        _percentFont?.Dispose();
        _compactPercentFont?.Dispose();
        _footerFont?.Dispose();
        _iconFont?.Dispose();
        _componentPercentFont?.Dispose();

        _nameFont = null;
        _metaFont = null;
        _percentFont = null;
        _compactPercentFont = null;
        _footerFont = null;
        _iconFont = null;
        _componentPercentFont = null;
    }

    protected override void Dispose(bool disposing) {
        if (disposing) DisposeFonts();
        base.Dispose(disposing);
    }
}

/// <summary>A solid-colour battery bar. Low charge moves from green through amber to red.</summary>
internal sealed class BatteryBar : Control {
    private readonly Theme _theme;
    private int _percent;

    public int Percent {
        get => _percent;
        set {
            var next = Math.Clamp(value, 0, 100);
            if (_percent == next) return;
            _percent = next;
            Invalidate();
        }
    }

    public BatteryBar(Theme theme, int percent) {
        _theme = theme;
        _percent = Math.Clamp(percent, 0, 100);
        BackColor = theme.Background;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    private static Color LevelColor(int percent) {
        var red = Color.FromArgb(225, 67, 67);
        var amber = Color.FromArgb(235, 170, 55);
        var green = Color.FromArgb(56, 185, 105);
        if (percent <= 50) return Blend(red, amber, percent / 50f);
        return Blend(amber, green, (percent - 50) / 50f);
    }

    private static Color Blend(Color a, Color b, float amount) {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * amount),
            (int)(a.G + (b.G - a.G) * amount),
            (int)(a.B + (b.B - a.B) * amount));
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var h = Math.Max(4, Math.Min(Height - 2, this.S(9)));
        var track = new RectangleF(0, (Height - h) / 2f, Math.Max(1, Width), h);
        using (var path = Px.Rounded(track, h / 2f))
        using (var brush = new SolidBrush(_theme.Track)) g.FillPath(brush, path);
        if (_percent <= 0) return;

        var fillWidth = Math.Min(track.Width,
            Math.Max(h, track.Width * _percent / 100f));
        var fill = new RectangleF(track.X, track.Y, fillWidth, track.Height);
        using var fillPath = Px.Rounded(fill, h / 2f);
        using var gradient = new LinearGradientBrush(
            track, Color.FromArgb(225, 67, 67), Color.FromArgb(56, 185, 105),
            LinearGradientMode.Horizontal);
        gradient.InterpolationColors = new ColorBlend {
            Colors = new[] {
                Color.FromArgb(225, 67, 67),
                Color.FromArgb(235, 170, 55),
                Color.FromArgb(56, 185, 105),
            },
            Positions = new[] { 0f, 0.52f, 1f },
        };
        g.FillPath(gradient, fillPath);
    }
}

/// <summary>Small battery illustration used instead of a text battery count.</summary>
internal sealed class BatteryIcon : Control {
    private readonly Theme _theme;
    private int _percent;

    public int Percent {
        get => _percent;
        set {
            var next = Math.Clamp(value, 0, 100);
            if (_percent == next) return;
            _percent = next;
            Invalidate();
        }
    }

    public BatteryIcon(Theme theme, int percent) {
        _theme = theme;
        _percent = Math.Clamp(percent, 0, 100);
        BackColor = theme.Background;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    private static Color LevelColor(int percent) {
        var red = Color.FromArgb(225, 67, 67);
        var amber = Color.FromArgb(235, 170, 55);
        var green = Color.FromArgb(56, 185, 105);
        Color a = percent <= 50 ? red : amber;
        Color b = percent <= 50 ? amber : green;
        float t = percent <= 50 ? percent / 50f : (percent - 50) / 50f;
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Math.Min(Width / 54f, Height / 38f);
        float bodyWidth = 42 * scale;
        float bodyHeight = 26 * scale;
        float x = (Width - 48 * scale) / 2f;
        float y = (Height - bodyHeight) / 2f;
        var body = new RectangleF(x, y, bodyWidth, bodyHeight);
        using var outline = new Pen(Color.FromArgb(150, _theme.Muted), Math.Max(1.2f, 1.35f * scale));
        using var path = Px.Rounded(body, 5 * scale);
        g.DrawPath(outline, path);
        var terminal = new RectangleF(x + bodyWidth, y + 8 * scale, 5 * scale, 10 * scale);
        using (var terminalPath = Px.Rounded(terminal, 2 * scale))
        using (var terminalBrush = new SolidBrush(Color.FromArgb(150, _theme.Muted)))
            g.FillPath(terminalBrush, terminalPath);
        var innerTrack = new RectangleF(x + 4 * scale, y + 4 * scale,
            Math.Max(0, bodyWidth - 8 * scale), bodyHeight - 8 * scale);
        if (_percent > 0 && innerTrack.Width > 0 && innerTrack.Height > 0) {
            var fillWidth = Math.Min(innerTrack.Width,
                Math.Max(innerTrack.Height, innerTrack.Width * _percent / 100f));
            var inner = new RectangleF(innerTrack.X, innerTrack.Y, fillWidth, innerTrack.Height);
            using var fillPath = Px.Rounded(inner, 3 * scale);
            using var gradient = new LinearGradientBrush(
                innerTrack, Color.FromArgb(225, 67, 67), Color.FromArgb(56, 185, 105),
                LinearGradientMode.Horizontal);
            gradient.InterpolationColors = new ColorBlend {
                Colors = new[] {
                    Color.FromArgb(225, 67, 67),
                    Color.FromArgb(235, 170, 55),
                    Color.FromArgb(56, 185, 105),
                },
                Positions = new[] { 0f, 0.52f, 1f },
            };
            g.FillPath(gradient, fillPath);
        }
    }
}
