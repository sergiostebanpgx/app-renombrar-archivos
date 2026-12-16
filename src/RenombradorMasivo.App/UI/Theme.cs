using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using RenombradorMasivo.Core;

namespace RenombradorMasivo.App.UI;

/// <summary>
/// Fuentes incrustadas en el .exe (DM Sans y Bricolage Grotesque, licencia OFL; ver Resources/Fonts).
/// Se registran para GDI+ (objetos Font) y para GDI (TextRenderer y controles nativos).
/// </summary>
internal static class AppFonts
{
    public const string Sans = "RM DM Sans";
    public const string SansMedium = "RM DM Sans Medium";
    public const string SansSemiBold = "RM DM Sans SemiBold";
    public const string Display = "RM Bricolage ExtraBold";

    private static readonly PrivateFontCollection Collection = new();
    private static readonly List<IntPtr> Pinned = [];
    private static bool _loaded;

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, ref uint pcFonts);

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        var asm = typeof(AppFonts).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                using var s = asm.GetManifestResourceStream(name)!;
                var data = new byte[s.Length];
                s.ReadExactly(data);
                // La memoria debe vivir mientras viva el proceso: GDI y GDI+ la leen bajo demanda.
                IntPtr ptr = Marshal.AllocCoTaskMem(data.Length);
                Marshal.Copy(data, 0, ptr, data.Length);
                Pinned.Add(ptr);
                Collection.AddMemoryFont(ptr, data.Length);
                uint count = 0;
                AddFontMemResourceEx(ptr, (uint)data.Length, IntPtr.Zero, ref count);
            }
            catch (Exception ex) { LastError = ex.Message; /* si falla, se usa la fuente del sistema */ }
        }
    }

    /// <summary>Diagnóstico: recursos de fuentes y familias cargadas.</summary>
    public static string Describe()
    {
        EnsureLoaded();
        var asm = typeof(AppFonts).Assembly;
        return "Recursos: " + string.Join(", ", asm.GetManifestResourceNames()) +
               " | Familias: " + string.Join(", ", Collection.Families.Select(f => f.Name)) +
               (LastError != null ? " | Error: " + LastError : "");
    }

    private static string? LastError;

    public static Font Create(string family, float points)
    {
        EnsureLoaded();
        var ff = Collection.Families.FirstOrDefault(f => f.Name == family);
        return ff != null
            ? new Font(ff, points, FontStyle.Regular, GraphicsUnit.Point)
            : new Font("Segoe UI", points, family == SansSemiBold || family == Display ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
    }
}

/// <summary>
/// Tokens visuales (mismo sistema que el portafolio): fondo #101012, tarjetas #17171a,
/// vidrio oscuro, texto blanco con dos niveles de opacidad, botones en píldora.
/// </summary>
internal static class Theme
{
    // --- superficie ---------------------------------------------------------
    public static readonly Color Window = Color.FromArgb(0x10, 0x10, 0x12);      // --color-bg
    public static readonly Color Surface = Color.FromArgb(0x17, 0x17, 0x1A);     // tarjeta
    public static readonly Color Sheet = Color.FromArgb(0x0D, 0x0D, 0x0F);       // hoja de diálogo
    public static readonly Color Input = Color.FromArgb(0x0F, 0x0F, 0x11);       // campos de texto
    public static readonly Color Border = Color.FromArgb(0x25, 0x25, 0x28);      // rgba(255,255,255,.05) sobre tarjeta
    public static readonly Color Text = Color.White;                             // --color-fg
    public static readonly Color Muted = Color.FromArgb(0xA9, 0xA9, 0xAD);       // --color-fg-soft (66 %)
    public static readonly Color Neutral = Color.FromArgb(0x63, 0x63, 0x67);     // --color-muted (34 %)

    // --- vidrio -------------------------------------------------------------
    public static readonly Color Glass = Color.FromArgb(0x1E, 0x1E, 0x21);       // --glass-bg
    public static readonly Color GlassStrong = Color.FromArgb(0x25, 0x25, 0x28); // --glass-bg-strong
    public static readonly Color GlassHover = Color.FromArgb(0x2D, 0x2D, 0x31);
    public static readonly Color GlassBorder = Color.FromArgb(0x2C, 0x2C, 0x30); // --glass-border
    public static readonly Color GlassHighlight = Color.FromArgb(36, 255, 255, 255); // --glass-highlight (inset superior)

