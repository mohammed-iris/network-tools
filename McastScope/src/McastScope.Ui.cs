// McastScope - native Windows UI (same style as MyDHCP). Compiled together with McastScope.Engine.cs.
// Written for the C# 5 compiler that ships with Windows (no newer syntax).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// ============================================================ theme

static class Theme
{
    public static bool Dark;
    public static Color Bg, Sidebar, Surface, Input, Border, Text, SubText, Accent, AccentHover, AccentText, AccentSoft, Good, Warn, Bad, Routed, Local, Info;
    public static Font Base, Semi, Small, SmallSemi, CardTitle, PageTitle, Big, Icon, Mono;

    public static float S = 1f;   // display scale: 1.25 at 125%
    public static int Px(int v) { return (int)Math.Round(v * S); }
    public static float Pf(float v) { return v * S; }

    static Color H(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
    public static Color Mix(Color a, Color b, double t)
    {
        return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static void Init(string forced)
    {
        if (forced == "dark") Dark = true;
        else if (forced == "light") Dark = false;
        else
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k != null ? k.GetValue("AppsUseLightTheme") : null;
                    Dark = v is int && (int)v == 0;
                }
            }
            catch { }
        }
        if (Dark)
        {
            Bg = H(0x202020); Sidebar = H(0x1A1A1A); Surface = H(0x2B2B2B); Input = H(0x1F1F1F); Border = H(0x3A3A3A);
            Text = H(0xF3F3F3); SubText = H(0xA8A8A8); Accent = H(0x4CC2FF); AccentHover = H(0x72CFFF); AccentText = H(0x0B1A24);
            AccentSoft = H(0x1D3646); Good = H(0x6CCB5F); Warn = H(0xF2C14E); Bad = H(0xFF8F8F); Routed = H(0xC3A6FF); Local = H(0x4FD1B5); Info = H(0x8DB4D9);
        }
        else
        {
            Bg = H(0xF3F3F3); Sidebar = H(0xEBEBEB); Surface = H(0xFFFFFF); Input = H(0xFBFBFB); Border = H(0xE0E0E0);
            Text = H(0x1B1B1B); SubText = H(0x5F5F5F); Accent = H(0x005FB8); AccentHover = H(0x1A70C2); AccentText = Color.White;
            AccentSoft = H(0xDDEBF8); Good = H(0x107C10); Warn = H(0x9D5D00); Bad = H(0xC42B1C); Routed = H(0x6B3FA0); Local = H(0x00796B); Info = H(0x3A6EA5);
        }
        Base = new Font("Segoe UI", 9.5f);
        Semi = new Font("Segoe UI Semibold", 9.5f);
        Small = new Font("Segoe UI", 8.75f);
        SmallSemi = new Font("Segoe UI Semibold", 8.25f);
        CardTitle = new Font("Segoe UI Semibold", 11f);
        PageTitle = new Font("Segoe UI Semibold", 20f);
        Big = new Font("Segoe UI Semibold", 18f);
        Icon = new Font("Segoe MDL2 Assets", 11f);
        Mono = new Font("Consolas", 9.5f);
    }

    public static Color LevelColor(string level)
    {
        switch (level)
        {
            case "ok": return Good;
            case "warn": return Warn;
            case "err": return Bad;
            case "routed": return Routed;
            case "local": return Local;
            case "dim": return SubText;
            default: return Info;
        }
    }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color ParentBg(Control c) { return c.Parent != null ? c.Parent.BackColor : Bg; }

    // Draws a small rounded label; returns its width.
    public static int Pill(Graphics g, string text, Color c, int x, int cy, Color under)
    {
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        Size ts = TextRenderer.MeasureText(g, text, SmallSemi, Size.Empty, flags);
        int w = ts.Width + Px(14), h = Px(20);
        var r = new RectangleF(x, cy - h / 2f, w, h);
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Round(r, h / 2f))
        using (var b = new SolidBrush(Mix(under, c, Dark ? 0.22 : 0.14))) g.FillPath(b, p);
        g.SmoothingMode = old;
        TextRenderer.DrawText(g, text, SmallSemi, new Rectangle(x, (int)r.Y, w, h), c, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return w;
    }

    public static void StyleGrid(DataGridView g)
    {
        typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(g, true, null);
        g.BorderStyle = BorderStyle.None;
        g.BackgroundColor = Surface;
        g.GridColor = Border;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersDefaultCellStyle.BackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.ForeColor = SubText;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.SelectionForeColor = SubText;
        g.ColumnHeadersDefaultCellStyle.Font = Semi;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(Px(6), 0, 0, 0);
        g.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        g.ColumnHeadersHeight = Px(36);
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.DefaultCellStyle.BackColor = Surface;
        g.DefaultCellStyle.ForeColor = Text;
        g.DefaultCellStyle.SelectionBackColor = AccentSoft;
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.DefaultCellStyle.Font = Base;
        g.DefaultCellStyle.Padding = new Padding(Px(6), 0, 0, 0);
        g.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        g.RowTemplate.Height = Px(32);
        g.RowHeadersVisible = false;
        g.AllowUserToResizeRows = false;
        g.AllowUserToAddRows = false;
        g.AllowUserToDeleteRows = false;
        g.ReadOnly = true;
        g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        g.MultiSelect = false;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        g.Dock = DockStyle.Fill;
    }
}

// ============================================================ controls

class Card : Panel
{
    public string Title = "", Note = "";
    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }
    public void SetNote(string n) { if (n == Note) return; Note = n; Invalidate(); }
    protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Theme.ParentBg(this)); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.Pf(8)))
        {
            using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
            using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
        }
        if (Title.Length > 0)
        {
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, Title, Theme.CardTitle, new Point(Theme.Px(18), Theme.Px(14)), Theme.Text, flags);
            if (Note.Length > 0)
            {
                int tw = TextRenderer.MeasureText(g, Title, Theme.CardTitle, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                int x = Theme.Px(18) + tw + Theme.Px(14);
                TextRenderer.DrawText(g, Note, Theme.Small, new Rectangle(x, Theme.Px(16), Width - x - Theme.Px(16), Theme.Px(20)), Theme.SubText, flags);
            }
        }
    }
}

class Tile : Card
{
    public string Caption = "", Value = "-", Sub = "";
    public Color ValueColor = Color.Empty;
    public void Set(string value, string sub, Color color)
    {
        if (value == Value && sub == Sub && color == ValueColor) return;
        Value = value; Sub = sub; ValueColor = color; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        Func<int, int> P = Theme.Px;
        TextRenderer.DrawText(g, Caption, Theme.Base, new Rectangle(P(18), P(14), Width - P(30), P(20)), Theme.SubText, flags);
        TextRenderer.DrawText(g, Value, Theme.Big, new Rectangle(P(16), P(36), Width - P(28), P(36)), ValueColor.IsEmpty ? Theme.Text : ValueColor, flags);
        TextRenderer.DrawText(g, Sub, Theme.Small, new Rectangle(P(18), P(74), Width - P(30), P(20)), Theme.SubText, flags);
    }
}

enum BtnKind { Primary, Secondary, Danger }

class ModernButton : Control
{
    public BtnKind Kind = BtnKind.Secondary;
    public string Glyph = "";
    bool hover, down;

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        Cursor = Cursors.Hand;
        Size = new Size(120, 34);
        Font = Theme.Semi;
        TabStop = true;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); base.OnKeyUp(e); }
    public void Set(BtnKind kind, string text, string glyph)
    {
        if (kind == Kind && text == Text && glyph == Glyph) return;
        Kind = kind; Glyph = glyph; Text = text; Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBg(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color bg, fg, border = Color.Empty;
        if (!Enabled) { bg = Theme.Mix(Theme.ParentBg(this), Theme.Text, 0.08); fg = Theme.SubText; }
        else if (Kind == BtnKind.Primary) { bg = hover ? Theme.AccentHover : Theme.Accent; fg = Theme.AccentText; }
        else if (Kind == BtnKind.Danger) { bg = hover ? Theme.Mix(Theme.Bad, Color.White, 0.12) : Theme.Bad; fg = Theme.Dark ? Color.Black : Color.White; }
        else { bg = hover ? Theme.Mix(Theme.Surface, Theme.Text, 0.07) : Theme.Mix(Theme.Surface, Theme.Text, 0.02); fg = Theme.Text; border = Theme.Border; }
        if (down && Enabled) bg = Theme.Mix(bg, Color.Black, 0.12);
        using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.Pf(6)))
        {
            using (var b = new SolidBrush(bg)) g.FillPath(b, p);
            if (!border.IsEmpty) using (var pen = new Pen(border)) g.DrawPath(pen, p);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Theme.Accent, Theme.Pf(2f))) g.DrawPath(pen, p);
        }
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        if (Glyph.Length > 0)
        {
            int gw = Theme.Px(18), gap = Theme.Px(8);
            Size ts = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
            int total = gw + gap + ts.Width;
            int x = Math.Max(Theme.Px(8), (Width - total) / 2);
            TextRenderer.DrawText(g, Glyph, Theme.Icon, new Rectangle(x, 0, gw, Height), fg, flags | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x + gw + gap, 0, Width - x - gw - gap, Height), fg, flags);
        }
        else TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, flags | TextFormatFlags.HorizontalCenter);
    }
}

class Field : Panel
{
    public readonly TextBox Box = new TextBox();
    bool focus;
    string cue = "";
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

    public Field()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 34;
        BackColor = Theme.Input;
        Box.BorderStyle = BorderStyle.None;
        Box.BackColor = Theme.Input;
        Box.ForeColor = Theme.Text;
        Box.Font = Theme.Base;
        Controls.Add(Box);
        Box.GotFocus += delegate { focus = true; Invalidate(); };
        Box.LostFocus += delegate { focus = false; Invalidate(); };
        Box.HandleCreated += delegate { if (cue != "") SendMessage(Box.Handle, 0x1501, (IntPtr)1, cue); };
        Cursor = Cursors.IBeam;
        Click += delegate { Box.Focus(); };
    }
    public string Cue
    {
        get { return cue; }
        set { cue = value ?? ""; if (Box.IsHandleCreated) SendMessage(Box.Handle, 0x1501, (IntPtr)1, cue); }
    }
    public override string Text { get { return Box.Text; } set { Box.Text = value; } }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = Theme.Px(11);
        Box.SetBounds(pad, (Height - Box.Height) / 2, Width - 2 * pad, Box.Height);
        if (!Box.Focused) { Box.SelectionStart = 0; Box.SelectionLength = 0; }
    }
    protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Theme.ParentBg(this)); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.Pf(5)))
        {
            using (var b = new SolidBrush(BackColor)) g.FillPath(b, p);
            using (var pen = new Pen(focus ? Theme.Mix(Theme.Border, Theme.Accent, 0.5) : Theme.Border)) g.DrawPath(pen, p);
            if (focus)
            {
                g.SetClip(p);
                int line = Theme.Px(2);
                using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, Height - line, Width, line);
                g.ResetClip();
            }
        }
    }
}

class NavButton : Control
{
    public string Glyph = "";
    public bool Selected;
    bool hover;
    public NavButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 40;
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBg(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Func<float, float> F = Theme.Pf;
        Func<int, int> P = Theme.Px;
        if (Selected || hover)
        {
            using (var p = Theme.Round(new RectangleF(F(2), F(2), Width - F(4), Height - F(4)), F(6)))
            using (var b = new SolidBrush(Theme.Mix(Theme.Sidebar, Theme.Text, Selected ? 0.09 : 0.05))) g.FillPath(b, p);
        }
        if (Selected)
            using (var p = Theme.Round(new RectangleF(F(3), Height / 2f - F(8), F(3), F(16)), F(1.5f)))
            using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g, Glyph, Theme.Icon, new Rectangle(P(16), 0, P(22), Height), Selected ? Theme.Accent : Theme.Text, flags | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, Text, Selected ? Theme.Semi : Theme.Base, new Rectangle(P(48), 0, Width - P(52), Height), Theme.Text, flags);
    }
}

