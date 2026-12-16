using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace RenombradorMasivo.App.UI;


internal enum ButtonVariant { Secondary, Primary, Success, Danger, Ghost, OnDark, Toggle }

/// <summary>
/// Botón en píldora del sistema de diseño:
/// sólido (fondo blanco, texto oscuro) para la acción principal, vidrio para el resto.
/// </summary>
internal sealed class ModernButton : Button
{
    private bool _hover, _pressed, _checked;

    public ModernButton(string text, string? glyph = null, ButtonVariant variant = ButtonVariant.Secondary)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Text = text;
        Glyph = glyph;
        Variant = variant;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = Theme.Button;
        Padding = new Padding(16, 9, 16, 9);
        Margin = new Padding(0, 0, 8, 0);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        UseVisualStyleBackColor = false;
        BackColor = Color.Transparent;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Glyph { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonVariant Variant { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set { _checked = value; Invalidate(); }
    }

    private Font? GlyphFont => Glyph == null ? null : Theme.IconFont(Font.SizeInPoints * 1.0f);

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(string.IsNullOrEmpty(Text) ? " " : Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        int width = string.IsNullOrEmpty(Text) ? 0 : text.Width;
        int height = text.Height;
        using var gf = GlyphFont;
        if (gf != null)
        {
            var g = TextRenderer.MeasureText(Glyph, gf, Size.Empty, TextFormatFlags.NoPadding);
            width += g.Width + (string.IsNullOrEmpty(Text) ? 0 : Theme.Scale(this, 8));
            height = Math.Max(height, g.Height);
        }
        int h = height + Padding.Vertical;
        int w = width + Padding.Horizontal;
        return new Size(Math.Max(w, h), h);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    private bool IsSolid => Variant is ButtonVariant.Primary or ButtonVariant.Success || (Variant == ButtonVariant.Toggle && _checked);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = rect.Height / 2f;
        Color fore;

        if (!Enabled)
        {
            Theme.PaintGlass(g, rect, radius, Theme.Glass, Theme.GlassBorder, highlight: false);
            fore = Theme.Neutral;
        }
        else if (IsSolid)
        {
            var fill = _pressed ? Color.FromArgb(0xD4, 0xD4, 0xD8) : _hover ? Theme.AccentHover : Color.White;
            using (var shadow = Theme.RoundRect(new RectangleF(rect.X, rect.Y + 2, rect.Width, rect.Height), radius))
            using (var sb = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                g.FillPath(sb, shadow);
            using (var path = Theme.RoundRect(rect, radius))
            using (var b = new SolidBrush(fill))
                g.FillPath(b, path);
            fore = Theme.Window;
        }
        else if (Variant == ButtonVariant.Ghost && !_hover)
        {
            fore = Theme.Muted;
        }
        else
        {
            var fill = _pressed ? Theme.GlassHover : _hover ? Theme.GlassHover : Theme.GlassStrong;
            Theme.PaintGlass(g, rect, radius, fill, Theme.GlassBorder);
            fore = Variant switch
            {
                ButtonVariant.Danger => Theme.Danger,
                ButtonVariant.Toggle => _hover ? Theme.Text : Theme.Muted,
                _ => Theme.Text,
            };
        }

        if (Focused && ShowFocusCues)
            using (var ring = Theme.RoundRect(new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), radius - 1))
            using (var p = new Pen(IsSolid ? Theme.Window : Theme.Text, 2f))
                g.DrawPath(p, ring);

        using var gf = GlyphFont;
        var textSize = string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        int gap = Theme.Scale(this, 8);
        Size glyphSize = gf != null ? TextRenderer.MeasureText(Glyph, gf, Size.Empty, TextFormatFlags.NoPadding) : Size.Empty;
        int contentWidth = textSize.Width + (gf != null ? glyphSize.Width + (textSize.Width > 0 ? gap : 0) : 0);
        int x = (Width - contentWidth) / 2;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine;
        if (gf != null)
        {
            TextRenderer.DrawText(g, Glyph, gf, new Rectangle(x, 1, glyphSize.Width, Height), fore, flags);
            x += glyphSize.Width + gap;
        }
        if (textSize.Width > 0)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, textSize.Width + 2, Height), fore, flags);
    }
}