    // --- compatibilidad con el resto del código ------------------------------
    public static readonly Color Header = Window;
    public static readonly Color HeaderText = Text;
    public static readonly Color HeaderMuted = Muted;
    public static readonly Color Accent = Color.White;
    public static readonly Color AccentHover = Color.FromArgb(0xE6, 0xE6, 0xE8);
    public static readonly Color AccentSoft = GlassStrong;
    public static readonly Color Selection = Color.FromArgb(0x2A, 0x2A, 0x2F);

    // --- estados (adaptados a fondo oscuro) ----------------------------------
    public static readonly Color Success = Color.FromArgb(0x4A, 0xDE, 0x80);
    public static readonly Color Warning = Color.FromArgb(0xFB, 0xBF, 0x24);
    public static readonly Color Danger = Color.FromArgb(0xF8, 0x71, 0x71);
    public static readonly Color SuccessHover = Success;
    public static readonly Color SuccessSoft = Blend(Success, Surface, 0.14);
    public static readonly Color WarningSoft = Blend(Warning, Surface, 0.14);
    public static readonly Color DangerSoft = Blend(Danger, Surface, 0.14);
    public static readonly Color NeutralSoft = Glass;

    // --- tipografía: DM Sans para todo, Bricolage Grotesque 800 solo para la marca ----
    public static readonly Font Base = AppFonts.Create(AppFonts.Sans, 10f);
    public static readonly Font Small = AppFonts.Create(AppFonts.Sans, 9f);
    public static readonly Font Medium = AppFonts.Create(AppFonts.SansMedium, 10f);
    public static readonly Font Bold = AppFonts.Create(AppFonts.SansMedium, 10f);
    public static readonly Font Button = AppFonts.Create(AppFonts.SansMedium, 10.5f);   // 14px / 500
    public static readonly Font Label = AppFonts.Create(AppFonts.SansSemiBold, 7.75f); // etiqueta versalita
    public static readonly Font Section = AppFonts.Create(AppFonts.SansMedium, 13.5f);
    public static readonly Font Title = AppFonts.Create(AppFonts.SansMedium, 17f);
    public static readonly Font Big = AppFonts.Create(AppFonts.SansSemiBold, 11.5f);
    public static readonly Font Brand = AppFonts.Create(AppFonts.Display, 15.5f);     // marca 21px / 800
    public static readonly Font Mono = AppFonts.Create(AppFonts.Sans, 10.5f);

    public const int CardRadius = 22;

    private static Font? _icons;

