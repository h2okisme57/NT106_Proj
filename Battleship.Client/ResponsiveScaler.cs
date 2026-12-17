using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Battleship.Client
{
    /// <summary>
    /// Cho phép đổi kích thước cửa sổ: ghi lại vị trí, kích thước, phông chữ gốc của mọi control trên màn hình
    /// (thiết kế ở kích thước designSize) rồi co giãn đồng đều theo cửa sổ, căn giữa phần dư.
    /// Control có Dock được hệ thống layout tự lo nên bỏ qua. Control thêm sau khi Attach (hộp thoại phòng, hồ sơ...) được căn giữa lại.
    /// </summary>
    internal sealed class ResponsiveScaler
    {
        private sealed class Item { public Rectangle Bounds; public Font Font; public Font Applied; public Padding Padding; }

        private readonly Control _root;
        private readonly Size _design;
        private readonly Dictionary<Control, Item> _items = new Dictionary<Control, Item>();
        private bool _applying;

        public float Scale { get; private set; } = 1f;

        public static ResponsiveScaler Attach(Control root, Size designSize)
        {
            var s = new ResponsiveScaler(root, designSize);
            s.Record(root);
            root.Resize += (o, e) => s.Apply();
            s.Apply();
            return s;
        }

        private ResponsiveScaler(Control root, Size design) { _root = root; _design = design; }

        private void Record(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Dock == DockStyle.None)
                    _items[c] = new Item { Bounds = c.Bounds, Font = c.Font, Padding = c.Padding };
                Record(c);
            }
        }

        public void Apply()
        {
            if (_applying || _root.IsDisposed || _root.Width <= 0 || _root.Height <= 0) return;
            _applying = true;
            try
            {
                float s = Math.Min((float)_root.Width / _design.Width, (float)_root.Height / _design.Height);
                if (s <= 0.05f) return;
                Scale = s;
                int offX = (int)((_root.Width - _design.Width * s) / 2);
                int offY = (int)((_root.Height - _design.Height * s) / 2);

                _root.SuspendLayout();
                foreach (var kv in _items)
                {
                    Control c = kv.Key; Item it = kv.Value;
                    if (c.IsDisposed) continue;
                    int w = Math.Max(1, (int)Math.Round(it.Bounds.Width * s));
                    int h = Math.Max(1, (int)Math.Round(it.Bounds.Height * s));
                    if (c.Parent is TableLayoutPanel || c.Parent is FlowLayoutPanel)
                    {
                        c.Size = new Size(w, h); // vị trí do layout quyết định
                    }
                    else
                    {
                        int x = (int)Math.Round(it.Bounds.X * s) + (c.Parent == _root ? offX : 0);
                        int y = (int)Math.Round(it.Bounds.Y * s) + (c.Parent == _root ? offY : 0);
                        c.SetBounds(x, y, w, h);
                    }
                    if (c is ButtonBase)
                        c.Padding = new Padding((int)Math.Round(it.Padding.Left * s), (int)Math.Round(it.Padding.Top * s),
                                                (int)Math.Round(it.Padding.Right * s), (int)Math.Round(it.Padding.Bottom * s));
                    if (Math.Abs(s - 1f) > 0.01f && it.Font != null)
                    {
                        float size = Math.Max(5f, it.Font.Size * s);
                        if (it.Applied == null || Math.Abs(it.Applied.Size - size) > 0.2f)
                        {
                            var old = it.Applied;
                            it.Applied = new Font(it.Font.FontFamily, size, it.Font.Style, it.Font.Unit);
                            c.Font = it.Applied;
                            old?.Dispose();
                        }
                    }
                    else if (it.Applied != null)
                    {
                        c.Font = it.Font; it.Applied.Dispose(); it.Applied = null;
                    }
                }
                // Control thêm sau (hộp thoại phòng, hồ sơ, bảng xếp hạng...): căn giữa
                foreach (Control c in _root.Controls)
                {
                    if (_items.ContainsKey(c) || c.Dock != DockStyle.None) continue;
                    c.Location = new Point((_root.Width - c.Width) / 2, (_root.Height - c.Height) / 2);
                }
                _root.ResumeLayout(true);
                _root.Invalidate(true);
            }
            finally { _applying = false; }
        }
    }
}