/// <summary>Encabezado de paso: número en un círculo de vidrio + título + dato secundario.</summary>
internal sealed class StepHeader : Control
{
    private string _detail = "";

    public StepHeader(int number, string title)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Number = number;
        Text = title;
        Font = Theme.Section;
        Height = (int)(Font.Height * 1.75);
        Margin = new Padding(0, 0, 0, 6);
        TabStop = false;
    }

    public int Number { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Detail
    {
        get => _detail;
        set { _detail = value; Invalidate(); }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Height = (int)(Font.Height * 1.75);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int d = (int)(Font.Height * 1.2);
        int y = (Height - d) / 2;
        Theme.PaintGlass(g, new RectangleF(0.5f, y + 0.5f, d - 1, d - 1), d / 2f, Theme.GlassStrong, Theme.GlassBorder);
        TextRenderer.DrawText(g, Number.ToString(), Theme.Medium, new Rectangle(0, y, d, d), Theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        int x = d + Theme.Scale(this, 12);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        var titleSize = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height), Theme.Text, flags);
        if (_detail.Length > 0)
        {
            int dx = x + titleSize.Width + Theme.Scale(this, 12);
            TextRenderer.DrawText(g, _detail, Theme.Base, new Rectangle(dx, 1, Math.Max(0, Width - dx), Height), Theme.Muted, flags);
        }
    }
}

/// <summary>Indicador de resumen en píldora de vidrio: punto de color + etiqueta + valor.</summary>
internal sealed class StatChip : Control
{
    private string _value = "0";

    public StatChip(string label, Color color)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Label = label;
        DotColor = color;
        Font = Theme.Base;
        Margin = new Padding(0, 0, 6, 0);
        TabStop = false;
        UpdateSize();
    }

    public string Label { get; }
    public Color DotColor { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get => _value;
        set { _value = value; UpdateSize(); Invalidate(); }
    }

    private void UpdateSize()
    {
        var l = TextRenderer.MeasureText(Label, Font, Size.Empty, TextFormatFlags.NoPadding);
        var v = TextRenderer.MeasureText(_value, Theme.Medium, Size.Empty, TextFormatFlags.NoPadding);
        int pad = Theme.Scale(this, 12);
        Size = new Size(pad + Font.Height / 2 + Theme.Scale(this, 7) + l.Width + Theme.Scale(this, 6) + v.Width + pad, (int)(Font.Height * 1.8));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        Theme.PaintGlass(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Height / 2f, Theme.Glass, Theme.GlassBorder);
        int pad = Theme.Scale(this, 12);
        int dot = Font.Height / 2 - 1;
        using (var b = new SolidBrush(DotColor)) g.FillEllipse(b, pad, (Height - dot) / 2f, dot, dot);
        int x = pad + dot + Theme.Scale(this, 7);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        var l = TextRenderer.MeasureText(Label, Font, Size.Empty, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Label, Font, new Rectangle(x, 0, l.Width + 2, Height), Theme.Muted, flags);
        x += l.Width + Theme.Scale(this, 6);
        TextRenderer.DrawText(g, _value, Theme.Medium, new Rectangle(x, 0, Width - x, Height), Theme.Text, flags);
    }
}

internal enum BannerKind { Info, Warning, Error }

/// <summary>Aviso con ícono de línea sobre un tinte suave del color del estado.</summary>
internal sealed class Banner : Control
{
    private BannerKind _kind;

