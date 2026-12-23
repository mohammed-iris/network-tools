// MyDHCP - modern GUI (Windows 11 style). Compiled together with MyDHCP.cs (the DHCP engine).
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
using System.Windows.Forms;
using Microsoft.Win32;

// ============================================================ theme

static class Theme
{
    public static bool Dark;
    public static Color Bg, Sidebar, Surface, Input, Border, Text, SubText, Accent, AccentHover, AccentText, AccentSoft, Good, Warn, Bad, Purple, Info;
    public static Font Base, Semi, Small, CardTitle, PageTitle, Big, Icon, Mono;

    // Display scale (1.0 = 100%, 1.25 = 125% ...). Used for everything we draw ourselves.
    public static float S = 1f;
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
            AccentSoft = H(0x1D3646); Good = H(0x6CCB5F); Warn = H(0xF2C14E); Bad = H(0xFF8F8F); Purple = H(0xC3A6FF); Info = H(0x8DB4D9);
        }
        else
        {
            Bg = H(0xF3F3F3); Sidebar = H(0xEBEBEB); Surface = H(0xFFFFFF); Input = H(0xFBFBFB); Border = H(0xE0E0E0);
            Text = H(0x1B1B1B); SubText = H(0x5F5F5F); Accent = H(0x005FB8); AccentHover = H(0x1A70C2); AccentText = Color.White;
            AccentSoft = H(0xDDEBF8); Good = H(0x107C10); Warn = H(0x9D5D00); Bad = H(0xC42B1C); Purple = H(0x6B3FA0); Info = H(0x3A6EA5);
        }
        Base = new Font("Segoe UI", 9.5f);
        Semi = new Font("Segoe UI Semibold", 9.5f);
        Small = new Font("Segoe UI", 8.75f);
        CardTitle = new Font("Segoe UI Semibold", 11f);
        PageTitle = new Font("Segoe UI Semibold", 20f);
        Big = new Font("Segoe UI Semibold", 18f);
        Icon = new Font("Segoe MDL2 Assets", 11f);
        Mono = new Font("Consolas", 9.5f);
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

    public static void StyleGrid(DataGridView g, bool editable)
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
        g.ColumnHeadersHeight = Px(36);
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.DefaultCellStyle.BackColor = Surface;
        g.DefaultCellStyle.ForeColor = Text;
        g.DefaultCellStyle.SelectionBackColor = AccentSoft;
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.DefaultCellStyle.Font = Base;
        g.DefaultCellStyle.Padding = new Padding(Px(6), 0, 0, 0);
        g.RowTemplate.Height = Px(32);
        g.RowHeadersVisible = false;
        g.AllowUserToResizeRows = false;
        g.AllowUserToAddRows = editable;
        g.AllowUserToDeleteRows = editable;
        g.ReadOnly = !editable;
        g.SelectionMode = editable ? DataGridViewSelectionMode.CellSelect : DataGridViewSelectionMode.FullRowSelect;
        g.MultiSelect = false;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        g.Dock = DockStyle.Fill;
    }
}

// ============================================================ controls

class Card : Panel
{
    public string Title = "";
    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }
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
        if (Title.Length > 0) TextRenderer.DrawText(g, Title, Theme.CardTitle, new Point(Theme.Px(18), Theme.Px(14)), Enabled ? Theme.Text : Theme.SubText);
    }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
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
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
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
    public void Refresh(BtnKind kind, string text, string glyph) { Kind = kind; Glyph = glyph; Text = text; Invalidate(); }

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
        Cursor = Cursors.IBeam;
        Click += delegate { Box.Focus(); };
    }
    public override string Text { get { return Box.Text; } set { Box.Text = value; } }
    public bool ReadOnly
    {
        get { return Box.ReadOnly; }
        set
        {
            Box.ReadOnly = value;
            BackColor = Box.BackColor = value ? Theme.Mix(Theme.Surface, Theme.Text, 0.04) : Theme.Input;
            Box.ForeColor = value ? Theme.SubText : Theme.Text;
            Box.TabStop = !value;
            Invalidate();
        }
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = Theme.Px(11);
        Box.SetBounds(pad, (Height - Box.Height) / 2, Width - 2 * pad, Box.Height);
        if (!Box.Focused) { Box.SelectionStart = 0; Box.SelectionLength = 0; }   // show text from the start after resizing
    }
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Box.ForeColor = Enabled && !ReadOnly ? Theme.Text : Theme.SubText;
        Invalidate();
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

class UsageBar : Control
{
    public int Leased, Offered, Reserved, Free, Other;
    public UsageBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 50;
    }
    public void Set(int leased, int offered, int reserved, int free, int other)
    {
        if (leased == Leased && offered == Offered && reserved == Reserved && free == Free && other == Other) return;
        Leased = leased; Offered = offered; Reserved = reserved; Free = free; Other = other; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBg(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bar = new RectangleF(0, Theme.Pf(2), Width - 1, Theme.Pf(12));
        int total = Leased + Offered + Reserved + Free + Other;
        using (var p = Theme.Round(bar, Theme.Pf(6)))
        {
            using (var b = new SolidBrush(Theme.Mix(Theme.ParentBg(this), Theme.Text, 0.09))) g.FillPath(b, p);
            if (total > 0)
            {
                g.SetClip(p);
                float x = 0;
                var parts = new[] { Tuple.Create(Leased, Theme.Good), Tuple.Create(Offered, Theme.Warn), Tuple.Create(Reserved, Theme.Purple), Tuple.Create(Other, Theme.Info) };
                foreach (var part in parts)
                {
                    float w = bar.Width * part.Item1 / total;
                    if (w > 0) using (var b = new SolidBrush(part.Item2)) g.FillRectangle(b, x, bar.Y, w, bar.Height);
                    x += w;
                }
                g.ResetClip();
            }
        }
        var legend = new[]
        {
            Tuple.Create("Leased " + Leased, Theme.Good), Tuple.Create("Offered " + Offered, Theme.Warn),
            Tuple.Create("Reserved " + Reserved, Theme.Purple), Tuple.Create("This PC / gateway " + Other, Theme.Info),
            Tuple.Create("Free " + Free, Theme.Mix(Theme.ParentBg(this), Theme.Text, 0.25))
        };
        int lx = 0, dot = Theme.Px(10), gap = Theme.Px(14), space = Theme.Px(18);
        int textH = TextRenderer.MeasureText("Ag", Theme.Small).Height;
        int rowY = Theme.Px(24);
        foreach (var l in legend)
        {
            using (var b = new SolidBrush(l.Item2)) g.FillEllipse(b, lx, rowY + (textH - dot) / 2f, dot, dot);
            TextRenderer.DrawText(g, l.Item1, Theme.Small, new Point(lx + gap, rowY), Theme.SubText);
            lx += gap + TextRenderer.MeasureText(l.Item1, Theme.Small).Width + space;
        }
    }
}

// ============================================================ data

class IfaceItem
{
    public string Name, Description, Kind;
    public IPAddress Ip, Mask, Gateway;
    public bool UsesDhcp, Up;
    public int Index = -1;
    public byte[] Mac = new byte[6];
    public override string ToString()
    {
        string state = Ip != null ? Ip.ToString() : (Up ? "no IPv4 address" : "not connected");
        return Name + "   ·   " + Kind + "   ·   " + state;
    }
}

class PoolInfo
{
    public bool Valid;
    public string Message = "";
    public uint Start, End;
    public int Leased, Offered, Reserved, Free, Other;
    public bool Truncated;
    public List<string[]> Rows = new List<string[]>();
    public List<Color> Colors = new List<Color>();
}

// ============================================================ main window

class MainForm : Form
{
    const int PageW = 896, PageH = 712;   // content area size at the default window size

    readonly DhcpServer server = new DhcpServer();
    readonly string configPath = Path.Combine(Application.StartupPath, "MyDHCP.ini");

    Panel sidebar = new Panel(), content = new Panel();
    readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
    readonly Dictionary<string, NavButton> navs = new Dictionary<string, NavButton>();
    string currentPage = "";
    StatusPill pill = new StatusPill();
    ModernButton btnStartStop = new ModernButton();

    // overview
    Tile tStatus = new Tile(), tCard = new Tile(), tDevices = new Tile(), tFree = new Tile();
    UsageBar ovBar = new UsageBar();
    TextBox ovActivity = new TextBox();
    readonly List<string> recent = new List<string>();

