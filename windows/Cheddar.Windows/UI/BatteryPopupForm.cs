using System.Runtime.InteropServices;

namespace Cheddar.Windows.UI;

/// <summary>A frameless battery dashboard that scales with monitor DPI.</summary>
internal sealed class BatteryPopupForm : Form {
    private const float PopupContentScale = 1.5f;

    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(
        IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private sealed class BufferedPanel : Panel {
        public BufferedPanel() {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }
    }

    private readonly BufferedPanel _titleBar = new() {
        Dock = DockStyle.Top,
        Height = 52,
    };

    private readonly Label _title = new() {
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
    };

    private readonly Button _close = new() {
        Dock = DockStyle.Right,
        Width = 44,
        Text = "×",
        FlatStyle = FlatStyle.Flat,
        TabStop = false,
    };

    private readonly BufferedPanel _viewport = new() {
        Dock = DockStyle.Fill,
        AutoScroll = false,
    };

    private readonly Stack _list = new() {
        Gap = 12,
        Location = Point.Empty,
        Margin = Padding.Empty,
        Padding = new Padding(16),
    };

    private readonly Func<string, int> _threshold;

    private Theme _theme;
    private IReadOnlyList<DeviceView> _devices = [];
    private bool _dpiLayoutPending;
    private bool _allowClose;

    public BatteryPopupForm(Theme theme, Func<string, int> threshold) {
        _theme = theme;
        _threshold = threshold;

        Text = L.T("Battery levels — Cheddar");
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = theme.Background;
        Padding = new Padding(2);
        DoubleBuffered = true;

        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);

        _titleBar.BackColor = theme.Sidebar;

        _title.Text = L.T("Battery levels");
        _title.Font = Theme.Semibold(11.5f);
        _title.ForeColor = theme.Text;
        _title.Padding = new Padding(18, 0, 0, 0);

        _close.Font = Theme.Ui(17f);
        _close.ForeColor = theme.Muted;
        _close.BackColor = theme.Sidebar;
        _close.FlatAppearance.BorderSize = 0;
        _close.FlatAppearance.MouseOverBackColor = theme.Hover;
        _close.FlatAppearance.MouseDownBackColor = theme.Selected;
        _close.Click += (_, _) => Hide();

        _titleBar.Controls.Add(_title);
        _titleBar.Controls.Add(_close);

        _titleBar.MouseDown += BeginWindowDrag;
        _title.MouseDown += BeginWindowDrag;

        _viewport.BackColor = theme.Background;
        _list.BackColor = theme.Background;

        _viewport.Controls.Add(_list);

        Controls.Add(_viewport);
        Controls.Add(_titleBar);
    }

    private void BeginWindowDrag(object? sender, MouseEventArgs e) {
        if (e.Button != MouseButtons.Left) return;

        ReleaseCapture();

        SendMessage(
            Handle,
            WM_NCLBUTTONDOWN,
            (IntPtr)HTCAPTION,
            IntPtr.Zero);
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);

        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        var rect = new RectangleF(
            1, 1,
            Math.Max(1, Width - 1),
            Math.Max(1, Height - 3));

        using var path = Px.Rounded(rect, this.Sf(10));
        using var pen = new Pen(
            Color.FromArgb(_theme.Dark ? 105 : 90, Theme.Accent),
            this.Sf(1f));

