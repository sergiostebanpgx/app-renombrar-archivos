namespace RenombradorMasivo.App.UI;

/// <summary>
/// Cuadro de mensaje con el estilo del sistema de diseño (hoja oscura, botones en píldora).
/// Misma forma de uso que MessageBox.Show.
/// </summary>
internal static class Msg
{
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None) =>
        Show(null, text, caption, buttons, icon);

    public static DialogResult Show(IWin32Window? owner, string text, string caption, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
    {
        using var form = new MessageForm(text, caption, buttons, icon);
        return owner != null ? form.ShowDialog(owner) : form.ShowDialog();
    }

    /// <summary>Solo para capturas de prueba.</summary>
    internal static Form CreateForTest(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) => new MessageForm(text, caption, buttons, icon);

    private sealed class MessageForm : Form
    {
        public MessageForm(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = caption;
            Font = Theme.Base;
            BackColor = Theme.Sheet;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            KeyPreview = true;
            Icon = MainForm.LoadIcon();
            Theme.DarkTitleBar(this);

            var root = new TableLayoutPanel { ColumnCount = 2, RowCount = 3, AutoSize = true, Padding = new Padding(24, 22, 24, 18), BackColor = Theme.Sheet };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            (string glyph, Color color) = icon switch
            {
                MessageBoxIcon.Error => (Theme.Glyph.Error, Theme.Danger),
                MessageBoxIcon.Warning => (Theme.Glyph.Warning, Theme.Warning),
                MessageBoxIcon.Question => (Theme.Glyph.Help, Theme.Text),
                MessageBoxIcon.Information => (Theme.Glyph.Info, Theme.Text),
                _ => ("", Theme.Text),
            };
            if (glyph.Length > 0)
                root.Controls.Add(new Label { Text = glyph, Font = Theme.IconFont(18f) ?? Theme.Title, ForeColor = color, AutoSize = true, Margin = new Padding(0, 2, 16, 0) }, 0, 0);

            root.Controls.Add(new Label { Text = caption, Font = Theme.Section, ForeColor = Theme.Text, AutoSize = true, MaximumSize = new Size(460, 0), Margin = new Padding(0, 0, 0, 8) }, 1, 0);
            root.Controls.Add(new Label { Text = text, ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(460, 0), Margin = new Padding(0, 0, 0, 18) }, 1, 1);

            var row = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.Sheet, WrapContents = false };
            ModernButton Add(string label, DialogResult result, bool primary)
            {
                var b = new ModernButton(label, null, primary ? ButtonVariant.Primary : ButtonVariant.Secondary) { DialogResult = result, Margin = new Padding(8, 0, 0, 0) };
                row.Controls.Add(b);
                return b;
            }
            ModernButton first;
            switch (buttons)
            {
                case MessageBoxButtons.YesNo:
                    Add("No", DialogResult.No, false);
                    first = Add("Sí", DialogResult.Yes, true);
                    CancelButton = row.Controls[0] as IButtonControl;
                    break;
                case MessageBoxButtons.YesNoCancel:
                    var cancel = Add("Cancelar", DialogResult.Cancel, false);
                    Add("No", DialogResult.No, false);
                    first = Add("Sí", DialogResult.Yes, true);
                    CancelButton = cancel;
                    break;
                case MessageBoxButtons.OKCancel:
                    var c2 = Add("Cancelar", DialogResult.Cancel, false);
                    first = Add("Aceptar", DialogResult.OK, true);
                    CancelButton = c2;
                    break;
                default:
                    first = Add("Aceptar", DialogResult.OK, true);
                    CancelButton = first;
                    break;
            }
            root.Controls.Add(row, 0, 2);
            root.SetColumnSpan(row, 2);
            Controls.Add(root);
            AcceptButton = first;
            Shown += (_, _) => first.Focus();
        }
    }
}