class StatusPill : Control
{
    public bool On;
    public StatusPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 30;
    }
    public void Set(bool on, string text) { if (on == On && text == Text) return; On = on; Text = text; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBg(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color c = On ? Theme.Good : Theme.SubText;
        using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Height / 2f))
        using (var b = new SolidBrush(Theme.Mix(Theme.ParentBg(this), c, 0.14))) g.FillPath(b, p);
        using (var b = new SolidBrush(c)) g.FillEllipse(b, Theme.Pf(12), Height / 2f - Theme.Pf(4), Theme.Pf(8), Theme.Pf(8));
        TextRenderer.DrawText(g, Text, Theme.Semi, new Rectangle(Theme.Px(28), 0, Width - Theme.Px(32), Height), Theme.Text,
                              TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}

// Bandwidth over the last 3 minutes.
class Chart : Control
{
    List<double[]> pts = new List<double[]>();
    public Chart() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
    public void SetData(List<double[]> hist) { pts = hist; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBg(this));
        Func<int, int> P = Theme.Px;
        int labelW = P(84);
        var plot = new RectangleF(labelW, P(4), Width - labelW - 1, Height - P(26));
        double max = 1;
        foreach (var p in pts) max = Math.Max(max, p[2]);
        max = Nice(max);
        using (var pen = new Pen(Theme.Mix(Theme.Surface, Theme.Text, 0.10)))
        {
            pen.DashStyle = DashStyle.Dash;
            for (int i = 0; i <= 2; i++)
            {
                float y = plot.Y + plot.Height * i / 2f;
                g.DrawLine(pen, plot.X, y, plot.Right, y);
                string lab = U.Rate(max * (2 - i) / 2.0).Trim() + "b/s";
                TextRenderer.DrawText(g, lab, Theme.Small, new Rectangle(0, (int)y - P(9), labelW - P(10), P(18)), Theme.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        TextRenderer.DrawText(g, "3 min ago", Theme.Small, new Point(labelW, Height - P(18)), Theme.SubText, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "now", Theme.Small, new Rectangle(0, Height - P(18), Width, P(18)), Theme.SubText, TextFormatFlags.Right | TextFormatFlags.NoPadding);
        if (pts.Count < 2) return;
        double tEnd = pts[pts.Count - 1][0], tStart = tEnd - 180;
        var line = new List<PointF>();
        foreach (var p in pts)
        {
            if (p[0] < tStart) continue;
            float x = plot.X + (float)((p[0] - tStart) / 180.0) * plot.Width;
            float y = plot.Bottom - (float)(p[2] / max) * plot.Height;
            line.Add(new PointF(x, y));
        }
        if (line.Count < 2) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var area = new List<PointF>(line);
        area.Add(new PointF(line[line.Count - 1].X, plot.Bottom));
        area.Add(new PointF(line[0].X, plot.Bottom));
        using (var b = new SolidBrush(Color.FromArgb(Theme.Dark ? 60 : 40, Theme.Accent))) g.FillPolygon(b, area.ToArray());
        using (var pen = new Pen(Theme.Accent, Theme.Pf(1.8f)) { LineJoin = LineJoin.Round }) g.DrawLines(pen, line.ToArray());
    }
    static double Nice(double v)
    {
        double e = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (double m in new[] { 1, 2, 2.5, 5, 10 }) if (m * e >= v) return m * e;
        return 10 * e;
    }
}

// A list of coloured messages (alarms, diagnose results).
class MessageList : Control
{
    List<Msg> items = new List<Msg>();
    public string EmptyText = "", EmptyLevel = "dim", MoreHint = "";
    public MessageList() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
    public void SetItems(List<Msg> list)
    {
        if (list.Count == items.Count && list.Zip(items, (a, b) => a.Level == b.Level && a.Text == b.Text).All(x => x)) return;
        items = list; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBg(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Func<int, int> P = Theme.Px;
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        if (items.Count == 0)
        {
            TextRenderer.DrawText(g, EmptyText, Theme.Base, new Rectangle(0, P(4), Width, P(40)), Theme.LevelColor(EmptyLevel), flags);
            return;
        }
        int y = 0;
        for (int i = 0; i < items.Count; i++)
        {
            var m = items[i];
            Color c = Theme.LevelColor(m.Level);
            int textW = Width - P(30);
            int th = TextRenderer.MeasureText(g, m.Text, Theme.Base, new Size(textW, 10000), flags).Height;
            int h = th + P(16);
            int reserve = i < items.Count - 1 ? P(24) : 0;   // room for the "+ N more" line
            if (y + h + reserve > Height && i > 0)
            {
                TextRenderer.DrawText(g, "+ " + (items.Count - i) + " more" + MoreHint, Theme.Small, new Point(P(4), y), Theme.SubText);
                break;
            }
            var r = new RectangleF(0, y, Width - 1, h);
            using (var p = Theme.Round(r, Theme.Pf(6)))
            using (var b = new SolidBrush(Theme.Mix(Theme.Surface, c, Theme.Dark ? 0.12 : 0.07))) g.FillPath(b, p);
            using (var b = new SolidBrush(c)) g.FillRectangle(b, 0, y + P(6), P(3), h - P(12));
            TextRenderer.DrawText(g, m.Text, Theme.Base, new Rectangle(P(16), y + P(8), textW, th + P(2)), Theme.Text, flags);
            y += h + P(6);
        }
    }
}

// Sources -> groups -> this card.
class TopoStream { public string Src, Group, Verdict, SrcNote, GroupNote; public int Dport; public double Pps; public bool Stopped, Joined; }
class TopoRouter { public string Ip, Protos; public bool Dr; }

class TopoView : Control
{
    List<TopoStream> st = new List<TopoStream>();
    List<TopoRouter> routers = new List<TopoRouter>();
    string nicText = "";
    public TopoView() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

    public void SetData(List<TopoStream> streams, List<TopoRouter> rs, string nic)
    {
        st = streams; routers = rs; nicText = nic;
        int n = Math.Max(Math.Min(30, st.Select(s => s.Src).Distinct().Count()), Math.Min(30, st.Select(s => s.Group).Distinct().Count()));
        int h = st.Count == 0 ? Theme.Px(80) : TopY() + Math.Max(n, 1) * Theme.Px(32) + Theme.Px(40);
        if (Height != h) Height = h;
        Invalidate();
    }
    int TopY() { return routers.Count > 0 ? Theme.Px(78) : Theme.Px(30); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBg(this));
        Func<int, int> P = Theme.Px;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        if (st.Count == 0) { TextRenderer.DrawText(g, "No recent streams to draw. Start a capture, or replay a file.", Theme.Base, new Point(P(4), P(20)), Theme.SubText); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var srcs = st.Select(s => s.Src).Distinct().Take(30).ToList();
        var grps = st.Select(s => s.Group).Distinct().Take(30).ToList();
        int n = Math.Max(srcs.Count, grps.Count);
        int rowH = P(32), top = TopY();
        int W = Width;
        int xs = P(4), srcW = Math.Min(P(230), W / 4), grpW = Math.Min(P(240), W / 4), nicW = P(160);
        int xg = (int)(W * 0.42), xn = W - nicW - P(4);
        Func<int, float> sy = i => top + i * rowH + (n - srcs.Count) * rowH / 2f + rowH / 2f;
        Func<int, float> gy = i => top + i * rowH + (n - grps.Count) * rowH / 2f + rowH / 2f;
        float ny = top + n * rowH / 2f;
        Color boxFill = Theme.Mix(Theme.Surface, Theme.Text, 0.04);

        // routers band
        int rx = xs;
        foreach (var r in routers.Take(8))
        {
            var rr = new RectangleF(rx, P(8), P(150), P(46));
            using (var p = Theme.Round(rr, Theme.Pf(6)))
            {
                using (var b = new SolidBrush(boxFill)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Routed)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, r.Ip + (r.Dr ? "  (DR)" : ""), Theme.Semi, new Rectangle(rx + P(10), P(12), P(134), P(20)), Theme.Text, flags);
            TextRenderer.DrawText(g, r.Protos, Theme.Small, new Rectangle(rx + P(10), P(32), P(134), P(18)), Theme.SubText, flags);
            rx += P(160);
            if (rx + P(150) > W) break;
        }

        // links source -> group
        foreach (var s in st)
        {
            int i = srcs.IndexOf(s.Src), j = grps.IndexOf(s.Group);
            if (i < 0 || j < 0) continue;
            Color c = s.Verdict == "routed" ? Theme.Routed : s.Verdict == "local" ? Theme.Local : Theme.SubText;
            float w = Theme.Pf((float)Math.Min(5, 1 + Math.Log10(1 + s.Pps)));
            float x1 = xs + srcW, x2 = xg, mid = (x1 + x2) / 2;
            using (var pen = new Pen(Color.FromArgb(s.Stopped ? 70 : 190, c), w))
                g.DrawBezier(pen, x1, sy(i), mid, sy(i), mid, gy(j), x2, gy(j));
        }
        // links group -> this card
        foreach (var grp in grps)
        {
            int j = grps.IndexOf(grp);
            bool joined = st.Where(s => s.Group == grp).Any(s => s.Joined);
            float x1 = xg + grpW, x2 = xn, mid = (x1 + x2) / 2;
            using (var pen = new Pen(Color.FromArgb(140, Theme.Accent), Theme.Pf(1.3f)))
            {
                if (!joined) pen.DashPattern = new[] { 4f, 3f };
                g.DrawBezier(pen, x1, gy(j), mid, gy(j), mid, ny, x2, ny);
            }
        }
        // boxes
        for (int i = 0; i < srcs.Count; i++)
        {
            var s = st.First(z => z.Src == srcs[i]);
            Box(g, new RectangleF(xs, sy(i) - P(12), srcW, P(24)), boxFill, Theme.Border);
            DrawPair(g, srcs[i], s.SrcNote, xs + P(8), (int)sy(i), srcW - P(14));
        }
        for (int j = 0; j < grps.Count; j++)
        {
            var s = st.First(z => z.Group == grps[j]);
            Box(g, new RectangleF(xg, gy(j) - P(12), grpW, P(24)), boxFill, Theme.Border);
            DrawPair(g, grps[j], s.GroupNote, xg + P(8), (int)gy(j), grpW - P(14));
        }
        var nr = new RectangleF(xn, ny - P(22), nicW, P(44));
        Box(g, nr, Theme.Accent, Theme.Accent);
        TextRenderer.DrawText(g, "This card", Theme.Semi, new Rectangle(xn + P(12), (int)ny - P(20), nicW - P(20), P(20)), Theme.AccentText, flags);
        TextRenderer.DrawText(g, nicText, Theme.Small, new Rectangle(xn + P(12), (int)ny, nicW - P(20), P(18)), Theme.AccentText, flags);
        int fy = Height - P(22);
        TextRenderer.DrawText(g, "SOURCES", Theme.SmallSemi, new Point(xs, fy), Theme.SubText);
        TextRenderer.DrawText(g, "GROUPS", Theme.SmallSemi, new Point(xg, fy), Theme.SubText);
        TextRenderer.DrawText(g, "THIS PC", Theme.SmallSemi, new Point(xn, fy), Theme.SubText);
    }

    static void Box(Graphics g, RectangleF r, Color fill, Color line)
    {
        using (var p = Theme.Round(r, Theme.Pf(5)))
        {
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            using (var pen = new Pen(line)) g.DrawPath(pen, p);
        }
    }
    static void DrawPair(Graphics g, string main, string note, int x, int cy, int w)
    {
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        int mw = Math.Min(w, TextRenderer.MeasureText(g, main, Theme.Base, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Theme.Px(2));
        TextRenderer.DrawText(g, main, Theme.Base, new Rectangle(x, cy - Theme.Px(10), mw, Theme.Px(20)), Theme.Text, flags);
        if (!string.IsNullOrEmpty(note) && w - mw > Theme.Px(30))
            TextRenderer.DrawText(g, note, Theme.Small, new Rectangle(x + mw + Theme.Px(8), cy - Theme.Px(10), w - mw - Theme.Px(8), Theme.Px(20)), Theme.SubText, flags);
    }
}

// ============================================================ data for lists

class NicItem
{
    public string Id, Name, Description, Kind, Ip = "", Mac = "";
    public int Index = -1, Index6;
    public bool Up;
    public List<Net> Nets = new List<Net>();
    public override string ToString()
    {
        string state = Ip != "" ? Ip : (Up ? "no IPv4 address" : "not connected");
        return Name + "   ·   " + Kind + "   ·   " + state;
    }
}

class RowData
{
    public string Key;
    public object[] Values;
    public bool Dim, Estimated;
}

// ============================================================ main window

class MainForm : Form
{
    const int PageW = 1040, PageH = 700;

    readonly Engine engine = new Engine();
    readonly Capture capture;
    readonly string configPath = Path.Combine(Application.StartupPath, "McastScope.ini");

    Panel sidebar = new Panel(), content = new Panel();
    readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
    readonly Dictionary<string, NavButton> navs = new Dictionary<string, NavButton>();
    string currentPage = "";
    StatusPill pill = new StatusPill();
    Label lblNote = new Label();
    ModernButton btnStartStop = new ModernButton();

    // overview
    ComboBox cboIface = new ComboBox(), cboSpeed = new ComboBox();
    Field fFilter = new Field(), fSubnet = new Field();
    ModernButton btnReplay = new ModernButton(), btnClear = new ModernButton();
    Tile tStreams = new Tile(), tTraffic = new Tile(), tQuerier = new Tile(), tDr = new Tile();
    Chart chart = new Chart();
    Card chartCard, alarmCard;
    MessageList alarms = new MessageList();

    // streams
    Field fStreamFilter = new Field();
    CheckBox chkHideCtl = new CheckBox(), chkHideIdle = new CheckBox();
    DataGridView gStreams = new DataGridView();
    TextBox txtDetail = new TextBox();
    string selStream;

    // control plane
    DataGridView gQ = new DataGridView(), gR = new DataGridView(), gG = new DataGridView();

    // topology
    CheckBox chkTopoCtl = new CheckBox();
    TopoView topo = new TopoView();

    // events
    ComboBox cboKind = new ComboBox();
    Field fEventSearch = new Field();
    DataGridView gEvents = new DataGridView();
    long lastEventSeq = -1;
    int lastEventGen = -1;
    bool eventsDirty = true;

    // join & diagnose
    Field fJoinGroup = new Field(), fJoinSource = new Field(), fDiagGroup = new Field(), fDiagSource = new Field();
    ModernButton btnJoin = new ModernButton(), btnLeave = new ModernButton(), btnDiag = new ModernButton();
    DataGridView gJoins = new DataGridView();
    Label lblOsJoins = new Label();
    MessageList diag = new MessageList();

    // sender
    Field fsGroup = new Field(), fsPort = new Field(), fsPps = new Field(), fsSize = new Field(), fsTtl = new Field(), fsDscp = new Field();
    ModernButton btnSend = new ModernButton(), btnSendStop = new ModernButton();
    Label lblSendStatus = new Label();

    // labels & export
    Field flCidr = new Field(), flPort = new Field(), flName = new Field(), fStopSecs = new Field(), fStorm = new Field();
    ModernButton btnLabelAdd = new ModernButton(), btnLabelDel = new ModernButton(), btnPcap = new ModernButton(), btnCsv = new ModernButton(), btnApply = new ModernButton();
    DataGridView gLabels = new DataGridView();
    Label lblFrames = new Label();
    int labelsShown = -1;

    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    int ticks;
    bool readingJoins;
    string adapterSignature = "", savedIface = "";
    bool loadingIfaces;
    DateTime noteUntil = DateTime.MinValue;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = Theme.Dark ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4);
        }
        catch { }
    }

    public MainForm()
    {
        capture = new Capture(engine);
        engine.LabelsFile = Path.Combine(Application.StartupPath, "McastScope.labels");
        engine.LoadLabels();

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "McastScope";
        Font = Theme.Base;
        ForeColor = Theme.Text;
        BackColor = Theme.Bg;
        ClientSize = new Size(220 + PageW + 64, PageH + 48);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        BuildSidebar();
        content.BackColor = Theme.Bg;
        content.Padding = new Padding(32, 24, 32, 24);
        content.Size = new Size(PageW + 64, PageH + 48);
        content.Dock = DockStyle.Fill;
        Controls.Add(content);
        Controls.Add(sidebar);

        BuildOverview();
        BuildStreams();
        BuildControl();
        BuildTopology();
        BuildEvents();
        BuildJoin();
        BuildSender();
        BuildLabels();

        timer.Interval = 1000;
        timer.Tick += delegate { OnTick(); };
        LoadConfig();
        LoadInterfaces();
        ShowPage("overview");
        Shown += delegate { ActiveControl = null; ClampLabels(this); };
        FormClosing += delegate
        {
            SaveConfig();
            capture.Stop();
            if (engine.Sender != null) engine.Sender.Stop();
            engine.LeaveAll();
        };
        ResumeLayout(false);
        PerformLayout();
        MinimumSize = new Size(Theme.Px(1100), Theme.Px(700));
        RefreshAll();
        timer.Start();
    }

    // ------------------------------------------------------------ layout helpers

    void BuildSidebar()
    {
        sidebar.BackColor = Theme.Sidebar;
        sidebar.Size = new Size(220, PageH + 48);
        sidebar.Dock = DockStyle.Left;
        var logo = new Label { Text = "", Font = new Font("Segoe MDL2 Assets", 16f), ForeColor = Theme.Accent, AutoSize = true, Location = new Point(18, 24) };
        var name = new Label { Text = "McastScope", Font = new Font("Segoe UI Semibold", 14f), AutoSize = true, Location = new Point(50, 18) };
        var sub = new Label { Text = "Multicast investigator", ForeColor = Theme.SubText, AutoSize = true, Location = new Point(52, 44) };
        sidebar.Controls.AddRange(new Control[] { logo, name, sub });

        var items = new[]
        {
            new[] { "overview", "Overview", "" },
            new[] { "streams", "Streams", "" },
            new[] { "control", "Control plane", "" },
            new[] { "topology", "Topology", "" },
            new[] { "events", "Events", "" },
            new[] { "join", "Join & diagnose", "" },
            new[] { "sender", "Test sender", "" },
            new[] { "labels", "Labels & export", "" },
        };
        int y = 86;
        foreach (var it in items)
        {
            var key = it[0];
            var nb = new NavButton { Text = it[1], Glyph = it[2], Location = new Point(8, y), Width = 204 };
            nb.Click += delegate { ShowPage(key); };
            sidebar.Controls.Add(nb);
            navs[key] = nb;
            y += 42;
        }
        lblNote.SetBounds(14, sidebar.Height - 196, 192, 76);
        lblNote.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        lblNote.ForeColor = Theme.SubText;
        lblNote.TextAlign = ContentAlignment.BottomLeft;
        lblNote.UseMnemonic = false;
        pill.SetBounds(12, sidebar.Height - 112, 196, 30);
        pill.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        btnStartStop.SetBounds(12, sidebar.Height - 70, 196, 44);
        btnStartStop.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        btnStartStop.Font = new Font("Segoe UI Semibold", 10.5f);
        btnStartStop.Click += delegate { if (engine.Cap.Running) StopCapture(); else StartCapture(); };
        sidebar.Controls.Add(lblNote);
        sidebar.Controls.Add(pill);
        sidebar.Controls.Add(btnStartStop);
        LabelsBehind(sidebar);
    }

    Panel NewPage(string key, string title, string subtitle)
    {
        var p = new Panel { BackColor = Theme.Bg, Size = new Size(PageW, PageH), Visible = false };
        p.Controls.Add(new Label { Text = title, Font = Theme.PageTitle, AutoSize = true, Location = new Point(-2, 0), UseMnemonic = false });
        p.Controls.Add(new Label { Text = subtitle, ForeColor = Theme.SubText, AutoSize = false, Location = new Point(0, 44), Size = new Size(PageW, 22), UseMnemonic = false,
                                   Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, AutoEllipsis = true });
        pages[key] = p;
        return p;
    }

    void AddPage(Panel p) { LabelsBehind(p); p.Dock = DockStyle.Fill; content.Controls.Add(p); }

    // Labels are scaled a little wider than their neighbours at 125%; keep them behind so they never cover an input or button.
    static void LabelsBehind(Control parent)
    {
        foreach (var c in parent.Controls.Cast<Control>().ToList())
        {
            if (c is Label) c.SendToBack();
            else LabelsBehind(c);
        }
    }

    // Keeps every label inside its card, and lets it follow the card's width from then on.
    static void ClampLabels(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            var l = c as Label;
            if (l != null && !l.AutoSize && parent is Card)
            {
                int max = parent.ClientSize.Width - Theme.Px(16);
                if (l.Right > max && max - l.Left > Theme.Px(40))
                {
                    l.Width = max - l.Left;
                    l.Anchor |= AnchorStyles.Right;
                    l.Anchor |= AnchorStyles.Left;
                }
            }
            ClampLabels(c);
        }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

    // Dark scroll bars for text boxes and grids (Windows 10 1809+).
    static void DarkScroll(Control c)
    {
        if (!Theme.Dark) return;
        c.HandleCreated += delegate { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
        var g = c as DataGridView;
        if (g == null) return;
        foreach (var name in new[] { "VerticalScrollBar", "HorizontalScrollBar" })
        {
            var sb = typeof(DataGridView).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(g, null) as Control;
            if (sb != null) DarkScroll(sb);
        }
    }

    static Card NewCard(string title, int x, int y, int w, int h, AnchorStyles anchor)
    {
        var c = new Card { Title = title };
        c.SetBounds(x, y, w, h);
        c.Anchor = anchor;
        return c;
    }

    const AnchorStyles TLR = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
    const AnchorStyles ALL = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

    static Label FieldLabel(string text, int x, int y, int w)
    {
        return new Label { Text = text, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(x, y), Size = new Size(w, 34), UseMnemonic = false };
    }

    static void AddField(Control c, string label, Field f, int x, int y, int labelW, int w, AnchorStyles anchor)
    {
        c.Controls.Add(FieldLabel(label, x, y, labelW));
        f.SetBounds(x + labelW, y, w, 34);
        f.Anchor = anchor;
        c.Controls.Add(f);
        f.BringToFront();
    }

    static Label Hint(string text, int x, int y, int w, int h)
    {
        return new Label { Text = text, ForeColor = Theme.SubText, AutoSize = false, Location = new Point(x, y), Size = new Size(w, h), UseMnemonic = false };
    }

    static ModernButton Btn(ModernButton b, string text, string glyph, BtnKind kind, int x, int y, int w)
    {
        b.Text = text; b.Glyph = glyph; b.Kind = kind;
        b.SetBounds(x, y, w, 34);
        return b;
    }

    static CheckBox Check(CheckBox c, string text, int x, int y)
    {
        c.Text = text; c.AutoSize = true; c.ForeColor = Theme.Text; c.Location = new Point(x, y); c.UseMnemonic = false;
        return c;
    }

    static void StyleCombo(ComboBox c)
    {
        c.DropDownStyle = ComboBoxStyle.DropDownList;
        c.FlatStyle = FlatStyle.Flat;
        c.BackColor = Theme.Input;
        c.ForeColor = Theme.Text;
        c.Font = Theme.Base;
        c.DrawMode = DrawMode.OwnerDrawFixed;
        c.ItemHeight = Theme.Px(26);
        c.DrawItem += DrawComboItem;
    }

    static void DrawComboItem(object sender, DrawItemEventArgs e)
    {
        var cbo = (ComboBox)sender;
        bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using (var b = new SolidBrush(sel ? Theme.AccentSoft : Theme.Input)) e.Graphics.FillRectangle(b, e.Bounds);
        if (e.Index < 0) return;
        var it = cbo.Items[e.Index] as NicItem;
        var r = new Rectangle(e.Bounds.X + Theme.Px(8), e.Bounds.Y, e.Bounds.Width - Theme.Px(8), e.Bounds.Height);
        Color c = it != null && it.Ip == "" ? Theme.SubText : Theme.Text;
        TextRenderer.DrawText(e.Graphics, cbo.Items[e.Index].ToString(), Theme.Base, r, c, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // Grid whose columns have a Tag that says how to show the value (see FormatCell / PaintCell).
    void SetupGrid(DataGridView g, string[][] cols)
    {
        Theme.StyleGrid(g);
        foreach (var c in cols)
        {
            int i = g.Columns.Add("c" + g.Columns.Count, c[0]);
            var col = g.Columns[i];
            col.Tag = c.Length > 1 ? c[1] : "";
            col.FillWeight = c.Length > 2 ? float.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture) : 100;
            col.MinimumWidth = Theme.Px(36);
            string t = (string)col.Tag;
            if (t == "rate" || t == "num1" || t == "blank0" || t == "hops" || t == "int")
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
        g.CellFormatting += FormatCell;
        g.CellPainting += PaintCell;
        DarkScroll(g);
    }

    void FormatCell(object sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.Value == null) return;
        var g = (DataGridView)sender;
        string t = g.Columns[e.ColumnIndex].Tag as string;
        var rd = g.Rows[e.RowIndex].Tag as RowData;
        switch (t)
        {
            case "rate": e.Value = U.Rate(Convert.ToDouble(e.Value)).Trim(); e.FormattingApplied = true; break;
            case "num1": e.Value = U.R1(Convert.ToDouble(e.Value)); e.FormattingApplied = true; break;
            case "blank0": { double v = Convert.ToDouble(e.Value); e.Value = v == 0 ? "" : U.R1(v); e.FormattingApplied = true; break; }
            case "ago": e.Value = U.Ago(Convert.ToDouble(e.Value)); e.FormattingApplied = true; break;
            case "clock": e.Value = U.Clock(Convert.ToDouble(e.Value)); e.FormattingApplied = true; break;
            case "hops":
                {
                    int v = Convert.ToInt32(e.Value);
                    e.Value = v < 0 ? "-" : ((rd != null && rd.Estimated && v > 0) ? "~" : "") + v;
                    e.FormattingApplied = true;
                    break;
                }
        }
        if (rd != null && rd.Dim) e.CellStyle.ForeColor = Theme.SubText;
    }

    // "pill" columns hold "level:text|level:text" and are drawn as small coloured labels.
    void PaintCell(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        var g = (DataGridView)sender;
        if ((g.Columns[e.ColumnIndex].Tag as string) != "pill") return;
        e.PaintBackground(e.CellBounds, true);
        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        Color under = selected ? Theme.AccentSoft : Theme.Surface;
        string v = e.Value as string ?? "";
        int x = e.CellBounds.X + Theme.Px(6), cy = e.CellBounds.Y + e.CellBounds.Height / 2;
        e.Graphics.SetClip(e.CellBounds);
        foreach (var part in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int c = part.IndexOf(':');
            string level = c > 0 ? part.Substring(0, c) : "info", text = c > 0 ? part.Substring(c + 1) : part;
            x += Theme.Pill(e.Graphics, text, Theme.LevelColor(level), x, cy, under) + Theme.Px(4);
        }
        e.Graphics.ResetClip();
        e.Handled = true;
    }

    // Updates a grid in place (keeps selection and scroll position), then re-applies the user's sort.
    static void SyncGrid(DataGridView g, List<RowData> rows)
    {
        var want = new HashSet<string>(rows.Select(r => r.Key));
        for (int i = g.Rows.Count - 1; i >= 0; i--)
        {
            var rd = g.Rows[i].Tag as RowData;
            if (rd == null || !want.Contains(rd.Key)) g.Rows.RemoveAt(i);
        }
        var have = new Dictionary<string, DataGridViewRow>();
        foreach (DataGridViewRow row in g.Rows) have[((RowData)row.Tag).Key] = row;
        bool changed = false;
        foreach (var r in rows)
        {
            DataGridViewRow row;
            if (have.TryGetValue(r.Key, out row))
            {
                var old = (RowData)row.Tag;
                row.Tag = r;
                for (int c = 0; c < r.Values.Length; c++)
                    if (!Equals(row.Cells[c].Value, r.Values[c])) { row.Cells[c].Value = r.Values[c]; changed = true; }
                if (old.Dim != r.Dim) { g.InvalidateRow(row.Index); }
            }
            else
            {
                int idx = g.Rows.Add(r.Values);
                g.Rows[idx].Tag = r;
                changed = true;
            }
        }
        if (changed && g.SortedColumn != null)
            g.Sort(g.SortedColumn, g.SortOrder == SortOrder.Ascending ? ListSortDirection.Ascending : ListSortDirection.Descending);
    }

    static Card GridCard(string title, DataGridView g, int x, int y, int w, int h, AnchorStyles anchor)
    {
        var c = NewCard(title, x, y, w, h, anchor);
        c.Padding = new Padding(10, title == "" ? 8 : 46, 10, 10);
        c.Controls.Add(g);
        return c;
    }

    // ------------------------------------------------------------ pages

    void BuildOverview()
    {
        var p = NewPage("overview", "Overview", "Live picture of the multicast that reaches the chosen network card.");
        var cap = NewCard("Capture", 0, 84, PageW, 188, TLR);
        cap.Controls.Add(FieldLabel("Network card", 18, 52, 130));
        StyleCombo(cboIface);
        cboIface.SetBounds(150, 53, PageW - 168, 32);
        cboIface.Anchor = TLR;
        cboIface.SelectedIndexChanged += delegate { if (!loadingIfaces) SaveConfig(); };
        cap.Controls.Add(cboIface);
        AddField(cap, "Capture filter", fFilter, 18, 96, 132, 360, AnchorStyles.Top | AnchorStyles.Left);
        fFilter.Text = Engine.DefaultBpf;
        cap.Controls.Add(Hint("BPF syntax, e.g. host 239.1.1.1", 522, 104, 300, 22));
        Btn(btnClear, "Clear data", "", BtnKind.Secondary, PageW - 168, 96, 150);
        btnClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnClear.Click += delegate
        {
            lock (engine.Lock)
            {
                var keepCap = engine.Cap; var keepLocal = engine.Local;
                engine.Reset();
                engine.Cap = keepCap; engine.Local = keepLocal;
            }
            RefreshAll();
        };
        cap.Controls.Add(btnClear);
        cap.Controls.Add(FieldLabel("Capture file", 18, 140, 130));
        Btn(btnReplay, "Replay a file…", "", BtnKind.Secondary, 150, 140, 170);
        btnReplay.Click += delegate { ReplayFile(null); };
        cap.Controls.Add(btnReplay);
        StyleCombo(cboSpeed);
        cboSpeed.Items.AddRange(new object[] { "Real time", "10× faster", "100× faster", "As fast as possible" });
        cboSpeed.SelectedIndex = 0;
        cboSpeed.SetBounds(330, 141, 170, 32);
        cap.Controls.Add(cboSpeed);
        AddField(cap, "Local subnet", fSubnet, 522, 140, 104, 190, AnchorStyles.Top | AnchorStyles.Left);
        fSubnet.Cue = "e.g. 10.1.1.0/24";
        cap.Controls.Add(Hint("used to tell local from routed in files", 826, 148, PageW - 844, 22));
        p.Controls.Add(cap);

        var row = new TableLayoutPanel { Location = new Point(0, 288), Size = new Size(PageW, 104), ColumnCount = 4, RowCount = 1, BackColor = Theme.Bg, Anchor = TLR };
        for (int i = 0; i < 4; i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        tStreams.Caption = "Streams"; tTraffic.Caption = "Multicast traffic"; tQuerier.Caption = "IGMP querier"; tDr.Caption = "PIM designated router";
        var tiles = new[] { tStreams, tTraffic, tQuerier, tDr };
        for (int i = 0; i < 4; i++) { tiles[i].Dock = DockStyle.Fill; tiles[i].Margin = new Padding(0, 0, i < 3 ? 14 : 0, 0); row.Controls.Add(tiles[i], i, 0); }
        p.Controls.Add(row);

        int h = PageH - 408, aw = (int)((PageW - 14) * 0.6), cw = PageW - 14 - aw;
        var bottom = new TableLayoutPanel { Location = new Point(0, 408), Size = new Size(PageW, h), ColumnCount = 2, RowCount = 1, BackColor = Theme.Bg, Anchor = ALL };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        alarmCard = new Card { Title = "Alarms", Size = new Size(aw, h), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        alarms.SetBounds(18, 48, aw - 36, h - 62);
        alarms.Anchor = ALL;
        alarms.EmptyText = "No alarms. Nothing looks wrong on this segment right now.";
        alarms.EmptyLevel = "ok";
        alarms.MoreHint = " (see Events)";
        alarmCard.Controls.Add(alarms);
        bottom.Controls.Add(alarmCard, 0, 0);

        chartCard = new Card { Title = "Bandwidth, last 3 minutes", Size = new Size(cw, h), Dock = DockStyle.Fill, Margin = new Padding(0) };
        chart.SetBounds(14, 50, cw - 30, h - 64);
        chart.Anchor = ALL;
        chartCard.Controls.Add(chart);
        bottom.Controls.Add(chartCard, 1, 0);
        p.Controls.Add(bottom);
        AddPage(p);
    }

    void BuildStreams()
    {
        var p = NewPage("streams", "Streams", "Every multicast flow seen on the card. Select a row for details; click a column header to sort.");
        fStreamFilter.SetBounds(0, 82, 320, 34);
        fStreamFilter.Cue = "Filter: IP, group, vendor, label…";
        fStreamFilter.Box.TextChanged += delegate { RefreshStreams(); };
        p.Controls.Add(fStreamFilter);
        p.Controls.Add(Check(chkHideCtl, "Hide control and discovery", 340, 89));
        p.Controls.Add(Check(chkHideIdle, "Hide idle for more than 60 s", 560, 89));
        chkHideCtl.CheckedChanged += delegate { RefreshStreams(); };
        chkHideIdle.CheckedChanged += delegate { RefreshStreams(); };

        SetupGrid(gStreams, new[]
        {
            new[] { "Path", "pill", "92" }, new[] { "State", "pill", "90" }, new[] { "Group", "", "112" }, new[] { "Port", "int", "50" },
            new[] { "Label", "", "105" }, new[] { "Source", "", "100" }, new[] { "Vendor", "", "92" }, new[] { "TTL", "int", "42" },
            new[] { "Hops", "hops", "46" }, new[] { "Type", "", "84" }, new[] { "pps", "num1", "50" }, new[] { "bit/s", "rate", "62" },
            new[] { "Loss", "blank0", "46" }, new[] { "CC err", "blank0", "54" }, new[] { "Jitter", "blank0", "50" }, new[] { "Last", "ago", "44" },
        });
        gStreams.Columns[14].ToolTipText = "Jitter in milliseconds";
        gStreams.Columns[13].ToolTipText = "MPEG-TS continuity counter errors";
        gStreams.SelectionChanged += delegate
        {
            var rd = gStreams.CurrentRow != null ? gStreams.CurrentRow.Tag as RowData : null;
            if (rd != null && rd.Key != selStream) { selStream = rd.Key; RefreshDetail(); }
        };
        p.Controls.Add(GridCard("", gStreams, 0, 130, PageW, PageH - 130 - 196, ALL));

        var det = NewCard("Stream detail", 0, PageH - 182, PageW, 182, AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
        txtDetail.Multiline = true; txtDetail.ReadOnly = true; txtDetail.BorderStyle = BorderStyle.None; txtDetail.WordWrap = true;
        txtDetail.BackColor = Theme.Surface; txtDetail.ForeColor = Theme.Text; txtDetail.Font = Theme.Mono; txtDetail.TabStop = false;
        txtDetail.ScrollBars = ScrollBars.Vertical;
        DarkScroll(txtDetail);
        txtDetail.SetBounds(18, 44, PageW - 30, 182 - 54);
        txtDetail.Anchor = ALL;
        txtDetail.Text = "Select a stream.";
        det.Controls.Add(txtDetail);
        p.Controls.Add(det);
        AddPage(p);
    }

    void BuildControl()
    {
        var p = NewPage("control", "Control plane", "Who keeps multicast working on this segment: IGMP/MLD queriers, routers (PIM, OSPF, VRRP, HSRP) and group membership reports.");
        var t = new TableLayoutPanel { Location = new Point(0, 84), Size = new Size(PageW, PageH - 84), ColumnCount = 1, RowCount = 3, BackColor = Theme.Bg, Anchor = ALL };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 3; i++) t.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f));

        SetupGrid(gQ, new[]
        {
            new[] { "IP address" }, new[] { "Version", "", "70" }, new[] { "Role", "pill", "100" }, new[] { "MAC / vendor", "", "150" },
            new[] { "Interval s", "num1", "70" }, new[] { "Max resp s", "num1", "70" }, new[] { "Queries", "int", "60" }, new[] { "Group-specific", "int", "80" }, new[] { "Last", "ago", "50" },
        });
        SetupGrid(gR, new[]
        {
            new[] { "IP address", "", "90" }, new[] { "MAC / vendor", "", "130" }, new[] { "Protocols", "pill", "110" }, new[] { "PIM", "", "140" },
            new[] { "OSPF", "", "150" }, new[] { "VRRP", "", "150" }, new[] { "HSRP", "", "150" }, new[] { "Last", "ago", "45" },
        });
        SetupGrid(gG, new[]
        {
            new[] { "Group", "", "110" }, new[] { "Label", "", "130" }, new[] { "Version", "", "60" }, new[] { "Mode", "pill", "60" },
            new[] { "Sources (SSM)", "", "120" }, new[] { "Reporters", "", "160" }, new[] { "Last report", "ago", "70" }, new[] { "Leaves", "blank0", "55" }, new[] { "Traffic seen", "pill", "80" },
        });
        var c1 = GridCard("IGMP / MLD queriers", gQ, 0, 0, 10, 10, ALL);
        c1.Note = "The querier keeps IGMP snooping alive. Lowest IP wins.";
        var c2 = GridCard("Routers and gateways", gR, 0, 0, 10, 10, ALL);
        c2.Note = "The PIM DR forwards routed multicast onto this LAN.";
        var c3 = GridCard("Group membership seen on the wire", gG, 0, 0, 10, 10, ALL);
        c3.Note = "With snooping you mostly see only your own reports.";
        var cs = new[] { c1, c2, c3 };
        for (int i = 0; i < 3; i++) { cs[i].Dock = DockStyle.Fill; cs[i].Margin = new Padding(0, 0, 0, i < 2 ? 14 : 0); t.Controls.Add(cs[i], 0, i); }
        p.Controls.Add(t);
        AddPage(p);
    }

    void BuildTopology()
    {
        var p = NewPage("topology", "Topology", "Sources → groups → this card. Teal = same subnet (layer 2), purple = routed. Dashed = group this PC has not joined (flooded or SPAN).");
        p.Controls.Add(Check(chkTopoCtl, "Include control and discovery groups", 0, 88));
        chkTopoCtl.CheckedChanged += delegate { RefreshTopology(); };
        var c = NewCard("", 0, 122, PageW, PageH - 122, ALL);
        c.Padding = new Padding(16, 14, 4, 12);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
        topo.Dock = DockStyle.Top;
        topo.Height = 200;
        scroll.Controls.Add(topo);
        c.Controls.Add(scroll);
        p.Controls.Add(c);
        AddPage(p);
    }

    void BuildEvents()
    {
        var p = NewPage("events", "Events", "Everything McastScope noticed, newest first.");
        StyleCombo(cboKind);
        cboKind.Items.AddRange(new object[] { "All events", "alarm", "stream", "igmp", "pim", "router", "fhrp", "join", "sender", "capture" });
        cboKind.SelectedIndex = 0;
        cboKind.SetBounds(0, 83, 200, 32);
        cboKind.SelectedIndexChanged += delegate { eventsDirty = true; RefreshEvents(); };
        p.Controls.Add(cboKind);
        fEventSearch.SetBounds(216, 82, 320, 34);
        fEventSearch.Cue = "Search events";
        fEventSearch.Box.TextChanged += delegate { eventsDirty = true; RefreshEvents(); };
        p.Controls.Add(fEventSearch);
        SetupGrid(gEvents, new[] { new[] { "Time", "clock", "70" }, new[] { "Type", "pill", "80" }, new[] { "Event", "", "700" } });
        foreach (DataGridViewColumn col in gEvents.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
        gEvents.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; gEvents.Columns[0].Width = Theme.Px(96);
        gEvents.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; gEvents.Columns[1].Width = Theme.Px(100);
        p.Controls.Add(GridCard("", gEvents, 0, 130, PageW, PageH - 130, ALL));
        AddPage(p);
    }

    void BuildJoin()
    {
        var p = NewPage("join", "Join & diagnose", "Pull a group to this port, and find out why a group isn't arriving.");
        var t = new TableLayoutPanel { Location = new Point(0, 84), Size = new Size(PageW, PageH - 84), ColumnCount = 2, RowCount = 1, BackColor = Theme.Bg, Anchor = ALL };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        int cw = (PageW - 14) / 2, ch = PageH - 84;

        var left = new Card { Title = "Join a group", Size = new Size(cw, ch), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        AddField(left, "Group", fJoinGroup, 18, 52, 120, cw - 156, TLR);
        fJoinGroup.Cue = "e.g. 239.1.1.10";
        AddField(left, "Source (SSM)", fJoinSource, 18, 96, 120, cw - 156, TLR);
        fJoinSource.Cue = "optional, e.g. 10.1.1.20";
        Btn(btnJoin, "Join", "", BtnKind.Primary, 138, 140, 120);
        btnJoin.Click += delegate { DoJoin(); };
        Btn(btnLeave, "Leave selected", "", BtnKind.Secondary, 268, 140, 160);
        btnLeave.Click += delegate { DoLeave(); };
        left.Controls.Add(btnJoin);
        left.Controls.Add(btnLeave);
        SetupGrid(gJoins, new[] { new[] { "Group" }, new[] { "Source" }, new[] { "Mode", "pill", "60" } });
        gJoins.Dock = DockStyle.None;
        gJoins.SetBounds(18, 192, cw - 36, ch - 192 - 150);
        gJoins.Anchor = ALL;
        left.Controls.Add(gJoins);
        var h1 = Hint("Join makes Windows send an IGMP report, so the switch forwards the group to this port. With a source it is an IGMPv3 SSM join. Leave makes Windows send a Leave.", 18, ch - 140, cw - 36, 60);
        h1.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        left.Controls.Add(h1);
        lblOsJoins.SetBounds(18, ch - 74, cw - 36, 60);
        lblOsJoins.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        lblOsJoins.ForeColor = Theme.SubText;
        lblOsJoins.Font = Theme.Small;
        lblOsJoins.UseMnemonic = false;
        left.Controls.Add(lblOsJoins);
        t.Controls.Add(left, 0, 0);

        var right = new Card { Title = "Why can't I see this group?", Size = new Size(cw, ch), Dock = DockStyle.Fill, Margin = new Padding(0) };
        AddField(right, "Group", fDiagGroup, 18, 52, 120, cw - 156, TLR);
        fDiagGroup.Cue = "e.g. 239.1.1.10";
        AddField(right, "Source", fDiagSource, 18, 96, 120, cw - 156, TLR);
        fDiagSource.Cue = "optional";
        Btn(btnDiag, "Check", "", BtnKind.Primary, 138, 140, 120);
        btnDiag.Click += delegate { DoDiagnose(); };
        right.Controls.Add(btnDiag);
        diag.SetBounds(18, 192, cw - 36, ch - 192 - 18);
        diag.Anchor = ALL;
        diag.EmptyText = "Type a group and press Check. McastScope looks at what it has seen and tells you what is missing: traffic, the join, the querier or PIM.";
        right.Controls.Add(diag);
        t.Controls.Add(right, 1, 0);
        p.Controls.Add(t);
        fJoinGroup.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoJoin(); } };
        fDiagGroup.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoDiagnose(); } };
        AddPage(p);
    }

    void BuildSender()
    {
        var p = NewPage("sender", "Test sender", "Send a test stream from this PC to check a multicast path end to end.");
        var c = NewCard("Send test packets", 0, 84, PageW, 300, TLR);
        AddField(c, "Group", fsGroup, 18, 52, 132, 220, AnchorStyles.Top | AnchorStyles.Left);
        AddField(c, "UDP port", fsPort, 18, 96, 132, 120, AnchorStyles.Top | AnchorStyles.Left);
        AddField(c, "Packets per second", fsPps, 18, 140, 132, 120, AnchorStyles.Top | AnchorStyles.Left);
        AddField(c, "Payload bytes", fsSize, 430, 52, 120, 120, AnchorStyles.Top | AnchorStyles.Left);
        AddField(c, "TTL", fsTtl, 430, 96, 120, 120, AnchorStyles.Top | AnchorStyles.Left);
        AddField(c, "DSCP", fsDscp, 430, 140, 120, 120, AnchorStyles.Top | AnchorStyles.Left);
        c.Controls.Add(Hint("TTL = how many routers it may cross.", 690, 104, PageW - 708, 22));
        c.Controls.Add(Hint("0 = best effort, 46 = EF (voice).", 690, 148, PageW - 708, 22));
        fsGroup.Text = "239.77.0.1"; fsPort.Text = "5000"; fsPps.Text = "50"; fsSize.Text = "200"; fsTtl.Text = "32"; fsDscp.Text = "0";
        Btn(btnSend, "Start sending", "", BtnKind.Primary, 150, 196, 170);
        btnSend.Click += delegate { StartSender(); };
        Btn(btnSendStop, "Stop", "", BtnKind.Secondary, 330, 196, 110);
        btnSendStop.Click += delegate { if (engine.Sender != null) { engine.Sender.Stop(); engine.Event("info", "Test sender stopped after " + engine.Sender.Sent + " packets", "sender"); } RefreshSender(); };
        c.Controls.Add(btnSend);
        c.Controls.Add(btnSendStop);
        lblSendStatus.SetBounds(150, 244, PageW - 168, 40);
        lblSendStatus.Anchor = TLR;
        lblSendStatus.Font = Theme.Semi;
        lblSendStatus.UseMnemonic = false;
        c.Controls.Add(lblSendStatus);
        p.Controls.Add(c);

        var how = NewCard("How it works", 0, 400, PageW, 168, TLR);
        how.Controls.Add(Hint("Each packet carries the TTL it was sent with, a sequence number and a timestamp. Run McastScope on another PC, join the same group there, " +
                              "and it shows the exact number of routers the stream crossed, lost or reordered packets, and the one-way delay (the delay needs both clocks in sync).\r\n\r\n" +
                              "Packets go out of the card chosen on the Overview page. Use a group in 239.x.x.x (private range) for tests.", 18, 48, PageW - 36, 110));
        p.Controls.Add(how);
        AddPage(p);
    }

    void BuildLabels()
    {
        var p = NewPage("labels", "Labels & export", "Name your own groups, save what was captured, and tune the alarms.");
        var t = new TableLayoutPanel { Location = new Point(0, 84), Size = new Size(PageW, PageH - 84), ColumnCount = 2, RowCount = 2, BackColor = Theme.Bg, Anchor = ALL };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 220));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        int lw = (int)((PageW - 14) * 0.55), rw = PageW - 14 - lw, ch = PageH - 84;

