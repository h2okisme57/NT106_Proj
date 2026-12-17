using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Battleship.Client.Models;   // lớp User nằm ở namespace này (tên cũ của nhóm)
using Battleship.Server.Helpers;
using Battleship.Server.Models;
using Battleship.Shared;
using Microsoft.EntityFrameworkCore;

namespace Battleship.Server.Handlers
{
    // Xác nhận email chính chủ khi đăng ký, gồm 2 bước:
    //   1. RegisterRequest (AuthHandler) kiểm tra dữ liệu rồi gọi BeginAsync: gửi mã 6 số tới email, CHƯA tạo tài khoản.
    //   2. Client gửi VerifyRegisterRequest (tên + mã) -> Server kiểm tra mã rồi mới ghi tài khoản vào bảng Users.
    // Bản đăng ký chờ xác nhận chỉ nằm trong bộ nhớ (tắt Server là mất), nên không phải sửa cơ sở dữ liệu.
    public class EmailVerifyHandler : IPacketHandler
    {
        private const int CodeMinutes = 10;        // mã có hiệu lực 10 phút
        private const int MaxWrongCodes = 5;       // nhập sai 5 lần thì hủy bản đăng ký chờ
        private const int MaxPending = 500;        // tối đa số bản chờ cùng lúc (chống làm đầy bộ nhớ)
        private static readonly TimeSpan ResendWait = TimeSpan.FromSeconds(60);

        // Mỗi IP chỉ được gửi mã tối đa 5 lần trong 10 phút (chống dùng Server gửi thư rác tới email người khác)
        private static readonly LoginRateLimiter _sendLimiter =
            new LoginRateLimiter(5, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10));

        private class PendingReg
        {
            public string Username = "";
            public string PasswordHash = "";
            public string Email = "";
            public string Code = "";
            public DateTime SentAt;
            public DateTime ExpiresAt;
            public int WrongCount;
        }

        // tên tài khoản (chữ thường) -> bản đăng ký đang chờ xác nhận
        private static readonly ConcurrentDictionary<string, PendingReg> _pending =
            new ConcurrentDictionary<string, PendingReg>();

        // ---------- Bước 1: AuthHandler gọi sau khi đã kiểm tra tên, mật khẩu, email ----------
        // Trả về (thành công, thông báo). passwordHash là mật khẩu đã băm BCrypt, không giữ mật khẩu gốc.
        public static async Task<(bool ok, string message)> BeginAsync(ClientSession session, string name, string passwordHash, string email)
        {
            string lower = name.ToLowerInvariant();
            string mail = email.Trim().ToLowerInvariant();

            using (var db = new AppDbContext())
            {
                if (db.Users.Any(u => u.Username.ToLower() == lower))
                    return (false, "Tên tài khoản đã tồn tại!");
                if (db.Users.Any(u => u.Email != null && u.Email.ToLower() == mail))
                    return (false, "Email này đã được dùng cho một tài khoản khác.");
            }

            Cleanup();
            if (_pending.Count >= MaxPending && !_pending.ContainsKey(lower))
                return (false, "Máy chủ đang bận, vui lòng thử lại sau.");

            if (_pending.TryGetValue(lower, out var old) && DateTime.UtcNow - old.SentAt < ResendWait)
            {
                int left = (int)Math.Ceiling((ResendWait - (DateTime.UtcNow - old.SentAt)).TotalSeconds);
                return (false, "Vừa gửi mã rồi. Chờ " + left + " giây để gửi lại.");
            }

            string ipKey = "verify:" + GetIp(session);
            if (_sendLimiter.IsLocked(ipKey, out int wait))
                return (false, "Bạn gửi mã quá nhiều lần. Thử lại sau " + wait + " giây.");
            _sendLimiter.RegisterFailure(ipKey);   // mỗi lần gửi mã đều tính vào giới hạn

            string code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6");
            string body = "Xin chào " + name + ",\n\n"
                        + "Mã xác nhận email đăng ký Battleship của bạn là: " + code + "\n"
                        + "Mã có hiệu lực trong " + CodeMinutes + " phút. Nếu bạn không đăng ký, hãy bỏ qua email này.\n";

            bool sent;
            if (EmailSender.IsConfigured || EmailSender.Override != null)
            {
                sent = await EmailSender.SendAsync(mail, "Battleship: mã xác nhận email", body);
            }
            else if (Environment.GetEnvironmentVariable("PASSWORD_RESET_DEBUG") == "1")
            {
                // Chỉ để chạy thử trên máy mình khi chưa có SMTP: in mã ra cửa sổ Server
                Console.WriteLine("[Verify][DEBUG] Mã đăng ký của '" + name + "' là " + code);
                sent = true;
            }
            else
            {
                Console.WriteLine("[Verify] Chưa cấu hình SMTP (SMTP_USER, SMTP_PASSWORD) nên không gửi được mã.");
                sent = false;
            }

            if (!sent) return (false, "Máy chủ chưa gửi được email. Kiểm tra lại địa chỉ email hoặc thử lại sau.");

            _pending[lower] = new PendingReg
            {
                Username = name,
                PasswordHash = passwordHash,
                Email = mail,
                Code = code,
                SentAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddMinutes(CodeMinutes)
            };
            Console.WriteLine("[Verify] Đã gửi mã xác nhận tới email của '" + name + "'.");
            return (true, "Đã gửi mã xác nhận tới " + MaskEmail(mail) + ". Mã có hiệu lực " + CodeMinutes + " phút.");
        }

