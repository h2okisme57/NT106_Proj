using System.Collections.Generic;

namespace Battleship.Shared;

// Kết nối lại giữa trận bằng token (mục 4.9).
// Mất mạng giữa trận: Server giữ ván 15 giây. Client mở kết nối mới, bắt tay, rồi gửi gói này.

public class ReconnectRequestDto
{
    public string Username { get; set; } = string.Empty;
    public string ResumeToken { get; set; } = string.Empty;

    // Số phát bắn hợp lệ Client đã xử lý. Server chỉ gửi bù các phát sau số này.
    public int ShotsReceived { get; set; }
}

public class ReconnectResponseDto
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string RoomId { get; set; } = string.Empty;

    // Token mới (token cũ chỉ dùng được một lần).
    public string NewResumeToken { get; set; } = string.Empty;

    public string CurrentTurnUsername { get; set; } = string.Empty;
    public int TimeLimitSeconds { get; set; } = 30;

    // Các phát bắn Client bị lỡ, theo đúng thứ tự.
    public List<ShotResultDto> MissedShots { get; set; } = new();
}

// Server tự đổi token nối lại định kỳ cho phiên đang đăng nhập và báo cho Client qua gói này (ResumeTokenUpdate).
public class ResumeTokenUpdateDto
{
    public string ResumeToken { get; set; } = string.Empty;
}

// Gửi cho người còn lại: đối thủ đang nối lại (OpponentReconnecting) hoặc đã nối lại (OpponentReconnected).
public class OpponentReconnectDto
{
    public string RoomId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public int GraceSeconds { get; set; } = 15;
}
