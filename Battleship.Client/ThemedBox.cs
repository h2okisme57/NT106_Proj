using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Battleship.Client
{
    /// <summary>
    /// Hộp thoại thay cho MessageBox mặc định của Windows, dùng đúng màu và kiểu nút của giao diện game.
    /// Cùng chữ ký với MessageBox.Show để thay thế trực tiếp.
    /// </summary>
    internal static class ThemedBox
    {
        public static DialogResult Show(string text, string caption = "", MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
            => Show(null, text, caption, buttons, icon);

        public static DialogResult Show(IWin32Window owner, string text, string caption = "", MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        {
            Color accent = icon switch
            {
                MessageBoxIcon.Error => Theme.Red,
                MessageBoxIcon.Warning => Theme.Gold,
                MessageBoxIcon.Question => Theme.Cyan,
                MessageBoxIcon.Information => Theme.Green,
                _ => Theme.Cyan
            };

            const int width = 460, pad = 22, bodyWidth = width - pad * 2 - 8;
            // Phông pixel không có dấu tiếng Việt nên tiêu đề và nội dung dùng Segoe UI
            Font titleFont = new Font("Segoe UI", 12F, FontStyle.Bold);
            Font bodyFont = new Font("Segoe UI", 10F, FontStyle.Regular);
            Size bodySize = TextRenderer.MeasureText(text ?? "", bodyFont, new Size(bodyWidth, 0), TextFormatFlags.WordBreak);
            int height = 18 + 34 + 12 + Math.Max(bodySize.Height, 24) + 24 + 44 + 20;

            var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
                ClientSize = new Size(width, height),
                BackColor = Theme.PanelBg,
                ShowInTaskbar = false,
                KeyPreview = true
            };
            form.Paint += (s, e) =>
            {
                using var pen = new Pen(Theme.PanelBorder, 3);
                e.Graphics.DrawRectangle(pen, 1, 1, form.Width - 3, form.Height - 3);
                using var br = new SolidBrush(accent);
                e.Graphics.FillRectangle(br, 4, 4, form.Width - 8, 6);
            };

            form.Controls.Add(new Label
            {
                Text = caption, Font = titleFont, ForeColor = accent, BackColor = Color.Transparent,
                AutoSize = false, Bounds = new Rectangle(pad, 18, width - pad * 2, 34),
                TextAlign = ContentAlignment.MiddleLeft, UseCompatibleTextRendering = false
            });
            form.Controls.Add(new Label
            {
                Text = text, Font = bodyFont, ForeColor = Theme.Text, BackColor = Color.Transparent,
                AutoSize = false, Bounds = new Rectangle(pad, 64, bodyWidth, Math.Max(bodySize.Height, 24) + 4),
                UseCompatibleTextRendering = false
            });

            (string label, DialogResult result, Color color)[] defs = buttons switch
            {
                MessageBoxButtons.YesNo => new[] { ("YES", DialogResult.Yes, Theme.Cyan), ("NO", DialogResult.No, Theme.Red) },
                MessageBoxButtons.OKCancel => new[] { ("OK", DialogResult.OK, Theme.Cyan), ("CANCEL", DialogResult.Cancel, Theme.Red) },
                _ => new[] { ("OK", DialogResult.OK, Theme.Cyan) }
            };
            int bw = 120, bh = 38, gap = 14;
            int total = defs.Length * bw + (defs.Length - 1) * gap;
            int x = (width - total) / 2, y = height - bh - 20;
            foreach (var d in defs)
            {
                var b = new Button
                {
                    Text = d.label, DialogResult = d.result, FlatStyle = FlatStyle.Flat,
                    Bounds = new Rectangle(x, y, bw, bh), BackColor = d.color, ForeColor = Theme.InputBg,
                    Font = FontManager.GetFont(11f, FontStyle.Regular), UseCompatibleTextRendering = true,
                    Cursor = Cursors.Hand
                };
                b.FlatAppearance.BorderSize = 2;
                b.FlatAppearance.BorderColor = Theme.PanelBorder;
                form.Controls.Add(b);
                x += bw + gap;
            }
            form.AcceptButton = form.Controls.OfType<Button>().First();
            if (defs.Length > 1) form.CancelButton = form.Controls.OfType<Button>().Last();
            else form.CancelButton = form.AcceptButton as IButtonControl;

            using (form) return form.ShowDialog(owner);
        }
    }
}