    // network card
    Card cardChoose = new Card(), cardAddr = new Card();
    ComboBox cboIface = new ComboBox();
    ModernButton btnRefresh = new ModernButton();
    Label lblCardInfo = new Label();
    Field fCardIp = new Field(), fCardMask = new Field(), fCardGw = new Field();
    ModernButton btnApplyStatic = new ModernButton(), btnApplyDhcp = new ModernButton();

    // pool & options
    Card cardPool = new Card(), cardOpts = new Card();
    Field fServerIp = new Field(), fPoolStart = new Field(), fPoolEnd = new Field(), fMask = new Field(),
          fGateway = new Field(), fDns1 = new Field(), fDns2 = new Field(), fDomain = new Field(), fLease = new Field();
    ModernButton btnSuggest = new ModernButton(), btnSave = new ModernButton(), btnProbe = new ModernButton();
    CheckBox chkPing = new CheckBox();
    bool probing;

    // grids
    DataGridView gDevices = new DataGridView(), gPool = new DataGridView(), gDora = new DataGridView(), gRes = new DataGridView();
    Label lblPoolSummary = new Label();
    UsageBar poolBar = new UsageBar();
    ModernButton btnReserveSel = new ModernButton(), btnClearLeases = new ModernButton(), btnDoraClear = new ModernButton(),
                 btnResRemove = new ModernButton(), btnLogClear = new ModernButton();
    TextBox txtLog = new TextBox();
    readonly Dictionary<string, DataGridViewRow> doraRows = new Dictionary<string, DataGridViewRow>();

