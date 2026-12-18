# NT106_Proj: Battleship Multiplayer

Đồ án môn **Lập trình mạng căn bản (NT106.R11)** — Khoa Mạng máy tính và Truyền thông, Trường Đại học Công nghệ Thông tin (UIT – ĐHQG-HCM).  
Giảng viên hướng dẫn: **Trần Hồng Nghi**.  
Trò chơi bắn tàu (Battleship) đối kháng hai người chơi qua mạng, **tự thiết kế và cài đặt tầng giao thức trên TCP thuần** bằng C# .NET 8 và Windows Forms.

| Thành viên | MSSV | Phụ trách chính |
|---|---|---|
| **Nguyễn Minh Hoàng** (Nhóm trưởng) | 24520557 | Giao thức mạng, bắt tay, AES-128, BCrypt & chống dò mật khẩu, ghép trận, Supabase & REST, đo tải & tối ưu, kết nối lại bằng token, đóng gói, tích hợp |
| **Nguyễn Anh Dũng** | 25520362 | Giao diện WinForms (Retro/CRT), tài khoản, quên mật khẩu, sảnh, chat, bảng xếp hạng, bàn cờ & trận đấu phía Client, màn hình nhập địa chỉ tunnel (Pinggy), kiểm thử Wireshark |
| **Nguyễn Hiệp Đức** | 23520308 | Phiên kết nối, quản lý phòng & Kick, luật trận phía Server, đồng hồ lượt, heartbeat, hàng gửi riêng 1.000 gói, kiểm thử ngắt kết nối WinForms |

---

## 1. Kiến trúc hệ thống

```mermaid
flowchart LR
    C["Client WinForms<br/>NetworkManager"] -- "TCP + AES-128-CBC<br/>cổng 8000" --> S["Server (.NET 8)<br/>TcpServer → PacketRouter → Handler"]
    S -- "EF Core" --> DB[("PostgreSQL<br/>Supabase")]
    S -. "EF Core (dự phòng offline)" .-> LT[("SQLite<br/>battleship.db")]
    S -. "SMTP STARTTLS (587)" .-> GM["Gmail SMTP<br/>(OTP đăng ký / quên MK)"]
    C -. "HTTPS (dự phòng chỉ đọc)<br/>view leaderboard" .-> R["REST (PostgREST)"]
    R --> DB
```

- **Khung gói tin:** `[4 byte độ dài (Big-Endian)][IV 16 byte + AES-128-CBC(JSON{Type, Payload})]`.
- **Bắt tay (Handshake):** Kiểm tra phiên bản giao thức ngay khi mở kết nối TCP.
- **Server-Authoritative:** Server giữ toàn bộ đội hình hai bên và phán quyết trúng/hụt/chìm/đổi lượt/thắng thua; Client không biết vị trí tàu đối thủ.
- **Độ tin cậy & chịu tải:** Mỗi phiên có hàng gửi riêng (`BoundedChannel` tối đa 1.000 gói), heartbeat `Ping`/`Pong` (5 s / 15 s), kết nối lại giữa trận bằng `ResumeToken` dùng một lần (giữ ván 15 s), và giới hạn số tác vụ băm BCrypt đồng thời bằng `SemaphoreSlim`.

### Cấu trúc thư mục
| Thư mục | Nội dung |
|---|---|
| `Battleship.Shared/` | Giao thức dùng chung: `PacketType`, DTOs, `PacketFraming`, `HandshakeHelper`, `CryptoHelper` |
| `Battleship.Server/` | `TcpServer`, `ClientSession` (SendQueue + Heartbeat), `PacketRouter`, Handlers (Auth, PasswordReset, Room, Chat, Matchmaking, Friend), `RoomManager`, `PlayerBoard`, EF Core |
| `Battleship.Client/` | Giao diện WinForms (phong cách Retro/CRT), `NetworkManager`, bàn cờ GDI+ `DoubleBuffered`, `ResponsiveScaler`, màn hình cấu hình Pinggy/LOCAL |
| `publish/` | Bản đóng gói sẵn `win-x64` (`--self-contained`), kèm tệp `.bat` chạy nhanh |
| `docs/` | Cấu hình SQL Supabase (`supabase_setup.sql`), script kiểm tra demo, tài liệu & slide |

---

## 2. Hướng dẫn cài đặt và chạy