        var left = new Card { Title = "Custom labels", Size = new Size(lw, ch), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        AddField(left, "Group or network", flCidr, 18, 52, 140, lw - 176, TLR);
        flCidr.Cue = "e.g. 239.1.1.0/24";
        AddField(left, "UDP port", flPort, 18, 96, 140, 110, AnchorStyles.Top | AnchorStyles.Left);
        flPort.Cue = "any";
        AddField(left, "Name", flName, 18, 140, 140, lw - 176, TLR);
        flName.Cue = "e.g. Cameras floor 2";
        Btn(btnLabelAdd, "Add label", "", BtnKind.Primary, 158, 184, 140);
        btnLabelAdd.Click += delegate
        {
            try { engine.AddLabel(flCidr.Text, flPort.Text, flName.Text); flCidr.Text = flPort.Text = flName.Text = ""; RefreshLabels(); RefreshAll(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Add label", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        Btn(btnLabelDel, "Remove selected", "", BtnKind.Secondary, 308, 184, 160);
        btnLabelDel.Click += delegate
        {
            if (gLabels.CurrentRow == null) return;
            engine.RemoveLabel(gLabels.CurrentRow.Index);
            RefreshLabels(); RefreshAll();
        };
        left.Controls.Add(btnLabelAdd);
        left.Controls.Add(btnLabelDel);
        SetupGrid(gLabels, new[] { new[] { "Group / network", "", "120" }, new[] { "Port", "", "50" }, new[] { "Name", "", "160" } });
        foreach (DataGridViewColumn col in gLabels.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
        gLabels.Dock = DockStyle.None;
        gLabels.SetBounds(18, 236, lw - 36, ch - 236 - 70);
        gLabels.Anchor = ALL;
        left.Controls.Add(gLabels);
        var lh = Hint("Built-in labels already cover KNX, SSDP, ONVIF, mDNS, PIM, OSPF, VRRP, PTP, AES67/Dante and more. Yours win over them.", 18, ch - 62, lw - 36, 48);
        lh.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        left.Controls.Add(lh);
        t.Controls.Add(left, 0, 0);
        t.SetRowSpan(left, 2);

        var exp = new Card { Title = "Export", Size = new Size(rw, 206), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14) };
        Btn(btnPcap, "Save last frames (.pcap)", "", BtnKind.Secondary, 18, 52, rw - 36);
        btnPcap.Anchor = TLR;
        btnPcap.Click += delegate { SavePcap(); };
        Btn(btnCsv, "Save stream list (.csv)", "", BtnKind.Secondary, 18, 96, rw - 36);
        btnCsv.Anchor = TLR;
        btnCsv.Click += delegate { SaveCsv(); };
        exp.Controls.Add(btnPcap);
        exp.Controls.Add(btnCsv);
        lblFrames.SetBounds(18, 140, rw - 36, 50);
        lblFrames.Anchor = TLR;
        lblFrames.ForeColor = Theme.SubText;
        lblFrames.UseMnemonic = false;
        exp.Controls.Add(lblFrames);
        t.Controls.Add(exp, 1, 0);

        var set = new Card { Title = "Alarm settings", Size = new Size(rw, ch - 220), Dock = DockStyle.Fill, Margin = new Padding(0) };
        AddField(set, "Stream stopped after (s)", fStopSecs, 18, 52, 190, 100, AnchorStyles.Top | AnchorStyles.Left);
        AddField(set, "Storm alarm above (pps)", fStorm, 18, 96, 190, 100, AnchorStyles.Top | AnchorStyles.Left);
        Btn(btnApply, "Apply", "", BtnKind.Secondary, 208, 140, 100);
        btnApply.Click += delegate
        {
            double a, b;
            if (!double.TryParse(fStopSecs.Text, out a) || a < 1 || !double.TryParse(fStorm.Text, out b) || b < 1)
            { MessageBox.Show(this, "Enter numbers of 1 or more.", "Alarm settings", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            lock (engine.Lock) { engine.StopSecs = a; engine.StormPps = b; }
            SaveConfig();
            Note("Alarm settings applied");
        };
        set.Controls.Add(btnApply);
        set.Controls.Add(Hint("Colours follow your Windows light/dark setting. Start McastScope with --dark or --light to override.", 18, 192, rw - 36, 60));
        t.Controls.Add(set, 1, 1);
        p.Controls.Add(t);
        AddPage(p);
    }

    public void OpenPage(string key) { if (pages.ContainsKey(key)) ShowPage(key); }

    void ShowPage(string key)
    {
        if (currentPage == key) return;
        currentPage = key;
        foreach (var kv in pages) kv.Value.Visible = kv.Key == key;
        foreach (var kv in navs) { kv.Value.Selected = kv.Key == key; kv.Value.Invalidate(); }
        RefreshPage();
    }

    void Note(string msg) { lblNote.Text = msg; noteUntil = DateTime.Now.AddSeconds(6); }

    // ------------------------------------------------------------ network cards

    static string KindOf(NetworkInterface n)
    {
        var d = (n.Description ?? "").ToLowerInvariant();
        if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return d.Contains("usb") ? "USB Wi-Fi" : "Wi-Fi";
        if (d.Contains("usb")) return "USB wired";
        if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
            return d.Contains("virtual") || d.Contains("hyper-v") || d.Contains("vpn") || d.Contains("tap") ? "Virtual" : "Wired";
        return "Other";
    }

    HashSet<string> physicalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string physicalKey;

    HashSet<string> GetPhysicalIds(NetworkInterface[] all)
    {
        string key = string.Join(",", all.Select(n => n.Id).OrderBy(x => x));
        if (key == physicalKey) return physicalIds;
        physicalKey = key;
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using (var s = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2", "SELECT DeviceID FROM MSFT_NetAdapter WHERE ConnectorPresent = TRUE"))
                foreach (System.Management.ManagementObject mo in s.Get())
                {
                    var id = mo["DeviceID"] as string;
                    if (id != null) ids.Add(id);
                }
        }
        catch { }
        physicalIds = ids;
        return ids;
    }

    List<NicItem> ScanInterfaces()
    {
        var list = new List<NicItem>();
        var all = NetworkInterface.GetAllNetworkInterfaces();
        var phys = GetPhysicalIds(all);
        foreach (var n in all.OrderBy(x => x.Name))
        {
            string desc = n.Description ?? "";
            if (desc.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0 || n.Name.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (phys.Count > 0 && !phys.Contains(n.Id)) continue;
            var t = n.NetworkInterfaceType;
            if (t == NetworkInterfaceType.Loopback || t == NetworkInterfaceType.Tunnel) continue;
            if (desc.IndexOf("Miniport", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("Kernel Debug", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            string kind = KindOf(n);
            if (kind == "Other" || kind == "Virtual") continue;
            IPInterfaceProperties props;
            try { props = n.GetIPProperties(); } catch { continue; }
            var it = new NicItem { Id = n.Id, Name = n.Name, Description = desc, Kind = kind, Up = n.OperationalStatus == OperationalStatus.Up };
            try { var mb = n.GetPhysicalAddress().GetAddressBytes(); if (mb.Length == 6) it.Mac = string.Join(":", mb.Select(b => b.ToString("x2"))); } catch { }
            try { var v4 = props.GetIPv4Properties(); if (v4 != null) it.Index = v4.Index; } catch { }
            try { var v6 = props.GetIPv6Properties(); if (v6 != null) it.Index6 = v6.Index; } catch { }
            if (it.Up)
                foreach (var ua in props.UnicastAddresses)
                {
                    try
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !ua.Address.ToString().StartsWith("169.254."))
                        {
                            if (it.Ip == "") it.Ip = ua.Address.ToString();
                            if (ua.IPv4Mask != null) it.Nets.Add(Net.FromMask(ua.Address, ua.IPv4Mask));
                        }
                        else if (ua.Address.AddressFamily == AddressFamily.InterNetworkV6)
                        {
                            var a = new IPAddress(ua.Address.GetAddressBytes());   // drop the %scope
                            it.Nets.Add(Net.Parse(a + "/" + ua.PrefixLength));
                        }
                    }
                    catch { }
                }
            list.Add(it);
        }
        return list;
    }

    void LoadInterfaces()
    {
        var list = ScanInterfaces();
        adapterSignature = string.Join(";", list.Select(i => i.Id + "=" + i.Ip + "/" + i.Up));
        var cur = cboIface.SelectedItem as NicItem;
        string want = cur != null ? cur.Name : savedIface;
        loadingIfaces = true;
        cboIface.Items.Clear();
        foreach (var it in list) cboIface.Items.Add(it);
        int idx = list.FindIndex(i => i.Name == want);
        if (idx < 0) idx = list.FindIndex(i => i.Ip != "");
        if (idx < 0 && list.Count > 0) idx = 0;
        cboIface.SelectedIndex = idx;
        loadingIfaces = false;
    }

    // ------------------------------------------------------------ capture

    static bool IsAdmin()
    {
        try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
        catch { return false; }
    }

    public void StartCapture()
    {
        var it = cboIface.SelectedItem as NicItem;
        if (it == null) { MessageBox.Show(this, "No network card found. Connect a card and try again.", "McastScope", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        var local = new LocalInfo { Iface = it.Name, Ip = it.Ip, Mac = it.Mac, Index = it.Index, Index6 = it.Index6, Nets = it.Nets.ToList() };
        string err = capture.Start(@"\Device\NPF_" + it.Id, it.Name, local, fFilter.Text.Trim());
        if (err == "NPCAP")
        {
            if (MessageBox.Show(this, "McastScope needs Npcap to capture packets, and it isn't installed.\r\n\r\nOpen npcap.com to download it? (The default install options are fine.)",
                                "Npcap needed", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                try { Process.Start("https://npcap.com/#download"); } catch { }
        }
        else if (err != null)
        {
            if (!IsAdmin() && MessageBox.Show(this, err + "\r\n\r\nNpcap may only allow administrators to capture. Restart McastScope as administrator?",
                                               "Cannot capture", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                SaveConfig();
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--iface \"" + it.Name + "\"") { UseShellExecute = true, Verb = "runas" });
                    Close();
                }
                catch { }
            }
            else if (IsAdmin()) MessageBox.Show(this, err, "Cannot capture", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        SaveConfig();
        selStream = null;
        RefreshAll();
    }

    public void StartCaptureOn(string name)
    {
        for (int i = 0; i < cboIface.Items.Count; i++)
            if (((NicItem)cboIface.Items[i]).Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { cboIface.SelectedIndex = i; break; }
        StartCapture();
    }

    void StopCapture() { capture.Stop(); RefreshAll(); }

    public void ReplayFile(string path, double speed = -1, string subnet = null)
    {
        if (path == null)
        {
            using (var d = new OpenFileDialog { Filter = "Capture files (*.pcap;*.pcapng;*.cap)|*.pcap;*.pcapng;*.cap|All files (*.*)|*.*", Title = "Replay a capture file" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                path = d.FileName;
            }
        }
        if (speed < 0) speed = new[] { 1.0, 10, 100, 0 }[Math.Max(0, cboSpeed.SelectedIndex)];
        else cboSpeed.SelectedIndex = speed == 1 ? 0 : speed == 10 ? 1 : speed == 100 ? 2 : speed == 0 ? 3 : 0;
        if (subnet != null) fSubnet.Text = subnet;
        try { capture.Replay(path, speed, fSubnet.Text); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Replay", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        SaveConfig();
        selStream = null;
        RefreshAll();
    }

    // ------------------------------------------------------------ tools

    void DoJoin()
    {
        try { Note(engine.Join(fJoinGroup.Text, fJoinSource.Text)); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Join", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        RefreshJoins();
    }

    void DoLeave()
    {
        var rd = gJoins.CurrentRow != null ? gJoins.CurrentRow.Tag as RowData : null;
        if (rd == null) return;
        var parts = rd.Key.Split('|');
        Note(engine.Leave(parts[0], parts.Length > 1 ? parts[1] : ""));
        RefreshJoins();
    }

    void DoDiagnose()
    {
        if (fDiagGroup.Text.Trim() == "") return;
        string src = fDiagSource.Text.Trim();
        diag.SetItems(engine.Diagnose(fDiagGroup.Text.Trim(), src == "" ? null : src));
    }

    void StartSender()
    {
        try
        {
            IPAddress g = IPAddress.Parse(fsGroup.Text.Trim());
            var gb = g.GetAddressBytes();
            if (gb.Length != 4 || gb[0] < 224 || gb[0] > 239) throw new FormatException("The test sender needs an IPv4 multicast group (224.0.0.0 - 239.255.255.255).");
            int port = int.Parse(fsPort.Text.Trim()), size = int.Parse(fsSize.Text.Trim()), ttl = int.Parse(fsTtl.Text.Trim()), dscp = int.Parse(fsDscp.Text.Trim());
            double pps = double.Parse(fsPps.Text.Trim());
            if (port < 1 || port > 65535) throw new FormatException("UDP port must be 1-65535.");
            if (ttl < 1 || ttl > 255) throw new FormatException("TTL must be 1-255.");
            if (dscp < 0 || dscp > 63) throw new FormatException("DSCP must be 0-63.");
            if (pps <= 0 || pps > 100000) throw new FormatException("Packets per second must be between 0.1 and 100000.");
            if (size < 0 || size > 8000) throw new FormatException("Payload must be 0-8000 bytes.");
            if (engine.Sender != null) engine.Sender.Stop();
            string ifip = engine.Local.Ip;
            if (string.IsNullOrEmpty(ifip)) { var it = cboIface.SelectedItem as NicItem; if (it != null) ifip = it.Ip; }
            engine.Sender = new Sender(engine, g.ToString(), port, pps, size, ttl, dscp, ifip);
            engine.Event("ok", "Test sender started -> " + g + ":" + port + " TTL " + ttl, "sender");
            SaveConfig();
        }
        catch (FormatException ex) { MessageBox.Show(this, ex.Message.StartsWith("Input string") ? "Check the numbers: they must be whole numbers." : ex.Message, "Test sender", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Test sender", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        RefreshSender();
    }

    void SavePcap()
    {
        if (engine.FrameCount == 0) { MessageBox.Show(this, "Nothing captured yet.", "Export", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        using (var d = new SaveFileDialog { Filter = "pcap files (*.pcap)|*.pcap", FileName = "mcastscope-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".pcap" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try { File.WriteAllBytes(d.FileName, engine.PcapBytes()); Note("Saved " + Path.GetFileName(d.FileName)); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    void SaveCsv()
    {
        using (var d = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "mcast-streams-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try { File.WriteAllText(d.FileName, engine.StreamsCsv(), new UTF8Encoding(true)); Note("Saved " + Path.GetFileName(d.FileName)); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    // ------------------------------------------------------------ refresh (once a second)

    void OnTick()
    {
        ticks++;
        engine.Tick();
        if (ticks % 10 == 1 && !readingJoins)
        {
            readingJoins = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var joins = Engine.ReadOsJoins();
                lock (engine.Lock) { foreach (var j in engine.ToolJoins.Values) joins.Add(j.Group); engine.OsJoins = joins; }
                readingJoins = false;
            });
        }
        if (ticks % 3 == 0)
        {
            var list = ScanInterfaces();
            string sig = string.Join(";", list.Select(i => i.Id + "=" + i.Ip + "/" + i.Up));
            if (sig != adapterSignature) LoadInterfaces();
        }
        if (lblNote.Text != "" && DateTime.Now > noteUntil) lblNote.Text = "";
        RefreshAll();
    }

    void RefreshAll()
    {
        RefreshStatus();
        RefreshPage();
    }

    void RefreshPage()
    {
        switch (currentPage)
        {
            case "overview": RefreshOverview(); break;
            case "streams": RefreshStreams(); break;
            case "control": RefreshControl(); break;
            case "topology": RefreshTopology(); break;
            case "events": RefreshEvents(); break;
            case "join": RefreshJoins(); break;
            case "sender": RefreshSender(); break;
            case "labels": RefreshLabels(); break;
        }
    }

    void RefreshStatus()
    {
        CaptureState c;
        lock (engine.Lock) c = engine.Cap;
        string text;
        if (c.Running) text = (c.Mode == "replay" ? "Replaying " : "Capturing on ") + c.Iface.Replace("file: ", "");
        else if (c.Error != "") text = "Stopped: " + c.Error;
        else text = "Idle";
        pill.Set(c.Running, text);
        if (c.Running) btnStartStop.Set(BtnKind.Danger, "Stop capture", "");
        else btnStartStop.Set(BtnKind.Primary, "Start capture", "");
        cboIface.Enabled = fFilter.Enabled = !c.Running;
    }

    void RefreshOverview()
    {
        double now = U.Now();
        lock (engine.Lock)
        {
            var rmacs = engine.RouterMacs();
            var act = engine.Streams.Values.Where(s => now - s.Last < 10).ToList();
            int routed = act.Count(s => engine.GetVerdict(s, rmacs).Kind == "routed");
            int groups = engine.Streams.Values.Select(s => s.Group).Distinct().Count();
            int sources = engine.Streams.Values.Select(s => s.Src).Distinct().Count();
            tStreams.Set(act.Count + " active", "of " + engine.Streams.Count + " seen · " + groups + " groups · " + routed + " routed", Color.Empty);
            tTraffic.Set(U.Rate(engine.CurBps).Trim() + "bit/s", U.Num(engine.CurPps) + " packets/s · " + U.Num(engine.TotalPkts) + " total", Color.Empty);
            var q = engine.ElectedQuerier(now);
            if (q != null) tQuerier.Set(q.Ip, "IGMPv" + q.Version + (q.Interval > 0 ? " · every " + U.R1(q.Interval) + " s" : "") + (engine.Queriers.Values.Count(x => x.Family == 4) > 1 ? " · " + engine.Queriers.Values.Count(x => x.Family == 4) + " heard" : ""), Theme.Good);
            else tQuerier.Set("None heard", engine.Cap.Running && now - engine.Started > 130 ? "No queries for 2 minutes" : "Queries come every 60-125 s", now - engine.Started > 130 && engine.Cap.Running ? Theme.Warn : Color.Empty);
            string dr = engine.PimDr(now);
            tDr.Set(dr != "" ? dr : "-", engine.Routers.Count + (engine.Routers.Count == 1 ? " router or gateway seen" : " routers or gateways seen"), Color.Empty);
            chart.SetData(engine.Hist.ToList());
            chartCard.SetNote("now " + U.Rate(engine.CurBps).Trim() + "bit/s");
            alarms.SetItems(engine.Alarms.ToList());
            alarmCard.SetNote(engine.Alarms.Count == 0 ? "" : engine.Alarms.Count + " active");
        }
    }

    void RefreshStreams()
    {
        if (currentPage != "streams") return;
        double now = U.Now();
        string q = fStreamFilter.Text.Trim().ToLowerInvariant();
        bool hc = chkHideCtl.Checked, ho = chkHideIdle.Checked;
        var rows = new List<RowData>();
        lock (engine.Lock)
        {
            var rmacs = engine.RouterMacs();
            foreach (var s in engine.Streams.Values)
            {
                if (hc && (s.Category == "control" || s.Category == "discovery")) continue;
                double age = now - s.Last;
                if (ho && age > 60) continue;
                string vend = Known.Vendor(s.Mac);
                if (q != "" && !(s.Group + " " + s.Src + " " + vend + " " + s.Mac + " " + s.Label + " " + s.Kind + " " + s.Dport).ToLowerInvariant().Contains(q)) continue;
                var v = engine.GetVerdict(s, rmacs);
                bool joined = engine.Joined(s);
                string path = v.Kind == "local" ? "local:LOCAL L2" : v.Kind == "routed" ? "routed:ROUTED" : "dim:unknown";
                string state = s.Stopped ? "err:stopped" : !joined ? "warn:unjoined" : age < 10 ? "ok:flowing" : "dim:idle";
                rows.Add(new RowData
                {
                    Key = s.Key, Dim = s.Stopped, Estimated = s.Mct == null,
                    Values = new object[]
                    {
                        path, state, s.Group, s.Dport != 0 ? (object)s.Dport : (object)s.Proto, s.Label, s.Src, vend != "" ? vend : s.Mac,
                        s.TtlLast, v.Hops, s.Kind, Math.Round(s.Pps, 1), Math.Round(s.Bps), (double)s.Loss, (double)s.CcErr, Math.Round(s.Jitter * 1000, 2), Math.Round(age, 1)
                    }
                });
            }
        }
        bool first = gStreams.Rows.Count == 0;
        SyncGrid(gStreams, rows);
        if (first && rows.Count > 0 && gStreams.SortedColumn == null) gStreams.Sort(gStreams.Columns[11], ListSortDirection.Descending);
        var cur = gStreams.CurrentRow != null ? gStreams.CurrentRow.Tag as RowData : null;
        if (cur != null) selStream = cur.Key;
        RefreshDetail();
    }

    void RefreshDetail()
    {
        string text = "Select a stream.";
        lock (engine.Lock)
        {
            McStream s;
            if (selStream != null && engine.Streams.TryGetValue(selStream, out s))
            {
                var v = engine.GetVerdict(s, engine.RouterMacs());
                string vend = Known.Vendor(s.Mac);
                var L = new List<string[]>
                {
                    new[] { "Group", s.Group + "  port " + s.Dport + "  (" + (s.Label != "" ? s.Label : "no label") + ")" },
                    new[] { "Source", s.Src + ":" + s.Sport + "   MAC " + s.Mac + "  " + vend + (s.Vlan >= 0 ? "   VLAN " + s.Vlan : "") },
                    new[] { "Path", v.Kind.ToUpperInvariant() + " - " + v.Why },
                    new[] { "TTL", "last " + s.TtlLast + ", min " + s.TtlMin + ", max " + s.TtlMax },
                    new[] { "Type", s.Kind + (s.HasSsrc ? "   SSRC " + s.Ssrc.ToString("x8") + ", payload type " + s.RtpPt : "") },
                    new[] { "Traffic", U.R1(s.Pps) + " pps, " + U.Rate(s.Bps) + "bit/s, total " + s.Pkts + " packets / " + U.Rate(s.Bytes) + "B" },
                    new[] { "Quality", "loss " + s.Loss + ", reordered " + s.Reorder + ", duplicates " + s.Dup + ", TS CC errors " + s.CcErr + ", jitter " + (s.Jitter * 1000).ToString("0.00") + " ms, max gap " + (s.MaxGap * 1000).ToString("0.0") + " ms" },
                    new[] { "Seen", "first " + U.Clock(s.First) + ", last " + U.Clock(s.Last) + ", stopped " + s.Stops + "x" },
                    new[] { "Joined here", engine.Joined(s) ? "yes" : "NO - arriving without a join from this PC (snooping off / flooded / SPAN)" },
                };
                if (s.Mct != null)
                    L.Add(new[] { "Test packet", "sender " + s.Mct.Sender + ", sent with TTL " + s.Mct.InitTtl + " -> " + s.Mct.Hops + " hop(s) exact, one-way delay " +
                                                 (double.IsNaN(s.Mct.LatencyMs) ? "n/a (clocks not in sync)" : s.Mct.LatencyMs + " ms") });
                L.Add(new[] { "Router check", v.Kind == "routed" ? "show ip mroute " + s.Group + " " + s.Src + "  |  show ip rpf " + s.Src + "  |  show ip pim rp mapping " + s.Group
                                                                 : "show ip igmp snooping groups | i " + s.Group + "  |  show mac address-table address " + s.Mac });
                text = string.Join("\r\n", L.Select(x => x[0].PadRight(13) + x[1]));
            }
        }
        if (txtDetail.Text != text) txtDetail.Text = text;
    }

    void RefreshControl()
    {
        double now = U.Now();
        var qr = new List<RowData>();
        var rr = new List<RowData>();
        var gr = new List<RowData>();
        lock (engine.Lock)
        {
            var el = engine.ElectedQuerier(now);
            foreach (var q in engine.Queriers.Values.OrderBy(x => Engine.IpSortKey(x.Ip)))
            {
                string vend = Known.Vendor(q.Mac);
                string role = q == el ? "ok:QUERIER" : q.Family == 4 ? "info:non-querier" : "";
                qr.Add(new RowData { Key = q.Ip, Values = new object[] { q.Ip, (q.Family == 6 ? "MLDv" : "IGMPv") + q.Version, role, vend != "" ? vend + "  " + q.Mac : q.Mac,
                                                                         q.Interval > 0 ? q.Interval : 0.0, q.MaxResp, q.Count, q.Gsq, q.Last >= 0 ? now - q.Last : -1.0 } });
            }
            string dr = engine.PimDr(now);
            foreach (var r in engine.Routers.Values.OrderBy(x => Engine.IpSortKey(x.Ip)))
            {
                string vend = Known.Vendor(r.Mac);
                string pim = r.Pim != null ? "DR prio " + r.Pim.DrPrio + ", hold " + r.Pim.Holdtime + "s" + (r.Ip == dr ? "  (DR)" : "") : "";
                string ospf = r.Ospf != null ? "RID " + r.Ospf.Rid + " area " + r.Ospf.Area + (r.Ospf.Prio >= 0 ? " prio " + r.Ospf.Prio : "") + (r.Ospf.Dr != "" ? " DR " + r.Ospf.Dr : "") : "";
                string vrrp = r.Vrrp != null ? "VRID " + r.Vrrp.Vrid + " prio " + r.Vrrp.Prio + " " + r.Vrrp.State + " VIP " + string.Join(",", r.Vrrp.Vips) : "";
                string hsrp = r.Hsrp != null ? "v" + r.Hsrp.Ver + " grp " + r.Hsrp.Group + " " + r.Hsrp.State + " prio " + r.Hsrp.Prio + " VIP " + r.Hsrp.Vip : "";
                string protos = string.Join("|", r.Protos.Select(x => (x == "PIM" && r.Ip == dr ? "ok:PIM DR" : "info:" + x)));
                rr.Add(new RowData { Key = r.Ip, Values = new object[] { r.Ip, vend != "" ? vend + "  " + r.Mac : r.Mac, protos, pim, ospf, vrrp, hsrp, now - r.Last } });
            }
            foreach (var g in engine.Groups.Values.OrderByDescending(x => x.LastReport))
            {
                var reps = g.Reporters.Keys.OrderBy(x => x).ToList();
                bool seen = engine.Streams.Values.Any(s => s.Group == g.Group);
                gr.Add(new RowData { Key = g.Group, Values = new object[] { g.Group, engine.LabelFor(g.Group, 0)[0], g.Version, g.Mode == "SSM" ? "info:SSM" : "dim:ASM",
                                                                            string.Join(", ", g.Sources), reps.Count + (reps.Count > 0 ? "   " + string.Join(", ", reps.Take(3)) + (reps.Count > 3 ? "…" : "") : ""),
                                                                            g.LastReport >= 0 ? now - g.LastReport : -1.0, (double)g.Leaves, seen ? "ok:yes" : "warn:no" } });
            }
        }
        SyncGrid(gQ, qr);
        SyncGrid(gR, rr);
        SyncGrid(gG, gr);
    }

    void RefreshTopology()
    {
        double now = U.Now();
        bool inc = chkTopoCtl.Checked;
        var list = new List<TopoStream>();
        var rs = new List<TopoRouter>();
        string nic;
        lock (engine.Lock)
        {
            var rmacs = engine.RouterMacs();
            foreach (var s in engine.Streams.Values.Where(x => now - x.Last < 120 && (inc || !(x.Category == "control" || x.Category == "discovery"))).Take(80))
            {
                string vend = Known.Vendor(s.Mac);
                list.Add(new TopoStream { Src = s.Src, Group = s.Group, Dport = s.Dport, Pps = s.Pps, Stopped = s.Stopped, Joined = engine.Joined(s),
                                          Verdict = engine.GetVerdict(s, rmacs).Kind, SrcNote = vend, GroupNote = s.Label != "" ? s.Label : s.Kind });
            }
            string dr = engine.PimDr(now);
            foreach (var r in engine.Routers.Values) rs.Add(new TopoRouter { Ip = r.Ip, Dr = r.Ip == dr, Protos = string.Join(" · ", r.Protos) });
            nic = engine.Local.Ip != "" ? engine.Local.Ip : engine.Local.Iface;
        }
        topo.SetData(list, rs, nic);
    }

    void RefreshEvents()
    {
        if (currentPage != "events") return;
        string kind = cboKind.SelectedIndex <= 0 ? "" : (string)cboKind.SelectedItem;
        string q = fEventSearch.Text.Trim().ToLowerInvariant();
        List<McEvent> evs;
        int gen;
        lock (engine.Lock) { evs = engine.Events.ToList(); gen = engine.Generation; }
        Func<McEvent, bool> ok = e => (kind == "" || e.Kind == kind) && (q == "" || e.Text.ToLowerInvariant().Contains(q));
        Func<McEvent, object[]> vals = e => new object[] { e.T, (e.Level == "err" ? "err" : e.Level == "warn" ? "warn" : e.Level == "ok" ? "ok" : "info") + ":" + e.Kind, e.Text };
        if (eventsDirty || gen != lastEventGen)
        {
            eventsDirty = false;
            lastEventGen = gen;
            gEvents.Rows.Clear();
            var rows = evs.Where(ok).Select(e => vals(e)).ToList();
            foreach (var r in rows) gEvents.Rows.Add(r);
        }
        else
        {
            var fresh = evs.Where(e => e.Seq > lastEventSeq && ok(e)).ToList();   // newest first
            for (int i = fresh.Count - 1; i >= 0; i--) gEvents.Rows.Insert(0, vals(fresh[i]));
            while (gEvents.Rows.Count > 1000) gEvents.Rows.RemoveAt(gEvents.Rows.Count - 1);
        }
        lastEventSeq = evs.Count > 0 ? evs[0].Seq : lastEventSeq;
    }

    void RefreshJoins()
    {
        if (currentPage != "join") return;
        var rows = new List<RowData>();
        string os;
        lock (engine.Lock)
        {
            foreach (var kv in engine.ToolJoins)
                rows.Add(new RowData { Key = kv.Key, Values = new object[] { kv.Value.Group, kv.Value.Source, kv.Value.Source != "" ? "info:SSM" : "dim:ASM" } });
            os = string.Join("   ", engine.OsJoins.OrderBy(x => x.Contains(":")).ThenBy(x => Engine.IpSortKey(x)));
        }
        SyncGrid(gJoins, rows);
        string txt = "Windows is joined to: " + (os != "" ? os : "(reading…)");
        if (lblOsJoins.Text != txt) lblOsJoins.Text = txt;
    }

    void RefreshSender()
    {
        if (currentPage != "sender") return;
        var s = engine.Sender;
        string text;
        Color c = Theme.SubText;
        if (s == null) text = "Not sending.";
        else if (s.Error != "") { text = "Stopped with an error: " + s.Error; c = Theme.Bad; }
        else if (s.Running)
        {
            text = "Sending to " + s.Group + ":" + s.Port + " at " + U.R1(s.Pps) + " packets/s, TTL " + s.Ttl + ", DSCP " + s.Dscp + "  ·  " + Interlocked.Read(ref s.Sent) + " sent in " + Math.Round(U.Now() - s.StartedAt) + " s";
            c = Theme.Good;
        }
        else text = "Stopped. " + Interlocked.Read(ref s.Sent) + " packets were sent to " + s.Group + ":" + s.Port + ".";
        if (lblSendStatus.Text != text) lblSendStatus.Text = text;
        lblSendStatus.ForeColor = c;
        btnSendStop.Enabled = s != null && s.Running;
    }

    void RefreshLabels()
    {
        if (currentPage != "labels") return;
        lock (engine.Lock)
        {
            int count = engine.Ring.Count;
            string t = count == 0 ? "Nothing captured yet. McastScope keeps the last 20,000 multicast frames." : count.ToString("#,0") + " multicast frames kept (the last 20,000 are kept).";
            if (lblFrames.Text != t) lblFrames.Text = t;
            int sig = engine.UserLabels.Count;
            if (sig != labelsShown || gLabels.Rows.Count != sig)
            {
                labelsShown = sig;
                gLabels.Rows.Clear();
                foreach (var l in engine.UserLabels) gLabels.Rows.Add(l.Cidr, l.Port == 0 ? "any" : l.Port.ToString(), l.Name);
            }
        }
    }

    // ------------------------------------------------------------ settings file

    void SaveConfig()
    {
        try
        {
            var it = cboIface.SelectedItem as NicItem;
            var lines = new List<string>
            {
                "interface=" + (it != null ? it.Name : savedIface), "filter=" + fFilter.Text, "subnet=" + fSubnet.Text,
                "speed=" + cboSpeed.SelectedIndex, "stopsecs=" + engine.StopSecs, "stormpps=" + engine.StormPps,
                "sendgroup=" + fsGroup.Text, "sendport=" + fsPort.Text, "sendpps=" + fsPps.Text, "sendsize=" + fsSize.Text, "sendttl=" + fsTtl.Text, "senddscp=" + fsDscp.Text,
            };
            File.WriteAllLines(configPath, lines);
        }
        catch { }
    }

    void LoadConfig()
    {
        try
        {
            if (File.Exists(configPath))
                foreach (var line in File.ReadAllLines(configPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1);
                    double d;
                    int n;
                    switch (k)
                    {
                        case "interface": savedIface = v; break;
                        case "filter": fFilter.Text = v; break;
                        case "subnet": fSubnet.Text = v; break;
                        case "speed": if (int.TryParse(v, out n) && n >= 0 && n < cboSpeed.Items.Count) cboSpeed.SelectedIndex = n; break;
                        case "stopsecs": if (double.TryParse(v, out d) && d >= 1) engine.StopSecs = d; break;
                        case "stormpps": if (double.TryParse(v, out d) && d >= 1) engine.StormPps = d; break;
                        case "sendgroup": fsGroup.Text = v; break;
                        case "sendport": fsPort.Text = v; break;
                        case "sendpps": fsPps.Text = v; break;
                        case "sendsize": fsSize.Text = v; break;
                        case "sendttl": fsTtl.Text = v; break;
                        case "senddscp": fsDscp.Text = v; break;
                    }
                }
        }
        catch { }
        fStopSecs.Text = U.R1(engine.StopSecs);
        fStorm.Text = engine.StormPps.ToString("0");
    }

    // ------------------------------------------------------------ entry point

    static string Arg(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => a.TrimStart('-', '/').Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    [STAThread]
    static void Main(string[] args)
    {
        // Options: --dark | --light, --page <name>, --iface "<card name>", --pcap <file> [--speed N] [--subnet 10.1.1.0/24]
        string forced = args.Select(a => a.TrimStart('-', '/').ToLowerInvariant()).FirstOrDefault(a => a == "dark" || a == "light");
        try { SetProcessDPIAware(); } catch { }
        try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.S = g.DpiX / 96f; } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Theme.Init(forced);
        ThreadPool.QueueUserWorkItem(delegate { Known.LoadManuf(); });
        var form = new MainForm();
        string page = Arg(args, "page"), iface = Arg(args, "iface"), pcap = Arg(args, "pcap"), speed = Arg(args, "speed"), subnet = Arg(args, "subnet");
        form.Shown += delegate
        {
            if (pcap != null)
            {
                double sp;
                if (speed == null || !double.TryParse(speed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sp)) sp = 1;
                form.ReplayFile(Path.GetFullPath(pcap), sp, subnet);
            }
            else if (iface != null) form.StartCaptureOn(iface);
        };
        if (page != null) form.OpenPage(page.ToLowerInvariant());
        Application.Run(form);
    }
}
