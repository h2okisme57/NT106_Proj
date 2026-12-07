using System;
using System.Security.Cryptography;
using System.Text;

namespace Battleship.Server;

// Token nối lại ván (mục 4.9): 128 bit ngẫu nhiên, dùng một lần, chỉ có hiệu lực khi phòng đang chờ người đó.
public static class ResumeTokens
{
    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    // So sánh thời gian cố định để không lộ token qua độ trễ.
    public static bool Matches(string? expected, string? provided)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(provided)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(provided));
    }
}