    public Banner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
        Padding = new Padding(14, 9, 14, 9);
        Margin = new Padding(0, 0, 0, 8);
        Font = Theme.Base;
        Visible = false;
        TabStop = false;
    }

    private Color Tone => _kind switch { BannerKind.Error => Theme.Danger, BannerKind.Warning => Theme.Warning, _ => Theme.Text };

    private string GlyphText => _kind switch { BannerKind.Error => Theme.Glyph.Error, BannerKind.Warning => Theme.Glyph.Warning, _ => Theme.Glyph.Info };

    private int TextLeft => Padding.Left + Theme.Scale(this, 26);

    public void ShowMessage(string text, BannerKind kind)
    {
        Text = text;
        _kind = kind;
        int outer = Dock == DockStyle.Fill ? (Parent?.ClientSize.Width ?? 600) - Margin.Horizontal : Width;
        int width = Math.Max(100, outer - TextLeft - Padding.Right);
        var size = TextRenderer.MeasureText(text, Font, new Size(width, 0), TextFormatFlags.WordBreak);
        Height = size.Height + Padding.Vertical;
        Visible = true;
        Invalidate();
    }

    public void HideMessage()
    {
        Visible = false;
        Text = "";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        var tone = Tone;
        var fill = _kind == BannerKind.Info ? Theme.Glass : Theme.Blend(tone, Theme.Surface, 0.1);
        var border = _kind == BannerKind.Info ? Theme.GlassBorder : Theme.Blend(tone, Theme.Surface, 0.28);
        Theme.PaintGlass(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.Scale(this, 14), fill, border, highlight: _kind == BannerKind.Info);
        using var gf = Theme.IconFont(Font.SizeInPoints);
        if (gf != null)
            TextRenderer.DrawText(g, GlyphText, gf, new Rectangle(Padding.Left, Padding.Top + 2, Theme.Scale(this, 22), Font.Height), tone,
                TextFormatFlags.NoPadding | TextFormatFlags.Left);
        var textColor = _kind == BannerKind.Info ? Theme.Muted : Theme.Blend(tone, Color.White, 0.55);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(TextLeft, Padding.Top, Width - TextLeft - Padding.Right, Height - Padding.Vertical),
            textColor, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
    }
}

/// <summary>Tarjeta: superficie #17171a, radio grande y borde de 1 px apenas visible.</summary>
internal sealed class Card : Panel
{
    public Card()
    {
        BackColor = Theme.Surface;
        Padding = new Padding(16, 12, 16, 14);
        Margin = new Padding(0);
        Dock = DockStyle.Fill;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Window);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.Scale(this, Theme.CardRadius));
        using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
        using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
    }
}

/// <summary>
/// Tabla con fondo redondeado. Píldora de vidrio con anillo de brillo diagonal (barra superior,
/// como la navegación del portafolio) o tarjeta (#17171a, radio grande, borde apenas visible).
/// Hereda de TableLayoutPanel para ajustarse sola a su contenido.
/// </summary>
internal sealed class RoundedTable : TableLayoutPanel
{
    public RoundedTable(bool glassPill)
    {
        GlassPill = glassPill;
        BackColor = glassPill ? Theme.Glass : Theme.Surface;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    public bool GlassPill { get; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Window);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (!GlassPill)
        {
            using var card = Theme.RoundRect(r, Theme.Scale(this, Theme.CardRadius));
            using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, card);
            using (var p = new Pen(Theme.Border)) g.DrawPath(p, card);
            return;
        }
        float radius = r.Height / 2f;
        Theme.PaintGlass(g, r, radius, Theme.Glass, Color.Empty);
        // Anillo de 1 px con degradado a 150°: más brillante arriba a la izquierda.
        using var path = Theme.RoundRect(r, radius);
        using var ring = new LinearGradientBrush(new PointF(0, 0), new PointF(Math.Max(1, Width * 0.45f), Math.Max(1, Height * 1.6f)), Color.White, Color.White);
        ring.InterpolationColors = new ColorBlend
        {
            Colors = [Color.FromArgb(56, 255, 255, 255), Color.FromArgb(5, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(20, 255, 255, 255)],
            Positions = [0f, 0.32f, 0.6f, 1f],
        };
        using (var pen = new Pen(Theme.GlassBorder, 1f)) g.DrawPath(pen, path);
        using (var pen = new Pen(ring, 1f)) g.DrawPath(pen, path);
    }
}

/// <summary>Menús contextuales oscuros, con el mismo vidrio que el resto.</summary>
internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkMenuColors()) { RoundedEdges = true; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Neutral;
        base.OnRenderItemText(e);
    }

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Surface;
        public override Color ImageMarginGradientBegin => Theme.Surface;
        public override Color ImageMarginGradientMiddle => Theme.Surface;
        public override Color ImageMarginGradientEnd => Theme.Surface;
        public override Color MenuBorder => Theme.GlassBorder;
        public override Color MenuItemBorder => Theme.GlassHover;
        public override Color MenuItemSelected => Theme.GlassHover;
        public override Color MenuItemSelectedGradientBegin => Theme.GlassHover;
        public override Color MenuItemSelectedGradientEnd => Theme.GlassHover;
        public override Color SeparatorDark => Theme.GlassBorder;
        public override Color SeparatorLight => Theme.GlassBorder;
    }

    public static ContextMenuStrip Create()
    {
        var m = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Surface, ShowImageMargin = false };
        return m;
    }
}