        // ---------- Bước 2: nhập mã ----------
        public async Task HandleAsync(ClientSession session, Packet packet)
        {
            if (packet.Type != PacketType.VerifyRegisterRequest) return;

            var req = JsonSerializer.Deserialize<VerifyRegisterRequestDto>(packet.Payload);
            string name = (req?.Username ?? "").Trim();
            string lower = name.ToLowerInvariant();
            string code = (req?.Code ?? "").Trim();

            const string bad = "Mã không đúng hoặc đã hết hạn.";

            if (req == null || !_pending.TryGetValue(lower, out var entry) || DateTime.UtcNow > entry.ExpiresAt)
            {
                _pending.TryRemove(lower, out _);
                await SendAsync(session, false, bad);
                return;
            }

            // So sánh với thời gian cố định (không để kẻ xấu đo thời gian mà đoán từng chữ số)
            bool dung = code.Length == entry.Code.Length &&
                        CryptographicOperations.FixedTimeEquals(
                            System.Text.Encoding.UTF8.GetBytes(code),
                            System.Text.Encoding.UTF8.GetBytes(entry.Code));

            if (!dung)
            {
                entry.WrongCount++;
                if (entry.WrongCount >= MaxWrongCodes)
                {
                    _pending.TryRemove(lower, out _);
                    await SendAsync(session, false, "Nhập sai quá nhiều lần. Hãy đăng ký lại để nhận mã mới.");
                }
                else
                {
                    await SendAsync(session, false, bad);
                }
                return;
            }

            // Mã đúng: bây giờ mới tạo tài khoản
            using (var db = new AppDbContext())
            {
                if (db.Users.Any(u => u.Username.ToLower() == lower))
                {
                    _pending.TryRemove(lower, out _);
                    await SendAsync(session, false, "Tên tài khoản đã tồn tại!");
                    return;
                }

                db.Users.Add(new User { Username = entry.Username, Password = entry.PasswordHash, Email = entry.Email });
                try
                {
                    db.SaveChanges();
                }
                catch (DbUpdateException)
                {
                    // 2 người cùng tên trong cùng 1 tích tắc: DB có ràng buộc UNIQUE nên 1 người bị lỗi ở đây
                    _pending.TryRemove(lower, out _);
                    await SendAsync(session, false, "Tên tài khoản đã tồn tại!");
                    return;
                }
            }

            _pending.TryRemove(lower, out _);   // mã chỉ dùng được một lần
            Console.WriteLine("[Verify] Đã xác nhận email và tạo tài khoản '" + entry.Username + "'.");
            await SendAsync(session, true, "Xác nhận thành công! Tài khoản đã được tạo.");
        }

        // Dọn các bản chờ đã hết hạn
        private static void Cleanup()
        {
            var now = DateTime.UtcNow;
            foreach (var kv in _pending.Where(k => now > k.Value.ExpiresAt).ToList())
                _pending.TryRemove(kv.Key, out _);
        }

        // abc@gmail.com -> a**@gmail.com (không hiện đủ email trong thông báo)
        private static string MaskEmail(string mail)
        {
            int at = mail.IndexOf('@');
            if (at <= 1) return mail;
            return mail.Substring(0, 1) + new string('*', Math.Min(at - 1, 6)) + mail.Substring(at);
        }

        private static string GetIp(ClientSession session)
        {
            try
            {
                var ep = session.Client.Client.RemoteEndPoint as IPEndPoint;
                return ep?.Address.ToString() ?? "unknown";
            }
            catch
            {
                return "unknown";
            }
        }

        private static Task SendAsync(ClientSession session, bool ok, string message)
        {
            var res = new VerifyRegisterResponseDto { Success = ok, Message = message };
            return session.SendAsync(new Packet { Type = PacketType.VerifyRegisterResponse, Payload = JsonSerializer.Serialize(res) });
        }
    }
}