        g.DrawPath(pen, path);
    }

    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);

        ApplyDpiMetrics();
        ApplyWindowSize();

        UpdateDevices(_devices, forceRebuild: true);
        LayoutCards();
    }

    private void ApplyWindowSize() {
        var area = Screen.FromControl(this).WorkingArea;

        var targetWidth = this.S(720);
        var targetHeight = this.S(480);

        var width = Math.Min(targetWidth, (int)(area.Width * 0.78f));
        var height = Math.Min(targetHeight, (int)(area.Height * 0.78f));

        var windowSize = new Size(width, height);

        MinimumSize = windowSize;
        MaximumSize = windowSize;
        Size = windowSize;

        Location = new Point(
            area.Left + (area.Width - Width) / 2,
            area.Top + (area.Height - Height) / 2);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e) {
        base.OnDpiChanged(e);
        QueueDpiLayout();
    }

    protected override void WndProc(ref Message m) {
        base.WndProc(ref m);
    }

    private void ApplyDpiMetrics() {
        if (IsDisposed || Disposing || !IsHandleCreated) return;

        Padding = new Padding(this.S(2));

        _titleBar.Height = this.S((int)Math.Round(52 * PopupContentScale));
        _close.Width = this.S((int)Math.Round(44 * PopupContentScale));

        _title.Padding = new Padding(
            this.S((int)Math.Round(18 * PopupContentScale)),
            0,
            this.S((int)Math.Round(8 * PopupContentScale)),
            0);

        _list.Padding = new Padding(
            this.S((int)Math.Round(22 * PopupContentScale)));

        _list.Gap = (int)Math.Round(12 * PopupContentScale);
    }

    private void QueueDpiLayout() {
        if (IsDisposed || Disposing || !IsHandleCreated || _dpiLayoutPending)
            return;

        _dpiLayoutPending = true;

        try {
            BeginInvoke((Action)(() => {
                _dpiLayoutPending = false;

                if (IsDisposed || Disposing) return;

                ApplyDpiMetrics();
                ApplyWindowSize();
                LayoutCards();

                Invalidate(true);
            }));
        } catch (InvalidOperationException) {
            _dpiLayoutPending = false;
        }
    }

    public void ApplyTheme(Theme theme) {
        if (theme == _theme) return;

        _theme = theme;

        BackColor = theme.Background;
        _titleBar.BackColor = theme.Sidebar;
        _title.ForeColor = theme.Text;

        _close.ForeColor = theme.Muted;
        _close.BackColor = theme.Sidebar;
        _close.FlatAppearance.MouseOverBackColor = theme.Hover;
        _close.FlatAppearance.MouseDownBackColor = theme.Selected;

        _viewport.BackColor = theme.Background;
        _list.BackColor = theme.Background;

        UpdateDevices(_devices, forceRebuild: true);
        Invalidate(true);
    }

    public void UpdateDevices(IReadOnlyList<DeviceView> devices) {
        UpdateDevices(devices, forceRebuild: false);
    }

    private void UpdateDevices(
        IReadOnlyList<DeviceView> devices,
        bool forceRebuild) {

        _devices = devices ?? [];

        var existing = _list.Controls.OfType<DeviceCard>().ToArray();

        var sameDevices = _devices.Count == 0
            ? _list.Controls.Count == 1 && _list.Controls[0] is Label
            : _list.Controls.Count == existing.Length &&
              existing.Length == _devices.Count &&
              existing.Select(card => card.View.Id)
                  .SequenceEqual(_devices.Select(device => device.Id));

        if (sameDevices && !forceRebuild) {
            for (var i = 0; i < existing.Length; i++)
                existing[i].View = _devices[i];

            LayoutCards();
            return;
        }

        _list.SuspendLayout();

        try {
            foreach (Control child in _list.Controls.Cast<Control>().ToArray()) {
                _list.Controls.Remove(child);
                child.Dispose();
            }

            if (_devices.Count == 0) {
                _list.Controls.Add(new Label {
                    Text = L.T(
                        "No supported devices found. Connect a mouse or keyboard and refresh Cheddar."),
                    Font = Theme.Ui(10f),
                    ForeColor = _theme.Muted,
                    BackColor = _theme.Background,
                    AutoSize = true,
                    MaximumSize = new Size(this.S(500), 0),
                    Padding = new Padding(this.S(12)),
                    Margin = Padding.Empty,
                });
            } else {
                foreach (var device in _devices) {
                    _list.Controls.Add(new DeviceCard(
                        _theme,
                        device,
                        () => _threshold(device.Id),
                        flat: false,
                        layoutScale: PopupContentScale) {
                        Margin = Padding.Empty,
                    });
                }
            }
        } finally {
            _list.ResumeLayout(true);
        }

        LayoutCards();
    }

    private void LayoutCards() {
        if (IsDisposed || Disposing || _viewport.ClientSize.Width <= 0)
            return;

        var viewportWidth = _viewport.ClientSize.Width;

        var sideMargin = this.S(24);
        var maxContentWidth = this.S(1000);

        var contentWidth = Math.Min(
            maxContentWidth,
            Math.Max(1, viewportWidth - sideMargin * 2));

        var contentHeight = Math.Max(1, _list.HeightFor(contentWidth));
        var left = Math.Max(0, (viewportWidth - contentWidth) / 2);

        _list.Bounds = new Rectangle(
            left, 0, contentWidth, contentHeight);
    }

    public void CloseForExit() {
        _allowClose = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing) {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }
}