using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using RSBot.Profiles;

namespace RSBot.Views.Controls;

public sealed class ProfileTabItem
{
    public ProfileTabItem(string name)
    {
        Name = name;
        Status = ProfileRuntimeStatus.Offline(name);
    }

    public string Name { get; set; }
    public ProfileRuntimeStatus Status { get; set; }
}

public sealed class ProfileTabEventArgs : EventArgs
{
    public ProfileTabEventArgs(string profile)
    {
        Profile = profile;
    }

    public string Profile { get; }
}

public sealed class ProfileTabContextEventArgs : EventArgs
{
    public ProfileTabContextEventArgs(string profile, Point location)
    {
        Profile = profile;
        Location = location;
    }

    public string Profile { get; }
    public Point Location { get; }
}

public sealed class ProfileTabStrip : Control
{
    private const int TabWidth = 184;
    private const int TabHeight = 48;
    private const int TabGap = 4;
    private readonly List<ProfileTabItem> _items = new();
    private int _scrollOffset;
    private string _selectedProfile;

    public ProfileTabStrip()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint
                | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable,
            true
        );
        Height = 62;
        Dock = DockStyle.Top;
        BackColor = ModernTheme.Surface;
        Font = ModernTheme.BodyFont;
        TabStop = true;
    }

    public event EventHandler<ProfileTabEventArgs> ProfileSelected;
    public event EventHandler AddRequested;
    public event EventHandler<ProfileTabContextEventArgs> ContextRequested;
    public event EventHandler<ProfileTabEventArgs> RenameRequested;

    public string SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (string.Equals(_selectedProfile, value, StringComparison.OrdinalIgnoreCase))
                return;

            _selectedProfile = value;
            EnsureSelectedVisible();
            Invalidate();
        }
    }

    public IReadOnlyList<ProfileTabItem> Items => _items;

    public void SetItems(IEnumerable<ProfileTabItem> items, string selectedProfile)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedProfile = selectedProfile;
        _scrollOffset = 0;
        EnsureSelectedVisible();
        Invalidate();
    }

    public void UpdateStatus(string profile, ProfileRuntimeStatus status)
    {
        var item = _items.FirstOrDefault(candidate =>
            candidate.Name.Equals(profile, StringComparison.OrdinalIgnoreCase)
        );
        if (item == null)
            return;

        item.Status = status;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(ModernTheme.Surface);

        using var borderPen = new Pen(ModernTheme.Border);
        graphics.DrawLine(borderPen, 0, Height - 1, Width, Height - 1);

        var addBounds = new Rectangle(Width - 46, 9, 34, 42);
        var showPrevious = _scrollOffset > 0;
        var showNext = HasMoreTabs();
        var previousBounds = new Rectangle(Width - 106, 15, 24, 30);
        var nextBounds = new Rectangle(Width - 78, 15, 24, 30);

        for (var index = 0; index < _items.Count; index++)
        {
            var x = 10 + (index - _scrollOffset) * (TabWidth + TabGap);
            if (x + TabWidth <= 0 || x >= Width - 112)
                continue;

            var item = _items[index];
            var bounds = new Rectangle(x, 8, TabWidth, TabHeight);
            var selected = string.Equals(item.Name, _selectedProfile, StringComparison.OrdinalIgnoreCase);
            var statusColor = ModernTheme.ForStatus(item.Status?.State, item.Status?.BotRunning == true);

            if (selected)
            {
                using var path = RoundedRectangle(bounds, 9);
                using var brush = new SolidBrush(ModernTheme.SurfaceAlt);
                graphics.FillPath(brush, path);
            }

            using var dotBrush = new SolidBrush(statusColor);
            graphics.FillEllipse(dotBrush, x + 15, 23, 9, 9);

            var nameRect = new Rectangle(x + 32, 12, TabWidth - 42, 20);
            TextRenderer.DrawText(
                graphics,
                Truncate(item.Name, nameRect.Width, ModernTheme.BodyBoldFont),
                ModernTheme.BodyBoldFont,
                nameRect,
                selected ? ModernTheme.Text : ModernTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            );

            var statusRect = new Rectangle(x + 32, 31, TabWidth - 42, 17);
            TextRenderer.DrawText(
                graphics,
                Truncate(item.Status?.DisplayState ?? "Offline", statusRect.Width, ModernTheme.CaptionFont),
                ModernTheme.CaptionFont,
                statusRect,
                ModernTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            );

            if (selected)
            {
                using var accentPen = new Pen(ModernTheme.Accent, 2);
                graphics.DrawLine(accentPen, x + 12, Height - 2, x + TabWidth - 12, Height - 2);
            }
        }

        if (showPrevious)
            DrawArrow(graphics, previousBounds, false);
        if (showNext)
            DrawArrow(graphics, nextBounds, true);

        using var addPath = RoundedRectangle(addBounds, 9);
        using var addBrush = new SolidBrush(ModernTheme.SurfaceHover);
        graphics.FillPath(addBrush, addPath);
        using var addPen = new Pen(ModernTheme.Border);
        graphics.DrawPath(addPen, addPath);
        using var plusPen = new Pen(ModernTheme.Text, 1.75F);
        graphics.DrawLine(plusPen, addBounds.Left + 11, addBounds.Top + 21, addBounds.Right - 11, addBounds.Top + 21);
        graphics.DrawLine(plusPen, addBounds.Left + 17, addBounds.Top + 15, addBounds.Left + 17, addBounds.Bottom - 15);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();

        var addBounds = new Rectangle(Width - 46, 9, 34, 42);
        if (addBounds.Contains(e.Location))
        {
            AddRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (_scrollOffset > 0 && new Rectangle(Width - 106, 15, 24, 30).Contains(e.Location))
        {
            _scrollOffset--;
            Invalidate();
            return;
        }

        if (HasMoreTabs() && new Rectangle(Width - 78, 15, 24, 30).Contains(e.Location))
        {
            _scrollOffset++;
            Invalidate();
            return;
        }

        var index = GetTabIndexAt(e.Location);
        if (index < 0)
            return;

        var profile = _items[index].Name;
        if (e.Button == MouseButtons.Right)
        {
            ContextRequested?.Invoke(this, new ProfileTabContextEventArgs(profile, PointToScreen(e.Location)));
            return;
        }

        if (e.Button == MouseButtons.Left)
        {
            SelectedProfile = profile;
            ProfileSelected?.Invoke(this, new ProfileTabEventArgs(profile));
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var index = GetTabIndexAt(e.Location);
        if (index >= 0)
            RenameRequested?.Invoke(this, new ProfileTabEventArgs(_items[index].Name));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta < 0 && HasMoreTabs())
            _scrollOffset++;
        else if (e.Delta > 0 && _scrollOffset > 0)
            _scrollOffset--;

        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        EnsureSelectedVisible();
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0)
            return;

        var selectedIndex = _items.FindIndex(item =>
            item.Name.Equals(_selectedProfile, StringComparison.OrdinalIgnoreCase)
        );
        if (e.KeyCode == Keys.Right)
            Select((selectedIndex + 1) % _items.Count);
        else if (e.KeyCode == Keys.Left)
            Select((selectedIndex - 1 + _items.Count) % _items.Count);
        else if (e.KeyCode == Keys.Home)
            Select(0);
        else if (e.KeyCode == Keys.End)
            Select(_items.Count - 1);
    }

    private void Select(int index)
    {
        if (index < 0 || index >= _items.Count)
            return;

        SelectedProfile = _items[index].Name;
        ProfileSelected?.Invoke(this, new ProfileTabEventArgs(_selectedProfile));
    }

    private int GetTabIndexAt(Point point)
    {
        for (var index = 0; index < _items.Count; index++)
        {
            var x = 10 + (index - _scrollOffset) * (TabWidth + TabGap);
            var bounds = new Rectangle(x, 8, TabWidth, TabHeight);
            if (bounds.Contains(point))
                return index;
        }

        return -1;
    }

    private bool HasMoreTabs()
    {
        var visibleCount = Math.Max(1, (Width - 122) / (TabWidth + TabGap));
        return _scrollOffset + visibleCount < _items.Count;
    }

    private void EnsureSelectedVisible()
    {
        var selectedIndex = _items.FindIndex(item =>
            item.Name.Equals(_selectedProfile, StringComparison.OrdinalIgnoreCase)
        );
        if (selectedIndex < 0)
            return;

        var visibleCount = Math.Max(1, (Width - 122) / (TabWidth + TabGap));
        if (selectedIndex < _scrollOffset)
            _scrollOffset = selectedIndex;
        else if (selectedIndex >= _scrollOffset + visibleCount)
            _scrollOffset = selectedIndex - visibleCount + 1;
    }

    private static void DrawArrow(Graphics graphics, Rectangle bounds, bool right)
    {
        using var brush = new SolidBrush(ModernTheme.SurfaceHover);
        graphics.FillRectangle(brush, bounds);
        using var pen = new Pen(ModernTheme.Muted, 1.5F);
        var middleY = bounds.Top + bounds.Height / 2;
        if (right)
        {
            graphics.DrawLine(pen, bounds.Left + 7, middleY - 5, bounds.Left + 13, middleY);
            graphics.DrawLine(pen, bounds.Left + 13, middleY, bounds.Left + 7, middleY + 5);
        }
        else
        {
            graphics.DrawLine(pen, bounds.Right - 7, middleY - 5, bounds.Right - 13, middleY);
            graphics.DrawLine(pen, bounds.Right - 13, middleY, bounds.Right - 7, middleY + 5);
        }
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static string Truncate(string text, int width, Font font)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        if (TextRenderer.MeasureText(text, font).Width <= width)
            return text;

        while (text.Length > 1 && TextRenderer.MeasureText(text + "…", font).Width > width)
            text = text.Substring(0, text.Length - 1);

        return text + "…";
    }
}