### Cách 1: Chạy từ bản đóng gói sẵn (không cần cài .NET)
Bản phát hành `win-x64` trong thư mục `publish/` (đóng gói bằng `dotnet publish -c Release -r win-x64 --self-contained`) chạy trực tiếp trên Windows 64-bit:
- `publish\Chay_Server_SQLite.bat`: chạy Server dùng SQLite cục bộ (`battleship.db`), cổng `8000`.
- `publish\Chay_Server_Supabase.bat`: chạy Server kết nối Supabase PostgreSQL (đọc biến môi trường).
- `publish\Chay_Client.bat`: mở ứng dụng Client WinForms.

### Cách 2: Biên dịch và chạy từ mã nguồn
**Yêu cầu:** Windows, **.NET 8 SDK** (`dotnet --version`).

```powershell
git clone https://github.com/h2okisme57/NT106_Proj.git
cd NT106_Proj
dotnet build BattleshipNetwork.slnx
```

**Chạy Server (Terminal 1):**
- *Chế độ SQLite (offline, mặc định):*
  ```powershell
  $env:BATTLESHIP_DB = "sqlite"
  dotnet run --project Battleship.Server
  ```
- *Chế độ Supabase (cloud) + Gmail SMTP (OTP thật):*
  ```powershell
  $env:BATTLESHIP_DB = "supabase"
  $env:SUPABASE_DB_CONNECTION = "Host=...;Port=5432;Database=postgres;Username=...;Password=...;SSL Mode=Require;Trust Server Certificate=true"
  $env:SMTP_USER = "<email-gui-otp>@gmail.com"
  $env:SMTP_PASSWORD = "<mat-khau-ung-dung-16-ky-tu>"
  dotnet run --project Battleship.Server
  ```
  > **Lưu ý bảo mật:** Tuyệt đối không ghi chuỗi kết nối Supabase hoặc mật khẩu ứng dụng Gmail vào mã nguồn, file `.bat` hay commit lên Git.

**Chạy Client (Terminal 2, mở thêm cửa sổ để có 2 người chơi):**
```powershell
dotnet run --project Battleship.Client
```

### Ba chế độ kết nối mạng
1. **Một máy (Local):** Chạy Server, mở 2 cửa sổ Client và bấm **LOCAL (8000)** để nối `127.0.0.1:8000`.
2. **Cùng mạng LAN:** Máy 1 chạy Server; máy 2 mở Client, nhập địa chỉ IP nội bộ máy 1 và cổng `8000`.
3. **Hai máy khác mạng qua Internet (Pinggy TCP Tunnel):**
   - Máy 1 chạy Server (Supabase hoặc SQLite) và mở tunnel ở Terminal 2 (dùng sẵn `ssh` trên Windows, không cần cài app hay thẻ):
     ```powershell
     ssh -p 443 -R0:localhost:8000 tcp@a.pinggy.io
     ```
     *(Hỏi mật khẩu thì bấm Enter bỏ trống.)*
   - Ghi lại địa chỉ `tcp://<host>:<cổng>` (máy 1 vẫn có thể chơi bằng nút **LOCAL (8000)**).
   - Máy 2 chạy Client, dán nguyên địa chỉ `tcp://<host>:<cổng>` rồi kết nối.

---

## 3. Tính năng đã hoàn thành (33 / 34 hạng mục)

| Nhóm | Tính năng | Trạng thái |
|---|---|---|
| Tài khoản | Đăng ký có xác nhận email OTP, đăng nhập (BCrypt, khóa 60s khi sai 5 lần), Online/Offline | Hoàn thành |
| Tài khoản | Quên mật khẩu qua Gmail SMTP (mã OTP 6 số, hiệu lực 10 phút) & Đăng xuất | Hoàn thành |
| Phòng & Ghép trận | Tạo/vào/rời phòng bằng ID, chủ phòng Kick thành viên, ghép trận ngẫu nhiên có vé | Hoàn thành |
| Giao tiếp | Chat sảnh (chống giả mạo tên người gửi) và Chat trong trận | Hoàn thành |
| Trận đấu | Bàn 10×10 (5 tàu: 5, 4, 3, 3, 2), đặt/xoay tàu, bắn theo lượt, đồng hồ 30 giây | Hoàn thành |
| Độ tin cậy | Heartbeat `Ping`/`Pong` (5 s / 15 s), kết nối lại giữa trận bằng `ResumeToken` (15 s, gửi bù phát lỡ) | Hoàn thành |
| Hiệu năng | Hàng gửi riêng 1.000 gói (`BoundedChannel`), giới hạn BCrypt theo số nhân CPU (đo 200 Client: trung vị giảm ~55%, CPU giảm ~33%) | Hoàn thành |
| Thống kê & CSDL | Lưu `Matches`, `MatchDetails`, cập nhật `Wins`/`Losses`/`Score`; bảng xếp hạng qua Server + dự phòng REST Supabase | Hoàn thành |
| Bảo mật | AES-128-CBC (IV ngẫu nhiên mỗi gói), BCrypt, Rate Limiter, chặn gói chưa xác thực, phân quyền RLS (401) | Hoàn thành |
| Triển khai | Đóng gói `win-x64` self-contained, kiểm thử 2 máy khác mạng (WiFi & 4G) qua Pinggy TCP Tunnel | Hoàn thành |