/// <summary>Estilo oscuro para tooltips y controles nativos (combos, números, casillas).</summary>
internal static class DarkStyle
{
    public static void Tips(ToolTip tips)
    {
        tips.OwnerDraw = true;
        tips.Popup += (_, e) =>
        {
            string text = tips.GetToolTip(e.AssociatedControl!);
            var size = TextRenderer.MeasureText(text, Theme.Small, new Size(360, 0), TextFormatFlags.WordBreak);
            e.ToolTipSize = new Size(size.Width + 22, size.Height + 14);
        };
        tips.Draw += (_, e) =>
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.GlassStrong)) g.FillRectangle(b, e.Bounds);
            using (var p = new Pen(Theme.GlassBorder)) g.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(g, e.ToolTipText, Theme.Small, new Rectangle(11, 7, e.Bounds.Width - 22, e.Bounds.Height - 14), Theme.Text, TextFormatFlags.WordBreak);
        };
    }

    public static T Input<T>(T c) where T : Control
    {
        c.BackColor = Theme.Input;
        c.ForeColor = Theme.Text;
        c.Font = Theme.Base;
        switch (c)
        {
            case ComboBox cb: cb.FlatStyle = FlatStyle.Flat; break;
            case NumericUpDown n: n.BorderStyle = BorderStyle.FixedSingle; break;
            case TextBox t: t.BorderStyle = BorderStyle.FixedSingle; break;
        }
        return c;
    }

    public static T Option<T>(T c) where T : ButtonBase
    {
        c.ForeColor = Theme.Muted;
        c.Font = Theme.Base;
        c.Cursor = Cursors.Hand;
        return c;
    }
}

/// <summary>Campo de texto con forma redondeada y fondo hundido; aloja un TextBox sin borde.</summary>
internal sealed class InputShell : Panel
{
    private bool _focused;

    public InputShell(TextBox inner, bool pill = true)
    {
        Inner = inner;
        Pill = pill;
        BackColor = Theme.Input;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        inner.BorderStyle = BorderStyle.None;
        inner.BackColor = Theme.Input;
        inner.ForeColor = Theme.Text;
        inner.Dock = DockStyle.Fill;
        inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Padding = pill ? new Padding(14, 7, 14, 6) : new Padding(10, 8, 6, 8);
        Controls.Add(inner);
        if (!inner.Multiline) Height = inner.PreferredHeight + Padding.Vertical;
        Cursor = Cursors.IBeam;
        Click += (_, _) => inner.Focus();
    }

    public TextBox Inner { get; }
    public bool Pill { get; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = Pill ? r.Height / 2f : Theme.Scale(this, 14);
        using var path = Theme.RoundRect(r, radius);
        using (var b = new SolidBrush(Theme.Input)) g.FillPath(b, path);
        using (var p = new Pen(_focused ? Color.FromArgb(0x5A, 0x5A, 0x60) : Theme.GlassBorder, 1f)) g.DrawPath(p, path);
    }
}

/// <summary>Barra de progreso en píldora: pista de vidrio y relleno blanco.</summary>
internal sealed class PillProgress : Control
{
    private int _value;

    public PillProgress()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 10;
        TabStop = false;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum { get; set; } = 1000;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, Maximum); Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.PaintGlass(g, r, r.Height / 2f, Theme.GlassStrong, Theme.GlassBorder);
        float w = Maximum <= 0 ? 0 : r.Width * _value / Maximum;
        if (w < 1) return;
        using var path = Theme.RoundRect(new RectangleF(r.X, r.Y, Math.Max(w, r.Height), r.Height), r.Height / 2f);
        using var b = new SolidBrush(Color.White);
        g.FillPath(b, path);
    }
}

/// <summary>Casilla o botón de opción dibujados con el estilo del sistema (blanco sobre oscuro).</summary>
internal sealed class DarkCheck : CheckBox
{
    private bool _hover;

