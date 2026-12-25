using System;
using System.Security.Cryptography;
using System.Text;

namespace Battleship.Server;

// Token nối lại ván (mục 4.9): 128 bit ngẫu nhiên, dùng một lần, chỉ có hiệu lực khi phòng đang chờ người đó.
public static class ResumeTokens
{
    // Hạn dùng token (mặc định 10 phút, đổi bằng biến môi trường BATTLESHIP_RESUME_TOKEN_SECONDS).
    // Tính từ lúc cấp/đổi token, hoặc từ lần Client còn sống gần nhất (Pong) nếu muộn hơn,
    // để ván dài hơn 10 phút vẫn nối lại được; chỉ token của phiên đã "chết" quá lâu mới hết hạn.
    public static TimeSpan Lifetime { get; set; } = ReadLifetime();

    private static TimeSpan ReadLifetime()
    {
        var raw = Environment.GetEnvironmentVariable("BATTLESHIP_RESUME_TOKEN_SECONDS");
        return int.TryParse(raw, out int sec) && sec > 0 ? TimeSpan.FromSeconds(sec) : TimeSpan.FromMinutes(10);
    }

    // Chu kỳ xoay token cho phiên đang đăng nhập (mặc định 5 phút, đổi bằng BATTLESHIP_RESUME_ROTATE_SECONDS).
    // Luôn nhỏ hơn Lifetime; nếu cấu hình lớn hơn hoặc bằng thì ép về một nửa Lifetime.
    public static TimeSpan RotateInterval { get; set; } = ReadRotateInterval();

    private static TimeSpan ReadRotateInterval()
    {
        var raw = Environment.GetEnvironmentVariable("BATTLESHIP_RESUME_ROTATE_SECONDS");
        var v = int.TryParse(raw, out int sec) && sec > 0 ? TimeSpan.FromSeconds(sec) : TimeSpan.FromMinutes(5);
        return v < Lifetime ? v : TimeSpan.FromTicks(Lifetime.Ticks / 2);
    }

    public static bool ShouldRotate(ClientSession s, DateTime? nowUtc = null)
        => s.IsLoggedIn && !string.IsNullOrEmpty(s.ResumeToken)
           && (nowUtc ?? DateTime.UtcNow) - s.ResumeTokenIssuedUtc > RotateInterval;

    // Xoay token: token cũ còn dùng được thêm Lifetime (xem Matches(session, ...)), token mới có hiệu lực ngay.
    public static string Rotate(ClientSession s)
        => s.RotateResumeToken(NewToken(), Lifetime);

    // Token đang dùng, hoặc token ngay trước đó nếu còn trong ngưỡng chờ Client nhận bản cập nhật.
    public static bool Matches(ClientSession s, string? provided, DateTime? nowUtc = null)
    {
        if (Matches(s.ResumeToken, provided)) return true;
        return s.PreviousResumeToken != null
               && (nowUtc ?? DateTime.UtcNow) <= s.PreviousResumeValidUntilUtc
               && Matches(s.PreviousResumeToken, provided);
    }

    public static bool IsExpired(ClientSession s, DateTime? nowUtc = null)
    {
        var last = s.ResumeTokenIssuedUtc > s.LastPongUtc ? s.ResumeTokenIssuedUtc : s.LastPongUtc;
        return (nowUtc ?? DateTime.UtcNow) - last > Lifetime;
    }

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    // So sánh thời gian cố định để không lộ token qua độ trễ.
    public static bool Matches(string? expected, string? provided)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(provided)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(provided));
    }
}
