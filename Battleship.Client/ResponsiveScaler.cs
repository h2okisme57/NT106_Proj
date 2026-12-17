using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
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
        private Size _lastSize = Size.Empty;

        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private const int WM_SETREDRAW = 0x000B;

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
            if (_root.Size == _lastSize) return;   // kích thước không đổi thì không làm lại
            _lastSize = _root.Size;
            _applying = true;
            // Tắt vẽ và tạm dừng layout của MỌI container trong lúc đổi kích thước: nếu chỉ dừng ở gốc thì mỗi lần đổi
            // một control, các bảng lồng nhau lại tự bố trí lại (hàng trăm lần), làm đứng vài giây và vẽ từng mảng nhỏ.
            var containers = new HashSet<Control> { _root };
            foreach (var c in _items.Keys) if (c.Parent != null) containers.Add(c.Parent);
            if (_root.IsHandleCreated) SendMessage(_root.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            foreach (var c in containers) c.SuspendLayout();
            try
            {
                float s = Math.Min((float)_root.Width / _design.Width, (float)_root.Height / _design.Height);
                s = Math.Max(s, 0.05f);
                Scale = s;
                int offX = (int)((_root.Width - _design.Width * s) / 2);
                int offY = (int)((_root.Height - _design.Height * s) / 2);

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
                foreach (var c in containers) c.ResumeLayout(false);
                _root.PerformLayout();
            }
            finally
            {
                _applying = false;
                if (_root.IsHandleCreated)
                {
                    SendMessage(_root.Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                    _root.Invalidate(true);
                }
            }
        }
    }
}