    Timer timer = new Timer();
    string savedIface = "";
    string adapterSignature = "";
    bool loadingIfaces;
    IfaceItem runningOn;
    DateTime runningSince;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = Theme.Dark ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);          // dark title bar
            int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); // rounded corners (Windows 11)
        }
        catch { }
    }

    public MainForm()
    {
        // Layout below is written in 100%-scale pixels; WinForms scales it to the real display scale on ResumeLayout.
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "MyDHCP";
        Font = Theme.Base;
        ForeColor = Theme.Text;
        BackColor = Theme.Bg;
        ClientSize = new Size(220 + PageW + 64, PageH + 48);
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;

        BuildSidebar();
        content.BackColor = Theme.Bg;
        content.Padding = new Padding(32, 24, 32, 24);
        content.Size = new Size(PageW + 64, PageH + 48);
        content.Dock = DockStyle.Fill;
        Controls.Add(content);
        Controls.Add(sidebar);

        BuildOverview();
        BuildCardPage();
        BuildPoolPage();
        BuildDevicesPage();
        BuildPoolViewPage();
        BuildDoraPage();
        BuildReservationsPage();
        BuildLogPage();

        server.Log += msg => { if (IsHandleCreated) BeginInvoke(new Action(() => AppendLog(msg))); };
        server.Stage += (mac, xid, host, stage, ip) => { if (IsHandleCreated) BeginInvoke(new Action(() => OnStage(mac, xid, host, stage, ip))); };
        timer.Interval = 1000;
        timer.Tick += delegate { OnTick(); };

        LoadConfig();
        LoadInterfaces();
        SetRunningUi(false, "Stopped");
        ShowPage("overview");
        AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  MyDHCP ready. Pick a network card, check the pool, then press Start server.");
        OnTick();
        timer.Start();
        Shown += delegate { ActiveControl = null; };
        FormClosing += delegate { server.Stop(); };
        ResumeLayout(false);
        PerformLayout();
        MinimumSize = new Size(Theme.Px(1000), Theme.Px(640));
    }

    // ------------------------------------------------------------ layout helpers

    void BuildSidebar()
    {
        sidebar.BackColor = Theme.Sidebar;
        sidebar.Size = new Size(220, PageH + 48);
        sidebar.Dock = DockStyle.Left;

        var logo = new Label { Text = "", Font = new Font("Segoe MDL2 Assets", 16f), ForeColor = Theme.Accent, AutoSize = true, Location = new Point(18, 24) };
        var name = new Label { Text = "MyDHCP", Font = new Font("Segoe UI Semibold", 14f), AutoSize = true, Location = new Point(50, 18) };
        var sub = new Label { Text = "DHCP server", ForeColor = Theme.SubText, AutoSize = true, Location = new Point(52, 44) };
        sidebar.Controls.AddRange(new Control[] { logo, name, sub });

        var items = new[]
        {
            new[] { "overview", "Overview", "" },
            new[] { "card", "Network card", "" },
            new[] { "pool", "Pool & options", "" },
            new[] { "devices", "Devices", "" },
            new[] { "poolview", "Address pool", "" },
            new[] { "dora", "DORA stages", "" },
            new[] { "reservations", "Reservations", "" },
            new[] { "log", "Log", "" },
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

        pill.SetBounds(12, sidebar.Height - 112, 196, 30);
        pill.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        btnStartStop.SetBounds(12, sidebar.Height - 70, 196, 44);
        btnStartStop.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        btnStartStop.Font = new Font("Segoe UI Semibold", 10.5f);
        btnStartStop.Click += delegate { if (server.Running) StopServer("Stopped"); else StartServer(); };
        sidebar.Controls.Add(pill);
        sidebar.Controls.Add(btnStartStop);
    }

    Panel NewPage(string key, string title, string subtitle)
    {
        var p = new Panel { BackColor = Theme.Bg, Size = new Size(PageW, PageH), AutoScroll = true, Visible = false };
        p.Controls.Add(new Label { Text = title, Font = Theme.PageTitle, AutoSize = true, Location = new Point(-2, 0), UseMnemonic = false });
        p.Controls.Add(new Label { Text = subtitle, ForeColor = Theme.SubText, AutoSize = false, Location = new Point(0, 44), Size = new Size(PageW, 22),
                                   Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top });
        pages[key] = p;
        return p;
    }

    void AddPage(Panel p) { p.Dock = DockStyle.Fill; content.Controls.Add(p); }

    static Card NewCard(string title, int x, int y, int w, int h, AnchorStyles anchor)
    {
        var c = new Card { Title = title };
        c.SetBounds(x, y, w, h);
        c.Anchor = anchor;
        return c;
    }

    static void AddField(Card c, string label, Control f, ref int y, int width)
    {
        c.Controls.Add(new Label { Text = label, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(18, y), Size = new Size(170, 34) });
        f.SetBounds(196, y, width, 34);
        c.Controls.Add(f);
        f.BringToFront();   // never let the label cover the input box
        y += 44;
    }

    static Label Hint(string text, int x, int y, int w, int h)
    {
        return new Label { Text = text, ForeColor = Theme.SubText, AutoSize = false, Location = new Point(x, y), Size = new Size(w, h) };
    }

    static ModernButton Btn(string text, string glyph, BtnKind kind, int x, int y, int w)
    {
        var b = new ModernButton { Text = text, Glyph = glyph, Kind = kind };
        b.SetBounds(x, y, w, 34);
        return b;
    }

    static Card GridCard(DataGridView g, int y)
    {
        var c = NewCard("", 0, y, PageW, PageH - y, AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
        c.Padding = new Padding(10, 8, 10, 10);
        c.Controls.Add(g);
        return c;
    }

    // ------------------------------------------------------------ pages

    void BuildOverview()
    {
        var p = NewPage("overview", "Overview", "Server status and what's happening on your DHCP network at a glance.");
        var row = new TableLayoutPanel { Location = new Point(0, 84), Size = new Size(PageW, 108), ColumnCount = 4, RowCount = 1, BackColor = Theme.Bg,
                                         Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        for (int i = 0; i < 4; i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        tStatus.Caption = "Server"; tCard.Caption = "Serving on"; tDevices.Caption = "Devices with an IP"; tFree.Caption = "Free addresses";
        var tiles = new[] { tStatus, tCard, tDevices, tFree };
        for (int i = 0; i < 4; i++) { tiles[i].Dock = DockStyle.Fill; tiles[i].Margin = new Padding(0, 0, i < 3 ? 14 : 0, 0); row.Controls.Add(tiles[i], i, 0); }
        p.Controls.Add(row);

        var usage = NewCard("Pool usage", 0, 208, PageW, 112, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
        ovBar.SetBounds(18, 50, PageW - 36, 50);
        ovBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        usage.Controls.Add(ovBar);
        p.Controls.Add(usage);

        var act = NewCard("Recent activity", 0, 336, PageW, PageH - 336, AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
        ovActivity.Multiline = true; ovActivity.ReadOnly = true; ovActivity.BorderStyle = BorderStyle.None;
        ovActivity.BackColor = Theme.Surface; ovActivity.ForeColor = Theme.Text; ovActivity.Font = Theme.Mono;
        ovActivity.ScrollBars = ScrollBars.Vertical; ovActivity.TabStop = false;
        ovActivity.SetBounds(18, 48, PageW - 36, PageH - 336 - 62);
        ovActivity.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        act.Controls.Add(ovActivity);
        p.Controls.Add(act);
        AddPage(p);
    }

    void BuildCardPage()
    {
        var p = NewPage("card", "Network card", "Pick the card that serves addresses. The server listens and answers on this card only; other cards are not affected.");

        cardChoose = NewCard("Serve DHCP on", 0, 84, PageW, 196, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
        cboIface.DropDownStyle = ComboBoxStyle.DropDownList;
        cboIface.FlatStyle = FlatStyle.Flat;
        cboIface.BackColor = Theme.Input;
        cboIface.ForeColor = Theme.Text;
        cboIface.Font = Theme.Base;
        cboIface.DrawMode = DrawMode.OwnerDrawFixed;
        cboIface.ItemHeight = Theme.Px(26);
        cboIface.DrawItem += DrawComboItem;
        cboIface.SetBounds(18, 52, PageW - 36 - 124, 32);
        cboIface.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        cboIface.SelectedIndexChanged += delegate { if (!loadingIfaces) OnIfaceChanged(true); };
        btnRefresh = Btn("Refresh", "", BtnKind.Secondary, PageW - 18 - 112, 50, 112);
        btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnRefresh.Click += delegate { LoadInterfaces(); };
        lblCardInfo.SetBounds(18, 96, PageW - 36 - 270, 90);
        lblCardInfo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        lblCardInfo.ForeColor = Theme.SubText;
        btnProbe = Btn("Check for other DHCP servers", "", BtnKind.Secondary, PageW - 18 - 250, 146, 250);
        btnProbe.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnProbe.Click += delegate { ManualProbe(); };
        cardChoose.Controls.AddRange(new Control[] { cboIface, btnRefresh, lblCardInfo, btnProbe });
        p.Controls.Add(cardChoose);

        cardAddr = NewCard("This card's own IP address", 0, 296, PageW, 296, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
        cardAddr.Controls.Add(Hint("Give the card a fixed address that matches your pool. Windows will ask for administrator permission.", 18, 42, PageW - 36, 22));
        int y = 76;
        AddField(cardAddr, "IP address", fCardIp, ref y, 260);
        AddField(cardAddr, "Subnet mask", fCardMask, ref y, 260);
        AddField(cardAddr, "Gateway (optional)", fCardGw, ref y, 260);
        cardAddr.Controls.Add(Hint("Usually empty. Separate from the gateway given to clients.", 466, fCardGw.Top + 8, PageW - 484, 22));
        btnApplyStatic = Btn("Apply fixed IP", "", BtnKind.Primary, 196, y + 4, 160);
        btnApplyDhcp = Btn("Set back to automatic", "", BtnKind.Secondary, 366, y + 4, 200);
        btnApplyStatic.Click += delegate { ApplyCardStatic(); };
        btnApplyDhcp.Click += delegate { ApplyCardDhcp(); };
        cardAddr.Controls.Add(btnApplyStatic);
        cardAddr.Controls.Add(btnApplyDhcp);
        p.Controls.Add(cardAddr);
        AddPage(p);
    }

    void DrawComboItem(object sender, DrawItemEventArgs e)
    {
        var cbo = (ComboBox)sender;
        bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using (var b = new SolidBrush(sel ? Theme.AccentSoft : Theme.Input)) e.Graphics.FillRectangle(b, e.Bounds);
        if (e.Index < 0) return;
        var it = cbo.Items[e.Index] as IfaceItem;
        var r = new Rectangle(e.Bounds.X + Theme.Px(8), e.Bounds.Y, e.Bounds.Width - Theme.Px(8), e.Bounds.Height);
        Color c = it != null && it.Ip == null ? Theme.SubText : Theme.Text;
        TextRenderer.DrawText(e.Graphics, cbo.Items[e.Index].ToString(), Theme.Base, r, c, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    void BuildPoolPage()
    {
        var p = NewPage("pool", "Pool & options", "The range of addresses to hand out, and the settings every device receives with its address.");

        cardPool = NewCard("Address pool", 0, 84, PageW, 236, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
        int y = 52;
        AddField(cardPool, "Server IP (the card)", fServerIp, ref y, 260);
        fServerIp.ReadOnly = true;
        AddField(cardPool, "Pool start", fPoolStart, ref y, 260);
        btnSuggest = Btn("Suggest pool", "", BtnKind.Secondary, 466, fPoolStart.Top, 150);
        btnSuggest.Click += delegate { SuggestPool(true); };
        cardPool.Controls.Add(btnSuggest);
        AddField(cardPool, "Pool end", fPoolEnd, ref y, 260);
        AddField(cardPool, "Subnet mask", fMask, ref y, 260);
        p.Controls.Add(cardPool);

        cardOpts = NewCard("Options given to clients", 0, 336, PageW, 320, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
        y = 52;
        AddField(cardOpts, "Gateway", fGateway, ref y, 260);
        cardOpts.Controls.Add(Hint("Any router IP, not necessarily this PC. Empty = none.", 466, fGateway.Top + 8, PageW - 484, 22));
        AddField(cardOpts, "DNS server 1", fDns1, ref y, 260);
        AddField(cardOpts, "DNS server 2", fDns2, ref y, 260);
        AddField(cardOpts, "Domain name", fDomain, ref y, 260);
        cardOpts.Controls.Add(Hint("Optional, e.g. lab.local", 466, fDomain.Top + 8, PageW - 484, 22));
        AddField(cardOpts, "Lease time (minutes)", fLease, ref y, 120);
        chkPing.Text = "Ping each address before offering it, and skip addresses another device already uses";
        chkPing.AutoSize = true;
        chkPing.Checked = true;
        chkPing.ForeColor = Theme.Text;
        chkPing.Location = new Point(196, y + 4);
        cardOpts.Controls.Add(chkPing);
        p.Controls.Add(cardOpts);

        btnSave = Btn("Save settings", "", BtnKind.Secondary, 0, 672, 150);
        btnSave.Click += delegate { if (SaveConfig()) Toast("Settings saved"); };
        p.Controls.Add(btnSave);
        AddPage(p);
    }

    void BuildDevicesPage()
    {
        var p = NewPage("devices", "Devices", "Devices that have received an address from this server.");
        btnReserveSel = Btn("Reserve selected device", "", BtnKind.Secondary, 0, 82, 210);
        btnClearLeases = Btn("Clear all leases", "", BtnKind.Secondary, 220, 82, 160);
        btnReserveSel.Click += delegate { ReserveSelected(); };
        btnClearLeases.Click += delegate
        {
            if (MessageBox.Show(this, "Forget all leases? Devices keep their address until they renew, then may get a different one.", "Clear leases",
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { server.ClearLeases(); RefreshLeases(); }
        };
        p.Controls.Add(btnReserveSel);
        p.Controls.Add(btnClearLeases);
        Theme.StyleGrid(gDevices, false);
        foreach (var c in new[] { "IP address", "MAC address", "Device name", "Status", "Expires" }) gDevices.Columns.Add(c.Replace(" ", ""), c);
        p.Controls.Add(GridCard(gDevices, 130));
        AddPage(p);
    }

    void BuildPoolViewPage()
    {
        var p = NewPage("poolview", "Address pool", "Every address in the pool and who has it. Shows a preview while the server is stopped.");
        lblPoolSummary.SetBounds(0, 80, PageW, 24);
        lblPoolSummary.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        lblPoolSummary.Font = Theme.Semi;
        poolBar.SetBounds(0, 108, PageW, 50);
        poolBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        p.Controls.Add(lblPoolSummary);
        p.Controls.Add(poolBar);
        Theme.StyleGrid(gPool, false);
        foreach (var c in new[] { "IP address", "Status", "MAC address", "Device name", "Expires" }) gPool.Columns.Add(c.Replace(" ", ""), c);
        p.Controls.Add(GridCard(gPool, 164));
        AddPage(p);
    }

    void BuildDoraPage()
    {
        var p = NewPage("dora", "DORA stages", "① Discover: device asks  →  ② Offer: server offers an IP  →  ③ Request: device accepts  →  ④ Ack: server confirms.");
        p.Controls.Add(Hint("Each row is one exchange, newest first. Renewals skip ① and ② and go straight to Request → Ack.", 0, 90, PageW - 130, 22));
        btnDoraClear = Btn("Clear", "", BtnKind.Secondary, PageW - 110, 82, 110);
        btnDoraClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnDoraClear.Click += delegate { gDora.Rows.Clear(); doraRows.Clear(); };
        p.Controls.Add(btnDoraClear);
        Theme.StyleGrid(gDora, false);
        foreach (var c in new[] { "Started", "Device MAC", "Name", "① Discover", "② Offer", "③ Request", "④ Ack", "Result" }) gDora.Columns.Add("c" + gDora.Columns.Count, c);
        gDora.Columns[0].FillWeight = 70; gDora.Columns[2].FillWeight = 80; gDora.Columns[7].FillWeight = 130;
        p.Controls.Add(GridCard(gDora, 130));
        AddPage(p);
    }

    void BuildReservationsPage()
    {
        var p = NewPage("reservations", "Reservations", "Always give a device the same IP. Type a MAC and IP below, or use \"Reserve selected device\" on the Devices page.");
        p.Controls.Add(Hint("MAC can be written as AA-BB-CC-DD-EE-FF, AA:BB:CC:DD:EE:FF or AABBCCDDEEFF. Edit while the server is stopped.", 0, 90, PageW - 200, 22));
        btnResRemove = Btn("Remove selected", "", BtnKind.Secondary, PageW - 170, 82, 170);
        btnResRemove.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnResRemove.Click += delegate
        {
            if (gRes.CurrentCell == null || server.Running) return;
            var row = gRes.Rows[gRes.CurrentCell.RowIndex];
            if (!row.IsNewRow) gRes.Rows.Remove(row);
        };
        p.Controls.Add(btnResRemove);
        Theme.StyleGrid(gRes, true);
        gRes.Columns.Add("mac", "MAC address");
        gRes.Columns.Add("ip", "IP address");
        gRes.Columns.Add("name", "Name / note");
        p.Controls.Add(GridCard(gRes, 130));
        AddPage(p);
    }

    void BuildLogPage()
    {
        var p = NewPage("log", "Log", "Everything the server did, newest at the bottom.");
        btnLogClear = Btn("Clear", "", BtnKind.Secondary, PageW - 110, 82, 110);
        btnLogClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnLogClear.Click += delegate { txtLog.Clear(); };
        p.Controls.Add(btnLogClear);
        txtLog.Multiline = true; txtLog.ReadOnly = true; txtLog.BorderStyle = BorderStyle.None;
        txtLog.BackColor = Theme.Surface; txtLog.ForeColor = Theme.Text; txtLog.Font = Theme.Mono; txtLog.ScrollBars = ScrollBars.Vertical;
        var c = GridCard(null, 130);
        c.Padding = new Padding(16, 14, 6, 10);
        txtLog.Dock = DockStyle.Fill;
        c.Controls.Add(txtLog);
        p.Controls.Add(c);
        AddPage(p);
    }

    public void OpenPage(string key) { if (pages.ContainsKey(key)) ShowPage(key); }

    void ShowPage(string key)
    {
        if (currentPage == key) return;
        currentPage = key;
        foreach (var kv in pages) kv.Value.Visible = kv.Key == key;
        foreach (var kv in navs) { kv.Value.Selected = kv.Key == key; kv.Value.Invalidate(); }
        if (key == "poolview") RefreshPool(ComputePool());
    }

    void Toast(string msg) { AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  " + msg); pill.Set(server.Running, msg); }

    void AppendLog(string msg)
    {
        txtLog.AppendText(msg + Environment.NewLine);
        recent.Add(msg);
        while (recent.Count > 60) recent.RemoveAt(0);
        ovActivity.Text = string.Join(Environment.NewLine, recent);
        ovActivity.SelectionStart = ovActivity.TextLength;
        ovActivity.ScrollToCaret();
    }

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

    // Physical cards = adapters with a hardware connector (same rule as Get-NetAdapter -Physical).
    // The WMI query is only re-run when the set of adapters changes (e.g. a USB adapter is plugged in).
    HashSet<string> physicalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string physicalKey = null;

    HashSet<string> GetPhysicalIds(NetworkInterface[] all)
    {
        string key = string.Join(",", all.Select(n => n.Id).OrderBy(x => x));
        if (key == physicalKey) return physicalIds;
        physicalKey = key;
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using (var s = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2",
                "SELECT DeviceID FROM MSFT_NetAdapter WHERE ConnectorPresent = TRUE"))
            {
                foreach (System.Management.ManagementObject mo in s.Get())
                {
                    var id = mo["DeviceID"] as string;
                    if (id != null) ids.Add(id);
                }
            }
        }
        catch { }
        physicalIds = ids;
        return ids;
    }

    List<IfaceItem> ScanInterfaces()
    {
        var list = new List<IfaceItem>();
        var all = NetworkInterface.GetAllNetworkInterfaces();
        var phys = GetPhysicalIds(all);
        foreach (var n in all.OrderBy(x => x.Name))
        {
            string d0 = n.Description ?? "";
            if (d0.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0 || n.Name.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (phys.Count > 0 && !phys.Contains(n.Id)) continue;   // virtual / software adapter
            var t = n.NetworkInterfaceType;
            if (t == NetworkInterfaceType.Loopback || t == NetworkInterfaceType.Tunnel) continue;
            string desc = n.Description ?? "";
            if (desc.IndexOf("Miniport", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("Kernel Debug", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            IPInterfaceProperties props;
            try { props = n.GetIPProperties(); } catch { continue; }
            bool up = n.OperationalStatus == OperationalStatus.Up;
            var ua = props.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork
                                                             && !u.Address.ToString().StartsWith("169.254."));
            string kind = KindOf(n);
            if (kind == "Other" || kind == "Virtual") continue;
            var gw = props.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && IpUtil.ToU(a) != 0);
            bool dhcp = false;
            int index = -1;
            try { var v4 = props.GetIPv4Properties(); if (v4 != null) { dhcp = v4.IsDhcpEnabled; index = v4.Index; } } catch { }
            byte[] mac = new byte[6];
            try { var b = n.GetPhysicalAddress().GetAddressBytes(); if (b.Length >= 6) mac = b; } catch { }
            list.Add(new IfaceItem
            {
                Name = n.Name, Description = desc, Kind = kind, Up = up, UsesDhcp = dhcp, Gateway = gw, Index = index, Mac = mac,
                Ip = (up && ua != null) ? ua.Address : null, Mask = (up && ua != null) ? ua.IPv4Mask : null
            });
        }
        return list;
    }

    static string Signature(List<IfaceItem> list)
    {
        return string.Join("|", list.Select(i => i.Name + "," + i.Up + "," + i.Ip + "," + i.Mask + "," + i.Gateway + "," + i.UsesDhcp));
    }

    void LoadInterfaces()
    {
        var list = ScanInterfaces();
        adapterSignature = Signature(list);
        var current = cboIface.SelectedItem as IfaceItem;
        string want = current != null ? current.Name : savedIface;
        if (want.Length == 0) { var first = list.FirstOrDefault(i => i.Ip != null); if (first != null) want = first.Name; }

        loadingIfaces = true;
        cboIface.Items.Clear();
        foreach (var it in list) cboIface.Items.Add(it);
        int idx = -1;
        for (int i = 0; i < cboIface.Items.Count; i++) if (((IfaceItem)cboIface.Items[i]).Name == want) idx = i;
        if (idx < 0 && cboIface.Items.Count > 0) idx = 0;
        cboIface.SelectedIndex = idx;
        loadingIfaces = false;

        if (cboIface.Items.Count == 0) { lblCardInfo.Text = "No network cards found."; return; }
        bool sameCard = current != null && cboIface.SelectedItem != null && ((IfaceItem)cboIface.SelectedItem).Name == current.Name;
        OnIfaceChanged(!sameCard);
    }

    void OnIfaceChanged(bool fillCardBoxes)
    {
        var it = cboIface.SelectedItem as IfaceItem;
        if (it == null) return;

        string addr = it.Ip != null ? it.Ip + " / " + it.Mask + (it.Gateway != null ? "    gateway " + it.Gateway : "")
                                    : (it.Up ? "no IPv4 address" : "not connected (no cable / not joined to a network)");
        lblCardInfo.Text = it.Description + "   (" + it.Kind + ")\n" +
                           "Current address:  " + addr + "\n" +
                           "Address mode:  " + (it.UsesDhcp ? "automatic (gets its address from another DHCP server)" : "fixed (manual)");

        if (fillCardBoxes)
        {
            fCardIp.Text = it.Ip != null ? it.Ip.ToString() : "";
            fCardMask.Text = it.Mask != null ? it.Mask.ToString() : "255.255.255.0";
            fCardGw.Text = (it.Gateway != null && !it.UsesDhcp) ? it.Gateway.ToString() : "";
        }

        if (server.Running) return;
        fServerIp.Text = it.Ip != null ? it.Ip.ToString() : "(set a fixed IP on the card first)";
        SuggestPool(false);
    }

    void SuggestPool(bool force)
    {
        var it = cboIface.SelectedItem as IfaceItem;
        if (it == null || it.Ip == null)
        {
            if (force) MessageBox.Show(this, "This card has no IPv4 address yet. Set a fixed IP on it first (Network card page).", "MyDHCP");
            return;
        }
        var mask = it.Mask ?? IPAddress.Parse("255.255.255.0");
        uint m = IpUtil.ToU(mask), net = IpUtil.ToU(it.Ip) & m;
        var ps = IpUtil.ParseV4(fPoolStart.Text);
        var pe = IpUtil.ParseV4(fPoolEnd.Text);
        var curMask = IpUtil.ParseV4(fMask.Text);
        bool fits = ps != null && pe != null && curMask != null && curMask.Equals(mask)
                    && (IpUtil.ToU(ps) & m) == net && (IpUtil.ToU(pe) & m) == net;
        if (fits && !force) return;

        uint size = ~m;
        uint start = net + (size >= 254 ? 100u : Math.Max(1u, size / 3));
        uint end = net + Math.Min(200u, size - 1);
        if (end < start) end = start;
        fPoolStart.Text = IpUtil.FromU(start).ToString();
        fPoolEnd.Text = IpUtil.FromU(end).ToString();
        fMask.Text = mask.ToString();
    }

    // ------------------------------------------------------------ tick

    void OnTick()
    {
        RefreshLeases();
        var pool = ComputePool();
        UpdateOverview(pool);
        if (currentPage == "poolview") RefreshPool(pool);

        var list = ScanInterfaces();
        string sig = Signature(list);
        if (sig == adapterSignature) return;

        var before = cboIface.Items.Cast<IfaceItem>().Select(i => i.Name).ToList();
        foreach (var it in list.Where(i => !before.Contains(i.Name))) AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  New network card found: " + it.Name + " [" + it.Kind + "] " + it.Description);
        foreach (var n in before.Where(b => !list.Any(i => i.Name == b))) AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  Network card removed: " + n);

        if (server.Running && runningOn != null)
        {
            var now = list.FirstOrDefault(i => i.Name == runningOn.Name);
            if (now == null || now.Ip == null || !now.Ip.Equals(runningOn.Ip))
            {
                string name = runningOn.Name;
                LoadInterfaces();
                StopServer("Stopped: " + name + (now == null ? " was removed" : " lost or changed its IP"));
                return;
            }
        }
        LoadInterfaces();
    }

    void UpdateOverview(PoolInfo pool)
    {
        var it = cboIface.SelectedItem as IfaceItem;
        if (server.Running)
        {
            var up = DateTime.Now - runningSince;
            tStatus.Set("Running", "for " + (up.TotalHours >= 1 ? (int)up.TotalHours + "h " + up.Minutes + "m" : up.Minutes + "m " + up.Seconds + "s"), Theme.Good);
            tCard.Set(runningOn.Name, runningOn.Ip + "  ·  " + runningOn.Kind, Color.Empty);
        }
        else
        {
            tStatus.Set("Stopped", "Press Start server to begin", Theme.SubText);
            tCard.Set(it != null ? it.Name : "-", it != null ? (it.Ip != null ? it.Ip + "  ·  " + it.Kind : "no IPv4 address") : "", Color.Empty);
        }
        tDevices.Set(pool.Leased.ToString(), pool.Offered > 0 ? pool.Offered + " waiting to accept an offer" : "with an active lease", pool.Leased > 0 ? Theme.Good : Color.Empty);
        tFree.Set(pool.Valid ? pool.Free.ToString() : "-", pool.Valid ? "of " + ((ulong)pool.End - pool.Start + 1) + " in the pool" : "pool not set", Color.Empty);
        ovBar.Set(pool.Leased, pool.Offered, pool.Reserved, pool.Free, pool.Other);
    }

    // ------------------------------------------------------------ set the card's own address (netsh, elevated)

    static bool IsAdmin()
    {
        try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
        catch { return false; }
    }

    bool RunNetsh(string args, out string error)
    {
        error = null;
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), args) { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        bool admin = IsAdmin();
        if (admin) { psi.UseShellExecute = false; psi.RedirectStandardOutput = true; }
        else { psi.UseShellExecute = true; psi.Verb = "runas"; }   // shows the Windows UAC prompt
        try
        {
            using (var p = Process.Start(psi))
            {
                string output = admin ? p.StandardOutput.ReadToEnd() : "";
                p.WaitForExit();
                if (p.ExitCode != 0) { error = output.Trim().Length > 0 ? output.Trim() : "netsh failed (exit code " + p.ExitCode + ")."; return false; }
            }
            return true;
        }
        catch (Win32Exception) { error = "Cancelled. Changing a card's address needs administrator permission."; return false; }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    void ApplyCardStatic()
    {
        var it = cboIface.SelectedItem as IfaceItem;
        if (it == null) return;
        var ip = IpUtil.ParseV4(fCardIp.Text);
        var mask = IpUtil.ParseV4(fCardMask.Text);
        IPAddress gw = null;
        if (ip == null) { MessageBox.Show(this, "Card IP address is not valid.", "MyDHCP"); return; }
        if (mask == null || !IpUtil.IsValidMask(mask)) { MessageBox.Show(this, "Card subnet mask is not valid (example: 255.255.255.0).", "MyDHCP"); return; }
        if (fCardGw.Text.Trim().Length > 0)
        {
            gw = IpUtil.ParseV4(fCardGw.Text);
            if (gw == null) { MessageBox.Show(this, "Card gateway is not a valid IPv4 address (or leave it empty).", "MyDHCP"); return; }
            if ((IpUtil.ToU(gw) & IpUtil.ToU(mask)) != (IpUtil.ToU(ip) & IpUtil.ToU(mask)))
            { MessageBox.Show(this, "Card gateway must be in the same network as the card IP.", "MyDHCP"); return; }
        }
        uint m = IpUtil.ToU(mask), host = IpUtil.ToU(ip) & ~m;
        if (host == 0 || host == ~m) { MessageBox.Show(this, ip + " is the network or broadcast address of that subnet. Pick another IP.", "MyDHCP"); return; }

        string msg = "Set \"" + it.Name + "\" to a fixed address?\n\nIP: " + ip + "\nMask: " + mask + "\nGateway: " + (gw != null ? gw.ToString() : "(none)");
        if (it.UsesDhcp && it.Ip != null)
            msg += "\n\nThis card currently gets its address automatically and is connected to a network (" + it.Ip + "). " +
                   "After this change it may lose internet/network access on that network until you set it back to automatic.";
        if (MessageBox.Show(this, msg, "Change card address", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        string args = "interface ipv4 set address name=\"" + it.Name + "\" source=static address=" + ip + " mask=" + mask +
                      " gateway=" + (gw != null ? gw.ToString() : "none");
        string error;
        if (!RunNetsh(args, out error)) { MessageBox.Show(this, "Could not change the address:\n" + error, "MyDHCP", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
        Toast(it.Name + " set to " + ip + " / " + mask + (gw != null ? " gw " + gw : ""));
        fPoolStart.Text = "";
        LoadInterfaces();
    }

    void ApplyCardDhcp()
    {
        var it = cboIface.SelectedItem as IfaceItem;
        if (it == null) return;
        if (MessageBox.Show(this, "Set \"" + it.Name + "\" back to automatic (get its address from another DHCP server)?", "Change card address",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        string error;
        if (!RunNetsh("interface ipv4 set address name=\"" + it.Name + "\" source=dhcp", out error))
        { MessageBox.Show(this, "Could not change the address:\n" + error, "MyDHCP", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
        Toast(it.Name + " set back to automatic");
        LoadInterfaces();
    }

    // ------------------------------------------------------------ start / stop

    ServerSettings ReadSettings(out string error)
    {
        error = null;
        var it = cboIface.SelectedItem as IfaceItem;
        if (it == null) { error = "Choose a network card."; return null; }
        if (it.Ip == null)
        {
            error = "\"" + it.Name + "\" has no IPv4 address" + (it.Up ? "" : " (it is not connected)") + ".\n\n" +
                    "Give it a fixed IP on the Network card page, then start the server.";
            return null;
        }
        if (it.Index <= 0) { error = "Could not read the Windows interface number of \"" + it.Name + "\". Click Refresh and try again."; return null; }
        var st = new ServerSettings { ServerIp = it.Ip, InterfaceIndex = it.Index, InterfaceName = it.Name };
        st.Mask = IpUtil.ParseV4(fMask.Text);
        if (st.Mask == null || !IpUtil.IsValidMask(st.Mask)) { error = "Subnet mask is not valid (example: 255.255.255.0)."; return null; }
        var ps = IpUtil.ParseV4(fPoolStart.Text);
        var pe = IpUtil.ParseV4(fPoolEnd.Text);
        if (ps == null) { error = "Pool start is not a valid IPv4 address."; return null; }
        if (pe == null) { error = "Pool end is not a valid IPv4 address."; return null; }
        uint m = IpUtil.ToU(st.Mask), net = IpUtil.ToU(st.ServerIp) & m;
        if ((IpUtil.ToU(ps) & m) != net || (IpUtil.ToU(pe) & m) != net)
        {
            error = "The pool must be in the same network as the card " + st.ServerIp + " / " + st.Mask + ".\n\n" +
                    "Either change the pool (or click Suggest pool), or set the card's IP to match your pool on the Network card page.";
            return null;
        }
        st.PoolStart = IpUtil.ToU(ps); st.PoolEnd = IpUtil.ToU(pe);
        if (st.PoolStart > st.PoolEnd) { error = "Pool start must be lower than pool end."; return null; }

        if (!OptionalIp(fGateway, "Gateway", out st.Gateway, out error)) return null;
        if (!OptionalIp(fDns1, "DNS server 1", out st.Dns1, out error)) return null;
        if (!OptionalIp(fDns2, "DNS server 2", out st.Dns2, out error)) return null;
        st.Domain = fDomain.Text.Trim();
        if (st.Domain.Length > 253 || st.Domain.Any(c => c <= 32 || c > 126)) { error = "Domain name is not valid (example: office.local)."; return null; }
        int minutes;
        if (!int.TryParse(fLease.Text.Trim(), out minutes) || minutes < 1 || minutes > 525600) { error = "Lease time must be a whole number of minutes (1 - 525600)."; return null; }
        st.LeaseSeconds = minutes * 60;
        st.PingCheck = chkPing.Checked;
        st.LeaseFile = Path.Combine(Application.StartupPath, "MyDHCP.leases");

        foreach (DataGridViewRow r in gRes.Rows)
        {
            if (r.IsNewRow) continue;
            string macText = Convert.ToString(r.Cells[0].Value), ipText = Convert.ToString(r.Cells[1].Value), name = Convert.ToString(r.Cells[2].Value);
            if (macText.Trim().Length == 0 && ipText.Trim().Length == 0) continue;
            string mac = IpUtil.NormalizeMac(macText);
            if (mac == null) { error = "Reservation row " + (r.Index + 1) + ": MAC address \"" + macText + "\" is not valid."; return null; }
            var ip = IpUtil.ParseV4(ipText);
            if (ip == null || (IpUtil.ToU(ip) & m) != net) { error = "Reservation row " + (r.Index + 1) + ": IP must be a valid address in " + IpUtil.FromU(net) + " / " + st.Mask + "."; return null; }
            if (ip.Equals(st.ServerIp)) { error = "Reservation row " + (r.Index + 1) + ": that IP belongs to this PC."; return null; }
            if (st.Reserved.ContainsKey(mac)) { error = "MAC " + mac + " is reserved twice."; return null; }
            if (st.Reserved.Values.Any(v => v.Equals(ip))) { error = "IP " + ip + " is reserved twice."; return null; }
            st.Reserved[mac] = ip;
            st.ReservedNames[mac] = name ?? "";
            r.Cells[0].Value = mac;
        }
        return st;
    }

    static bool OptionalIp(Field f, string what, out IPAddress ip, out string error)
    {
        error = null; ip = null;
        if (f.Text.Trim().Length == 0) return true;
        ip = IpUtil.ParseV4(f.Text);
        if (ip == null) { error = what + " is not a valid IPv4 address."; return false; }
        return true;
    }

    void StartServer()
    {
        string error;
        var st = ReadSettings(out error);
        if (st == null) { MessageBox.Show(this, error, "Check your settings", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        var it = (IfaceItem)cboIface.SelectedItem;

        if (st.Gateway != null && (IpUtil.ToU(st.Gateway) & IpUtil.ToU(st.Mask)) != (IpUtil.ToU(st.ServerIp) & IpUtil.ToU(st.Mask)))
        {
            if (MessageBox.Show(this, "The gateway for clients (" + st.Gateway + ") is outside the pool's network. Most devices can't use a gateway outside their own subnet.\n\nStart anyway?",
                                "Gateway check", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }

        // Look for another DHCP server on this card first (runs in the background for 3 seconds).
        RunProbe(it, result => ContinueStart(st, it, result));
    }

    void RunProbe(IfaceItem it, Action<DhcpProbe.Result> done)
    {
        if (probing) return;
        probing = true;
        btnStartStop.Enabled = false; btnProbe.Enabled = false;
        pill.Set(false, "Checking for other DHCP servers...");
        AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  Checking for other DHCP servers on " + it.Name + "...");
        var t = new System.Threading.Thread(() =>
        {
            var r = DhcpProbe.Run(it.Ip, it.Index, it.Mac, 3000);
            if (IsDisposed || !IsHandleCreated) return;   // the window was closed during the check
            BeginInvoke(new Action(() =>
            {
                probing = false;
                btnStartStop.Enabled = true; btnProbe.Enabled = !server.Running;
                if (!r.Ran) AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  Could not check for other DHCP servers: " + r.Error);
                else if (r.Servers.Count == 0) AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  No other DHCP server answered on " + it.Name + ".");
                else AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  Other DHCP server(s) found on " + it.Name + ": " + string.Join(", ", r.Servers));
                if (!server.Running) pill.Set(false, "Stopped");
                done(r);
            }));
        }) { IsBackground = true };
        t.Start();
    }

    void ManualProbe()
    {
        var it = cboIface.SelectedItem as IfaceItem;
        if (it == null || it.Ip == null) { MessageBox.Show(this, "This card has no IPv4 address yet, so it can't be checked. Set a fixed IP on it first.", "MyDHCP"); return; }
        RunProbe(it, r =>
        {
            if (!r.Ran)
                MessageBox.Show(this, "The check could not run on " + it.Name + ":\n" + r.Error + "\n\n(This can happen if Windows is using the DHCP client port. It doesn't mean there's no other server.)",
                                "Check for other DHCP servers", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else if (r.Servers.Count == 0)
                MessageBox.Show(this, "No other DHCP server answered on " + it.Name + " within 3 seconds.\n\nThis network looks safe to serve.",
                                "Check for other DHCP servers", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                MessageBox.Show(this, "Found another DHCP server on " + it.Name + ":\n\n  " + string.Join("\n  ", r.Servers) +
                                "\n\nDon't start MyDHCP on this card while that server is running, or devices may get wrong addresses.",
                                "Check for other DHCP servers", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        });
    }

    void ContinueStart(ServerSettings st, IfaceItem it, DhcpProbe.Result probe)
    {
        string msg;
        MessageBoxIcon icon;
        MessageBoxDefaultButton def;
        if (probe.Ran && probe.Servers.Count > 0)
        {
            msg = "ANOTHER DHCP SERVER IS ALREADY ANSWERING on \"" + it.Name + "\":\n\n  " + string.Join("\n  ", probe.Servers) +
                  "\n\nStarting a second one here can give devices wrong addresses and knock them offline. It's best not to start.\n\nStart anyway?";
            icon = MessageBoxIcon.Warning; def = MessageBoxDefaultButton.Button2;
        }
        else if (probe.Ran)
        {
            msg = "No other DHCP server answered on \"" + it.Name + "\" (checked for 3 seconds).\n\nStart the DHCP server on " + it.Name + " (" + it.Ip + ")?";
            icon = MessageBoxIcon.Information; def = MessageBoxDefaultButton.Button1;
        }
        else
        {
            msg = "Couldn't check for other DHCP servers (" + probe.Error + ").\n\n" +
                  "Only run MyDHCP on a network with no other DHCP server, such as a direct cable to a device or an isolated switch." +
                  (it.UsesDhcp ? "\n\nNote: this card gets its own address automatically, which usually means a DHCP server is already on this network." : "") +
                  "\n\nStart the DHCP server on " + it.Name + " (" + it.Ip + ")?";
            icon = MessageBoxIcon.Warning; def = MessageBoxDefaultButton.Button2;
        }
        if (MessageBox.Show(this, msg, "Start DHCP server?", MessageBoxButtons.YesNo, icon, def) != DialogResult.Yes) return;

        SaveConfig();
        try { server.Start(st); }
        catch (SocketException ex)
        {
            string why = ex.SocketErrorCode == SocketError.AddressAlreadyInUse || ex.SocketErrorCode == SocketError.AccessDenied
                ? "Port 67 is already in use. Another DHCP server may be running on this PC (for example Internet Connection Sharing or a VM tool)."
                : ex.Message;
            MessageBox.Show(this, "Could not start: " + why, "MyDHCP", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        runningOn = it;
        runningSince = DateTime.Now;
        SetRunningUi(true, "Running on " + it.Name);
    }

    void StopServer(string why)
    {
        server.Stop();
        runningOn = null;
        SetRunningUi(false, why);
        if (why != "Stopped") AppendLog(DateTime.Now.ToString("HH:mm:ss") + "  " + why);
    }

    void SetRunningUi(bool running, string status)
    {
        cardChoose.Enabled = cardAddr.Enabled = cardPool.Enabled = cardOpts.Enabled = !running;
        gRes.ReadOnly = running;
        gRes.AllowUserToAddRows = !running;
        btnResRemove.Enabled = !running;
        btnProbe.Enabled = !running && !probing;
        btnStartStop.Refresh(running ? BtnKind.Danger : BtnKind.Primary, running ? "Stop server" : "Start server", running ? "" : "");
        pill.Set(running, status);
        Text = running ? "MyDHCP - running on " + runningOn.Name : "MyDHCP";
    }

    // ------------------------------------------------------------ devices

    void RefreshLeases()
    {
        var rows = new List<string[]>();
        var colors = new List<Color>();
        foreach (var l in server.Snapshot())
        {
            string status = l.Declined ? "Blocked (in use)" : l.OfferOnly ? "Offered" : "Leased";
            var left = l.Expires - DateTime.Now;
            string exp = l.Expires.ToString("MMM d, HH:mm:ss") + "   (" + (left.TotalHours >= 1 ? (int)left.TotalHours + "h " + left.Minutes + "m" : left.Minutes + "m " + left.Seconds + "s") + " left)";
            rows.Add(new[] { l.Ip.ToString(), l.Mac, l.Host, status, exp });
            colors.Add(l.Declined ? Theme.Bad : l.OfferOnly ? Theme.Warn : Theme.Good);
        }
        SyncGrid(gDevices, rows, colors, 3);
    }

    void ReserveSelected()
    {
        if (gDevices.CurrentRow == null) { MessageBox.Show(this, "Select a device in the list first.", "MyDHCP"); return; }
        string ipText = Convert.ToString(gDevices.CurrentRow.Cells[0].Value);
        string mac = IpUtil.NormalizeMac(Convert.ToString(gDevices.CurrentRow.Cells[1].Value));
        string name = Convert.ToString(gDevices.CurrentRow.Cells[2].Value);
        var ip = IpUtil.ParseV4(ipText);
        if (mac == null || ip == null) return;
        foreach (DataGridViewRow r in gRes.Rows)
        {
            if (r.IsNewRow) continue;
            if (IpUtil.NormalizeMac(Convert.ToString(r.Cells[0].Value)) == mac) { MessageBox.Show(this, mac + " already has a reservation.", "MyDHCP"); return; }
        }
        gRes.Rows.Add(mac, ip.ToString(), name);
        if (server.Running && server.Settings != null)
            lock (server.Lock) { server.Settings.Reserved[mac] = ip; server.Settings.ReservedNames[mac] = name; }
        SaveConfig();
        Toast("Reserved " + ip + " for " + mac + (name.Length > 0 ? " (" + name + ")" : ""));
    }

    // ------------------------------------------------------------ DORA

    void OnStage(string mac, uint xid, string host, string stage, IPAddress ip)
    {
        string key = mac + "/" + xid.ToString("X8");
        string t = DateTime.Now.ToString("HH:mm:ss.fff");
        string ipText = ip != null ? ip.ToString() : "";
        DataGridViewRow row;
        bool have = doraRows.TryGetValue(key, out row) && row.DataGridView != null;
        bool inProgress = have && (Convert.ToString(row.Cells[7].Value) == "Waiting..." || Convert.ToString(row.Cells[7].Value) == "Renewing...");
        bool startsNew = stage == "DISCOVER" || stage == "RENEW" || stage == "DECLINE" || stage == "RELEASE" || stage == "INFORM";
        if (!have || (startsNew && !inProgress))
        {
            gDora.Rows.Insert(0, t, mac, host, "", "", "", "", "");
            row = gDora.Rows[0];
            doraRows[key] = row;
            while (gDora.Rows.Count > 500)
            {
                var old = gDora.Rows[gDora.Rows.Count - 1];
                foreach (var k in doraRows.Where(kv => kv.Value == old).Select(kv => kv.Key).ToList()) doraRows.Remove(k);
                gDora.Rows.Remove(old);
            }
            gDora.ClearSelection();
        }
        if (host.Length > 0) row.Cells[2].Value = host;
        switch (stage)
        {
            case "DISCOVER": Stage(row, 3, "✔ " + t.Substring(0, 8), Theme.Good); Result(row, "Waiting...", Theme.Warn); break;
            case "OFFER": Stage(row, 4, "✔ " + ipText, Theme.Good); Result(row, "Waiting...", Theme.Warn); break;
            case "REQUEST": Stage(row, 5, "✔ " + ipText, Theme.Good); Result(row, "Waiting...", Theme.Warn); break;
            case "RENEW":
                Stage(row, 3, "—", Theme.SubText); Stage(row, 4, "—", Theme.SubText);
                Stage(row, 5, "✔ " + ipText, Theme.Good); Result(row, "Renewing...", Theme.Warn); break;
            case "ACK":
                Stage(row, 6, "✔ " + ipText, Theme.Good);
                Result(row, Convert.ToString(row.Cells[3].Value) == "—" ? "✔ Renewed " + ipText : "✔ Got IP " + ipText, Theme.Good); break;
            case "NAK": Stage(row, 6, "✖ NAK", Theme.Bad); Result(row, "✖ Refused " + ipText, Theme.Bad); break;
            case "POOLFULL": Result(row, "✖ No free address", Theme.Bad); break;
            case "INUSE": Stage(row, 4, "✖ " + ipText + " in use, trying next", Theme.Warn); break;
            case "NOTOURS": Result(row, "Not leased by this server " + ipText, Theme.SubText); break;
            case "OTHERSERVER": Stage(row, 5, "→ other server", Theme.Bad); Result(row, "Chose another DHCP server " + ipText, Theme.Bad); break;
            case "DECLINE": Result(row, "✖ Declined " + ipText + " (in use)", Theme.Bad); break;
            case "RELEASE": for (int i = 3; i <= 6; i++) Stage(row, i, "—", Theme.SubText); Result(row, "Released " + ipText, Theme.SubText); break;
            case "INFORM": for (int i = 3; i <= 5; i++) Stage(row, i, "—", Theme.SubText); Stage(row, 6, "✔ options", Theme.Good); Result(row, "Asked for options only", Theme.SubText); break;
        }
    }

    static void Stage(DataGridViewRow row, int col, string text, Color c)
    {
        row.Cells[col].Value = text;
        row.Cells[col].Style.ForeColor = c;
        row.Cells[col].Style.SelectionForeColor = c;
    }

    static void Result(DataGridViewRow row, string text, Color c) { Stage(row, 7, text, c); }

    // ------------------------------------------------------------ address pool

    PoolInfo ComputePool()
    {
        var info = new PoolInfo();
        ServerSettings st = server.Running ? server.Settings : null;
        IPAddress mask, serverIp, gw;
        var reserved = new Dictionary<string, IPAddress>();
        var resNames = new Dictionary<string, string>();
        if (st != null)
        {
            mask = st.Mask; serverIp = st.ServerIp; gw = st.Gateway; info.Start = st.PoolStart; info.End = st.PoolEnd;
            lock (server.Lock) { reserved = new Dictionary<string, IPAddress>(st.Reserved); resNames = new Dictionary<string, string>(st.ReservedNames); }
        }
        else
        {
            var ps = IpUtil.ParseV4(fPoolStart.Text); var pe = IpUtil.ParseV4(fPoolEnd.Text);
            mask = IpUtil.ParseV4(fMask.Text); serverIp = IpUtil.ParseV4(fServerIp.Text); gw = IpUtil.ParseV4(fGateway.Text);
            if (ps == null || pe == null || mask == null || IpUtil.ToU(ps) > IpUtil.ToU(pe)) { info.Message = "Enter a valid pool start and end on the Pool & options page."; return info; }
            info.Start = IpUtil.ToU(ps); info.End = IpUtil.ToU(pe);
            foreach (DataGridViewRow r in gRes.Rows)
            {
                if (r.IsNewRow) continue;
                var mac = IpUtil.NormalizeMac(Convert.ToString(r.Cells[0].Value));
                var rip = IpUtil.ParseV4(Convert.ToString(r.Cells[1].Value));
                if (mac != null && rip != null && !reserved.ContainsKey(mac)) { reserved[mac] = rip; resNames[mac] = Convert.ToString(r.Cells[2].Value); }
            }
        }
        info.Valid = true;

        var byIp = new Dictionary<uint, Lease>();
        foreach (var l in server.Snapshot()) byIp[IpUtil.ToU(l.Ip)] = l;
        var resByIp = new Dictionary<uint, string>();
        foreach (var r in reserved) resByIp[IpUtil.ToU(r.Value)] = r.Key;

        var ips = new SortedSet<uint>();
        const int maxRows = 2048;
        for (uint u = info.Start; u <= info.End && u >= info.Start; u++)
        {
            if (ips.Count >= maxRows) { info.Truncated = true; break; }
            ips.Add(u);
        }
        foreach (var u in resByIp.Keys) ips.Add(u);

        uint m = IpUtil.ToU(mask);
        foreach (var u in ips)
        {
            var ip = IpUtil.FromU(u);
            Lease l; string resMac;
            byIp.TryGetValue(u, out l);
            bool isRes = resByIp.TryGetValue(u, out resMac);
            string status, mac = "", name = "", exp = "";
            Color c;
            if (serverIp != null && ip.Equals(serverIp)) { status = "This PC (server)"; c = Theme.Info; info.Other++; }
            else if (gw != null && ip.Equals(gw)) { status = "Gateway"; c = Theme.Info; info.Other++; }
            else if ((u & ~m) == 0 || (u & ~m) == ~m) { status = "Network / broadcast"; c = Theme.SubText; info.Other++; }
            else if (l != null && l.Declined) { status = "Blocked (in use)"; c = Theme.Bad; info.Other++; }
            else if (l != null)
            {
                status = (l.OfferOnly ? "Offered" : "Leased") + (isRes ? " (reserved)" : "");
                mac = l.Mac; name = l.Host; exp = l.Expires.ToString("MMM d, HH:mm:ss");
                c = l.OfferOnly ? Theme.Warn : Theme.Good;
                if (l.OfferOnly) info.Offered++; else info.Leased++;
            }
            else if (isRes)
            {
                status = "Reserved"; mac = resMac; string rn; name = resNames.TryGetValue(resMac, out rn) ? rn : "";
                c = Theme.Purple; info.Reserved++;
            }
            else { status = "Free"; c = Theme.SubText; info.Free++; }
            info.Rows.Add(new[] { ip.ToString(), status, mac, name, exp });
            info.Colors.Add(c);
        }
        return info;
    }

    void RefreshPool(PoolInfo pool)
    {
        if (!pool.Valid) { lblPoolSummary.Text = pool.Message; gPool.Rows.Clear(); poolBar.Set(0, 0, 0, 0, 0); return; }
        lblPoolSummary.Text = (server.Running ? "Live   " : "Preview (server stopped)   ") + IpUtil.FromU(pool.Start) + "  –  " + IpUtil.FromU(pool.End) +
                              "   ·   " + ((ulong)pool.End - pool.Start + 1) + " addresses" + (pool.Truncated ? "   (showing the first 2048)" : "");
        poolBar.Set(pool.Leased, pool.Offered, pool.Reserved, pool.Free, pool.Other);
        SyncGrid(gPool, pool.Rows, pool.Colors, 1);
    }

    // Updates a grid in place so scrolling and selection don't jump every second.
    static void SyncGrid(DataGridView g, List<string[]> rows, List<Color> colors, int colorCol)
    {
        if (g.Rows.Count != rows.Count)
        {
            g.Rows.Clear();
            foreach (var r in rows) g.Rows.Add(r.Cast<object>().ToArray());
            g.ClearSelection();
        }
        for (int i = 0; i < rows.Count; i++)
        {
            var gr = g.Rows[i];
            for (int j = 0; j < rows[i].Length; j++) if (!Equals(gr.Cells[j].Value, rows[i][j])) gr.Cells[j].Value = rows[i][j];
            var cell = gr.Cells[colorCol];
            if (cell.Style.ForeColor != colors[i]) { cell.Style.ForeColor = colors[i]; cell.Style.SelectionForeColor = colors[i]; }
        }
    }

    // ------------------------------------------------------------ config file (key=value, next to the exe)

    bool SaveConfig()
    {
        try
        {
            var sb = new StringBuilder();
            var it = cboIface.SelectedItem as IfaceItem;
            sb.AppendLine("interface=" + (it != null ? it.Name : ""));
            sb.AppendLine("poolstart=" + fPoolStart.Text.Trim());
            sb.AppendLine("poolend=" + fPoolEnd.Text.Trim());
            sb.AppendLine("mask=" + fMask.Text.Trim());
            sb.AppendLine("gateway=" + fGateway.Text.Trim());
            sb.AppendLine("dns1=" + fDns1.Text.Trim());
            sb.AppendLine("dns2=" + fDns2.Text.Trim());
            sb.AppendLine("domain=" + fDomain.Text.Trim());
            sb.AppendLine("leaseminutes=" + fLease.Text.Trim());
            sb.AppendLine("pingcheck=" + (chkPing.Checked ? "1" : "0"));
            foreach (DataGridViewRow r in gRes.Rows)
            {
                if (r.IsNewRow) continue;
                string mac = Convert.ToString(r.Cells[0].Value).Trim(), ip = Convert.ToString(r.Cells[1].Value).Trim(), name = Convert.ToString(r.Cells[2].Value).Replace("|", " ").Trim();
                if (mac.Length + ip.Length == 0) continue;
                sb.AppendLine("reserve=" + mac + "|" + ip + "|" + name);
            }
            File.WriteAllText(configPath, sb.ToString());
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not save settings: " + ex.Message, "MyDHCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    void LoadConfig()
    {
        fDns1.Text = "1.1.1.1";
        fDns2.Text = "8.8.8.8";
        fLease.Text = "1440";
        if (!File.Exists(configPath)) return;
        try
        {
            foreach (var line in File.ReadAllLines(configPath))
            {
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1);
                switch (k)
                {
                    case "interface": savedIface = v; break;
                    case "poolstart": fPoolStart.Text = v; break;
                    case "poolend": fPoolEnd.Text = v; break;
                    case "mask": fMask.Text = v; break;
                    case "gateway": fGateway.Text = v; break;
                    case "dns1": fDns1.Text = v; break;
                    case "dns2": fDns2.Text = v; break;
                    case "domain": fDomain.Text = v; break;
                    case "leaseminutes": fLease.Text = v; break;
                    case "pingcheck": chkPing.Checked = v.Trim() != "0"; break;
                    case "reserve":
                        var p = v.Split('|');
                        gRes.Rows.Add(p.Length > 0 ? p[0] : "", p.Length > 1 ? p[1] : "", p.Length > 2 ? p[2] : "");
                        break;
                }
            }
        }
        catch { }
    }

    [STAThread]
    static void Main(string[] args)
    {
        // Optional: MyDHCP.exe --dark / --light to override the Windows setting.
        string forced = args.Select(a => a.TrimStart('-', '/').ToLowerInvariant()).FirstOrDefault(a => a == "dark" || a == "light");
        // Tell Windows we draw at the real display scale, so text isn't stretched and blurry.
        try { SetProcessDPIAware(); } catch { }
        try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.S = g.DpiX / 96f; } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Theme.Init(forced);
        var form = new MainForm();
        // Optional: --page card | pool | devices | poolview | dora | reservations | log
        int pi = Array.FindIndex(args, a => a.TrimStart('-', '/').ToLowerInvariant() == "page");
        if (pi >= 0 && pi + 1 < args.Length) form.OpenPage(args[pi + 1].ToLowerInvariant());
        Application.Run(form);
    }
}