    public DarkCheck(bool radio = false)
    {
        Radio = radio;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
        ForeColor = Theme.Muted;
        Font = Theme.Base;
        AutoCheck = !radio;
    }

    /// <summary>Se comporta como opción excluyente dentro de su contenedor.</summary>
    public bool Radio { get; }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var t = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        int box = Theme.Scale(this, 16);
        return new Size(box + Theme.Scale(this, 8) + t.Width + 2, Math.Max(box, t.Height) + Theme.Scale(this, 6));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnClick(EventArgs e)
    {
        // Como opción excluyente: AutoCheck está desactivado, así que se marca aquí y se desmarcan las hermanas.
        if (Radio && !Checked)
        {
            Checked = true;
            foreach (var other in Parent?.Controls.OfType<DarkCheck>().Where(c => c != this && c.Radio) ?? [])
                other.Checked = false;
        }
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        int box = Theme.Scale(this, 16);
        var cell = new Rectangle(0, (Height - box) / 2, box, box);
        if (Radio)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Checked ? Color.White : Theme.Input)) g.FillEllipse(b, cell.X + 0.5f, cell.Y + 0.5f, box - 1, box - 1);
            if (!Checked) using (var p = new Pen(Color.FromArgb(0x52, 0x52, 0x58), 1.2f)) g.DrawEllipse(p, cell.X + 0.5f, cell.Y + 0.5f, box - 1, box - 1);
            else using (var b = new SolidBrush(Theme.Window)) g.FillEllipse(b, cell.X + box * 0.32f, cell.Y + box * 0.32f, box * 0.36f, box * 0.36f);
        }
        else CheckPainter.Paint(g, cell, Checked, box);
        var color = !Enabled ? Theme.Neutral : (Checked || _hover ? Theme.Text : ForeColor);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(box + Theme.Scale(this, 8), 0, Width - box, Height), color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        if (Focused && ShowFocusCues)
            using (var p = new Pen(Theme.Text, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
                g.DrawRectangle(p, cell.X - 2, cell.Y - 2, box + 3, box + 3);
    }
}