*(Hạng mục duy nhất không triển khai: hiệu ứng sương mù — chủ động bỏ để giữ trực quan các ô đã bắn trượt; tàu đối phương vẫn hoàn toàn ẩn và Server chỉ báo trúng/hụt.)*

---

## 4. Vòng đời trận đấu (State Machine)

```mermaid
stateDiagram-v2
    [*] --> WaitingForPlayers: Chủ phòng tạo phòng
    WaitingForPlayers --> PlacementPhase: Người chơi thứ 2 vào phòng
    PlacementPhase --> ReadyCheck: Nhận PlaceShipsRequest hợp lệ (đủ 5 tàu)
    ReadyCheck --> TurnBasedPlay: Cả hai gửi PlayerReady (GameStart)

    state TurnBasedPlay {
        [*] --> ActiveTurn
        ActiveTurn --> ActiveTurn: Trúng / Chìm (giữ lượt, đặt lại 30s)
        ActiveTurn --> ActiveTurn: Hụt / Hết 30s (đổi lượt)
    }

    TurnBasedPlay --> ReconnectWait: Một bên mất kết nối (tạm dừng, giữ ván 15s)
    ReconnectWait --> TurnBasedPlay: Nối lại bằng ResumeToken (gửi bù phát lỡ)
    ReconnectWait --> GameOver: Quá 15s không nối lại
    TurnBasedPlay --> GameOver: Chìm tàu cuối hoặc bỏ cuộc
    GameOver --> [*]: Lưu Matches, MatchDetails, cập nhật Users
```

---

## 5. Bảo mật & Hạn chế đã biết

| Lớp | Biện pháp |
|---|---|
| Đường truyền | AES-128-CBC với IV ngẫu nhiên cho từng gói (đã kiểm chứng bằng Wireshark trên cổng 8000) |
| Mật khẩu | BCrypt có salt (`$2a$11$...`), chạy băm giả chống dò tên tài khoản |
| Chống dò & spam | Khóa 60s sau 5 lần đăng nhập sai (theo IP và tên); giới hạn 5 lần đăng ký/10 phút/IP; OTP hết hạn sau 10 phút, sai 5 lần hủy |
| Phiên & Dữ liệu | Router chặn mọi gói cần xác thực khi chưa đăng nhập; một tài khoản một phiên; Supabase khóa quyền đọc trực tiếp bảng gốc (HTTP 401), chỉ mở view `leaderboard` |

**Hạn chế:** Khóa AES cố định trong ứng dụng (chưa dùng TLS); trạng thái phòng và token lưu trong bộ nhớ trên một Server đơn lẻ; khi hộp thông báo thắng/thua để mở quá 15 giây thì Server ngắt theo heartbeat trong khi giao diện Client vẫn hiện như đang đăng nhập.

---

## 6. Xử lý sự cố thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| Client báo không kết nối được máy chủ | Chạy Server trước rồi mới mở Client; kiểm tra đúng địa chỉ/cổng Pinggy |
| Server báo cổng 8000 đang bận | Đóng tiến trình `Battleship.Server` cũ rồi chạy lại |
| Không kết nối được Supabase (mất mạng / chặn cổng 5432) | Chuyển sang chạy `Chay_Server_SQLite.bat` (hoặc đặt `$env:BATTLESHIP_DB = "sqlite"`) |
| Không gửi được OTP qua Gmail | Kiểm tra đã đặt `SMTP_USER` và `SMTP_PASSWORD` (App Password 16 ký tự, không phải mật khẩu đăng nhập Gmail) |
