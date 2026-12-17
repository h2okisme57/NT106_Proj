using System;
using System.Collections.Generic;
using System.Drawing.Text;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Battleship.Client
{
    internal class FontManager
    {
        private static PrivateFontCollection pfc = new PrivateFontCollection();
        private static bool isLoaded = false;
        private static IntPtr _fontMemory = IntPtr.Zero;   // giữ vùng nhớ font sống đến khi tắt chương trình

        // Phông pixel không có dấu tiếng Việt: chữ nào có tiếng Việt thì dùng phông này
        public const string VietnameseFamily = "Segoe UI";

        // Danh sách Font do GetVietnameseFont tạo ra, để Theme phân biệt với font Segoe UI mặc định của WinForms
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Font, object> _viFonts =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Font, object>();

        public static Font GetVietnameseFont(float size, FontStyle style = FontStyle.Regular)
        {
            var f = new Font(VietnameseFamily, size, style, GraphicsUnit.Point);
            _viFonts.Add(f, null);
            return f;
        }

        public static bool IsVietnameseFont(Font f) => f != null && _viFonts.TryGetValue(f, out _);

        // Chuỗi có ký tự ngoài ASCII (dấu tiếng Việt) thì cần phông Segoe UI
        public static bool NeedsVietnamese(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text) if (c > 127) return true;
            return false;
        }

        public static Font GetFont(float size, FontStyle style = FontStyle.Regular)
        {
            float scaledSize = Math.Max(Theme.MinRetroFontSize, size * Theme.RetroFontScale);
            return GetFontRaw(scaledSize, style);
        }

        public static Font GetFontRaw(float size, FontStyle style = FontStyle.Regular)
        {
            if (!isLoaded)
            {
                LoadEmbeddedFont();
                isLoaded = true;
            }

            if (pfc.Families.Length > 0)
            {
                return new Font(pfc.Families[0], size, style);
            }

            return new Font("Arial", size, style);
        }

        private static void LoadEmbeddedFont()
        {
            // noi de font chu 
            string resourceName = "Battleship.Client.PixelFonts.RetroGaming.ttf";

            // Truy cập vào ruột file .exe để moi cái font ra
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    MessageBox.Show("Không tìm thấy file font trong Embedded Resource!\nHãy kiểm tra lại tên file hoặc Build Action.", "Lỗi Font");
                    return;
                }

                // Đọc dữ liệu từ file nhúng ra bộ nhớ RAM
                byte[] fontData = new byte[stream.Length];
                stream.Read(fontData, 0, (int)stream.Length);

                // Xin Windows cấp phát một vùng nhớ trống
                IntPtr data = Marshal.AllocCoTaskMem((int)stream.Length);

                // Copy dữ liệu font vào vùng nhớ đó
                Marshal.Copy(fontData, 0, data, (int)stream.Length);

                // Nạp font từ vùng nhớ vào bộ sưu tập Font của phần mềm
                pfc.AddMemoryFont(data, (int)stream.Length);

                // KHÔNG giải phóng vùng nhớ này: GDI+ còn đọc dữ liệu font từ đây trong suốt lúc chạy.
                // Giải phóng sớm làm font hỏng và Windows tự thay bằng phông thường (mất phông pixel).
                _fontMemory = data;
            }
        }
    }
}