/// <summary>Casilla dibujada con el estilo del sistema: cuadro redondeado; marcada = relleno blanco.</summary>
internal static class CheckPainter
{
    public static void Paint(Graphics g, Rectangle cell, bool isChecked, int size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(cell.X + (cell.Width - size) / 2f, cell.Y + (cell.Height - size) / 2f, size, size);
        using var path = Theme.RoundRect(r, size * 0.28f);
        if (isChecked)
        {
            using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
            using var pen = new Pen(Theme.Window, Math.Max(1.6f, size / 9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [
                new PointF(r.X + size * 0.26f, r.Y + size * 0.52f),
                new PointF(r.X + size * 0.43f, r.Y + size * 0.68f),
                new PointF(r.X + size * 0.75f, r.Y + size * 0.34f),
            ]);
        }
        else
        {
            using (var b = new SolidBrush(Theme.Input)) g.FillPath(b, path);
            using var pen = new Pen(Color.FromArgb(0x52, 0x52, 0x58), 1.2f);
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>Cuadro de texto multilínea que avisa cuando se desplaza (para sincronizar dos listas).</summary>
internal sealed class SyncTextBox : TextBox
{
    private const int WM_VSCROLL = 0x115, WM_MOUSEWHEEL = 0x20A, WM_KEYDOWN = 0x100, WM_KEYUP = 0x101,
        WM_LBUTTONUP = 0x202, WM_MOUSEMOVE = 0x200, WM_PASTE = 0x302, EM_GETFIRSTVISIBLELINE = 0xCE,
        EM_LINESCROLL = 0xB6, EM_SETCUEBANNER = 0x1501, WM_REFLECT_COMMAND = 0x2111, EN_VSCROLL = 0x602;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    public event EventHandler? Scrolled;
    public event EventHandler<CancelEventArgs>? Pasting;

    public SyncTextBox()
    {
        Multiline = true;
        ScrollBars = ScrollBars.Both;
        WordWrap = false;
        AcceptsReturn = true;
        AcceptsTab = false;
        MaxLength = 0;
        Font = Theme.Mono;
        BorderStyle = BorderStyle.FixedSingle;
        Dock = DockStyle.Fill;
        HideSelection = false;
    }

    public int FirstVisibleLine => IsHandleCreated ? (int)SendMessage(Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero) : 0;

    public void ScrollToLine(int line)
    {
        if (!IsHandleCreated) return;
        int delta = line - FirstVisibleLine;
        if (delta != 0) SendMessage(Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta);
    }

    public int CaretLine => GetLineFromCharIndex(SelectionStart) + 1;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_PASTE)
        {
            if (Pasting != null)
            {
                var args = new CancelEventArgs();
                Pasting(this, args);
                if (args.Cancel) return;
            }
            // Texto con saltos de línea "\n" (web, otros programas): se normaliza para que cada nombre quede en su línea.
            string clip = ClipboardHelper.GetText();
            if (clip.Length > 0 && clip.Replace("\r\n", "").IndexOfAny(['\n', '\r']) >= 0)
            {
                SelectedText = NormalizeNewLines(clip);
                return;
            }
        }
        base.WndProc(ref m);
        bool scrolled = m.Msg is WM_VSCROLL or WM_MOUSEWHEEL or WM_KEYDOWN or WM_KEYUP or WM_LBUTTONUP
            || (m.Msg == WM_MOUSEMOVE && MouseButtons == MouseButtons.Left)
            || (m.Msg == WM_REFLECT_COMMAND && ((int)m.WParam >> 16 & 0xFFFF) == EN_VSCROLL);
        if (scrolled) Scrolled?.Invoke(this, EventArgs.Empty);
    }

    public static string NormalizeNewLines(string text) =>
        string.IsNullOrEmpty(text) ? "" : text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

    public static void SetCue(TextBox box, string cue)
    {
        if (box.IsHandleCreated) SendMessage(box.Handle, EM_SETCUEBANNER, (IntPtr)1, cue);
        else box.HandleCreated += (_, _) => SendMessage(box.Handle, EM_SETCUEBANNER, (IntPtr)1, cue);
    }
}

/// <summary>Información del Shell de Windows: tipo de archivo e ícono por extensión.</summary>
internal static class ShellInfo
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1, SHGFI_TYPENAME = 0x400, SHGFI_USEFILEATTRIBUTES = 0x10, FILE_ATTRIBUTE_NORMAL = 0x80;

    private static readonly Dictionary<string, string> TypeNames = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Image?> Icons = new(StringComparer.OrdinalIgnoreCase);

    public static string TypeName(string extension)
    {
        if (TypeNames.TryGetValue(extension, out var cached)) return cached;
        var info = new SHFILEINFO();
        string name = "";
        try
        {
            SHGetFileInfo("archivo" + extension, FILE_ATTRIBUTE_NORMAL, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_TYPENAME | SHGFI_USEFILEATTRIBUTES);
            name = info.szTypeName ?? "";
        }
        catch (Exception) { }
        if (string.IsNullOrWhiteSpace(name))
            name = extension.Length > 0 ? "Archivo " + extension.TrimStart('.').ToUpperInvariant() : "Archivo";
        TypeNames[extension] = name;
        return name;
    }

    public static Image? SmallIcon(string extension)
    {
        if (Icons.TryGetValue(extension, out var cached)) return cached;
        Image? image = null;
        var info = new SHFILEINFO();
        try
        {
            SHGetFileInfo("archivo" + extension, FILE_ATTRIBUTE_NORMAL, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_SMALLICON | SHGFI_USEFILEATTRIBUTES);
            if (info.hIcon != IntPtr.Zero)
            {
                using var icon = Icon.FromHandle(info.hIcon);
                image = icon.ToBitmap();
                DestroyIcon(info.hIcon);
            }
        }
        catch (Exception) { }
        Icons[extension] = image;
        return image;
    }
}

internal static class ClipboardHelper
{
    /// <summary>Copia texto con reintentos (otro programa puede tener el portapapeles ocupado).</summary>
    public static bool SetText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int i = 0; i < 6; i++)
        {
            try
            {
                Clipboard.SetDataObject(text, true, 3, 60);
                return true;
            }
            catch (ExternalException) { Thread.Sleep(80); }
        }
        return false;
    }

    public static string GetText()
    {
        for (int i = 0; i < 6; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (ExternalException) { Thread.Sleep(80); }
        }
        return "";
    }
}