    /// <summary>Íconos de línea de Windows 10/11 (Segoe Fluent Icons o Segoe MDL2 Assets). Nunca emoji.</summary>
    public static Font? IconFont(float size)
    {
        if (_icons == null)
        {
            foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                var f = new Font(name, 10f);
                if (f.Name == name) { _icons = f; break; }
                f.Dispose();
            }
        }
        return _icons == null ? null : new Font(_icons.FontFamily, size);
    }

    public static class Glyph
    {
        public const string Folder = "";
        public const string Refresh = "";
        public const string Copy = "";
        public const string Paste = "";
        public const string Undo = "";
        public const string Save = "";
        public const string Open = "";
        public const string History = "";
        public const string Help = "";
        public const string Delete = "";
        public const string Export = "";
        public const string Rename = "";
        public const string Table = "";
        public const string List = "";
        public const string Magic = "";
        public const string Download = "";
        public const string Check = "";
        public const string Warning = "";
        public const string Error = "";
        public const string Info = "";
        public const string Search = "";
        public const string Settings = "\uE713";
        public const string Filter = "\uE71C";
        public const string Arrow = "";
    }

    public static int Scale(Control c, int px) => (int)Math.Round(px * c.DeviceDpi / 96.0);

    public static Color Blend(Color color, Color background, double amount) => Color.FromArgb(
        (int)Math.Round(background.R + (color.R - background.R) * amount),
        (int)Math.Round(background.G + (color.G - background.G) * amount),
        (int)Math.Round(background.B + (color.B - background.B) * amount));

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1, radius * 2);
        if (d > r.Height) d = r.Height;
        if (d > r.Width) d = r.Width;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>
    /// Superficie de vidrio: relleno, borde de 1 px y el brillo interior superior
    /// (lo que vende el vidrio sobre fondo oscuro es ese «inset highlight», no el desenfoque).
    /// </summary>
    public static void PaintGlass(Graphics g, RectangleF r, float radius, Color fill, Color border, bool highlight = true)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundRect(r, radius);
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        if (highlight)
        {
            var clip = g.Clip;
            g.SetClip(path, CombineMode.Intersect);
            using (var hp = new Pen(GlassHighlight, 1f))
            using (var top = RoundRect(new RectangleF(r.X, r.Y + 1, r.Width, r.Height), radius))
                g.DrawPath(hp, top);
            g.Clip = clip;
        }
        if (border != Color.Empty)
            using (var p = new Pen(border, 1f)) g.DrawPath(p, path);
    }

    public static Color StatusColor(PlanStatus s) => s switch
    {
        PlanStatus.Ready => Success,
        PlanStatus.Warning => Warning,
        PlanStatus.Error => Danger,
        _ => Neutral,
    };

    /// <summary>Tinte muy suave de la fila según su estado.</summary>
    public static Color StatusSoft(PlanStatus s) => s switch
    {
        PlanStatus.Ready => Blend(Success, Surface, 0.045),
        PlanStatus.Warning => Blend(Warning, Surface, 0.06),
        PlanStatus.Error => Blend(Danger, Surface, 0.07),
        _ => Surface,
    };

    public static string StatusText(PlanStatus s) => s switch
    {
        PlanStatus.Ready => "Listo",
        PlanStatus.Warning => "Revisar",
        PlanStatus.Error => "Error",
        PlanStatus.Unchanged => "Sin cambios",
        _ => "Sin nombre nuevo",
    };

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes:N0} B" : $"{v:N1} {units[u]}";
    }

    public static string N(int n) => n.ToString("N0");

    /// <summary>Estilo común de tablas: fondo de tarjeta, encabezados en versalita atenuada.</summary>
    public static void StyleGrid(DataGridView g)
    {
        g.BackgroundColor = Surface;
        g.BorderStyle = BorderStyle.None;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.GridColor = Color.FromArgb(0x21, 0x21, 0x24);
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.ColumnHeadersDefaultCellStyle.BackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Neutral;
        g.ColumnHeadersDefaultCellStyle.Font = Label;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Neutral;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 4, 0);
        g.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = (int)(Base.Height * 2.1);
        g.DefaultCellStyle.Font = Base;
        g.DefaultCellStyle.BackColor = Surface;
        g.DefaultCellStyle.ForeColor = Text;
        g.DefaultCellStyle.SelectionBackColor = Selection;
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.DefaultCellStyle.Padding = new Padding(6, 0, 4, 0);
        g.RowsDefaultCellStyle.BackColor = Surface;
        g.AlternatingRowsDefaultCellStyle.BackColor = Surface;
        g.RowHeadersDefaultCellStyle.BackColor = Surface;
        g.RowHeadersDefaultCellStyle.ForeColor = Neutral;
        g.RowHeadersDefaultCellStyle.SelectionBackColor = Selection;
        g.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.RowHeadersVisible = false;
        g.RowTemplate.Height = (int)(Base.Height * 1.9);
        g.AllowUserToResizeRows = false;
        g.AllowUserToAddRows = false;
        g.AllowUserToDeleteRows = false;
        g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        g.ShowCellToolTips = true;
        g.StandardTab = true;
        // Encabezados en mayúsculas (etiqueta versalita del sistema de diseño).
        g.ColumnAdded += (_, e) => e.Column.HeaderText = e.Column.HeaderText.ToUpperInvariant();
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(g, true);
    }

    /// <summary>Barra de título oscura en Windows 10/11, del mismo color que el fondo.</summary>
    public static void DarkTitleBar(Form form)
    {
        void Apply()
        {
            try
            {
                int on = 1;
                DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int));            // modo oscuro
                int caption = Window.R | (Window.G << 8) | (Window.B << 16);
                DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));       // color de la barra (Windows 11)
                int text = 0xFFFFFF;
                DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));          // color del título (Windows 11)
            }
            catch (Exception) { }
        }
        if (form.IsHandleCreated) Apply();
        else form.HandleCreated += (_, _) => Apply();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
