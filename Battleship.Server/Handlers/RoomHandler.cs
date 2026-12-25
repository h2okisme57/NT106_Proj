
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Battleship.Shared;

namespace Battleship.Server.Handlers
{
    public class RoomHandler : IPacketHandler
    {
        private readonly RoomManager _roomManager;
        private readonly PacketRouter _router;

        // Thời gian tối đa cho mỗi lượt đánh.
        public const int TurnTimeLimitSeconds = 30;

        // Mục 4.9: mất mạng giữa trận thì giữ ván chừng này giây để người chơi nối lại bằng token.
        public const int ReconnectGraceSeconds = 15;

        public RoomHandler(RoomManager roomManager, PacketRouter router)
        {
            _roomManager = roomManager;
            _router = router;
        }

        // ============================================================
        // 1. ĐIỀU PHỐI GÓI TIN
        // ============================================================

        public async Task HandleAsync(ClientSession session, Packet packet)
        {
            switch (packet.Type)
            {
                case PacketType.GetRoomListRequest:
                    await HandleGetRoomListAsync(session);
                    break;

                case PacketType.CreateRoomRequest:
                    await HandleCreateRoomAsync(session, packet);
                    break;

                case PacketType.JoinRoomRequest:
                    await HandleJoinRoomAsync(session, packet);
                    break;

                case PacketType.LeaveRoom:
                    await HandleLeaveRoomAsync(session, packet);
                    break;

                case PacketType.KickPlayerRequest:
                    await HandleKickPlayerAsync(session, packet);
                    break;

                case PacketType.PlaceShipsRequest:
                    await HandlePlaceShipsAsync(session, packet);
                    break;

                case PacketType.PlayerReady:
                    await HandlePlayerReadyAsync(session, packet);
                    break;

                case PacketType.FireShotRequest:
                    await HandleFireShotAsync(session, packet);
                    break;

                case PacketType.ReconnectRequest:
                    await HandleReconnectAsync(session, packet);
                    break;

                default:
                    Console.WriteLine(
                        $"[RoomHandler] Không hỗ trợ gói tin: {packet.Type}");
                    break;
            }
        }

        // ============================================================
        // 2. LẤY DANH SÁCH PHÒNG
        // ============================================================

        private async Task HandleGetRoomListAsync(ClientSession session)
        {
            var rooms = _roomManager.GetAllRooms()
                .Select(ToRoomInfoDto)
                .ToList();

            await session.SendAsync(
                Packet.Create(
                    PacketType.GetRoomListResponse,
                    new RoomListResponseDto
                    {
                        Rooms = rooms
                    }));
        }

        // ============================================================
        // 3. TẠO PHÒNG
        // ============================================================

        private async Task HandleCreateRoomAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<CreateRoomDto>();

            string roomId =
                dto != null && !string.IsNullOrWhiteSpace(dto.RoomId)
                    ? dto.RoomId
                    : Guid.NewGuid().ToString("N")
                        .Substring(0, 6).ToUpper();

            var room = _roomManager.CreateRoom(roomId, session);

            await session.SendAsync(
                Packet.Create(
                    PacketType.RoomUpdate,
                    new RoomUpdateDto
                    {
                        Room = room != null
                            ? ToRoomInfoDto(room)
                            : null!
                    }));
        }

        // ============================================================
        // 4. THAM GIA PHÒNG
        // ============================================================

        private async Task HandleJoinRoomAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<JoinRoomDto>();

            if (dto == null ||
                string.IsNullOrWhiteSpace(dto.RoomId))
            {
                await session.SendAsync(
                    Packet.Create(
                        PacketType.JoinRoomResponse,
                        new JoinRoomResponseDto
                        {
                            Success = false,
                            Message = "Thiếu mã phòng."
                        }));

                return;
            }

            bool joined = _roomManager.JoinRoom(
                dto.RoomId,
                session);

            var room = joined
                ? _roomManager.GetRoom(dto.RoomId)
                : null;

            var updateDto = new RoomUpdateDto
            {
                Room = room != null
                    ? ToRoomInfoDto(room)
                    : null!
            };

            await session.SendAsync(
                Packet.Create(
                    PacketType.JoinRoomResponse,
                    new JoinRoomResponseDto
                    {
                        Success = joined && room != null,

                        Message = joined && room != null
                            ? string.Empty
                            : "Không vào được phòng: phòng không tồn tại hoặc đã đầy.",

                        Room = updateDto.Room
                    }));

            // Cập nhật phòng cho Host.
            if (joined && room != null)
            {
                await room.Host.SendAsync(
                    Packet.Create(
                        PacketType.RoomUpdate,
                        updateDto));
            }
        }

        // ============================================================
        // 5. RỜI PHÒNG
        // ============================================================

        private async Task HandleLeaveRoomAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<LeaveRoomDto>();

            if (dto == null ||
                string.IsNullOrWhiteSpace(dto.RoomId))
            {
                return;
            }

            await ProcessPlayerLeaveOrDisconnectAsync(
                session,
                dto.RoomId);
        }

        // ============================================================
        // 6. KICK NGƯỜI CHƠI
        // ============================================================

        private async Task HandleKickPlayerAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<KickPlayerDto>();

            if (dto == null ||
                string.IsNullOrWhiteSpace(dto.RoomId))
            {
                return;
            }

            var room = _roomManager.GetRoom(dto.RoomId);

            if (room == null || room.Player2 == null)
                return;

            var kickedPlayer = room.Player2;

            bool kicked = _roomManager.KickPlayer(
                dto.RoomId,
                session,
                kickedPlayer);

            if (!kicked)
                return;

            // Thông báo người bị Kick.
            await kickedPlayer.SendAsync(
                Packet.Create(
                    PacketType.KickedFromRoom,
                    new RoomUpdateDto
                    {
                        Room = null!
                    }));

            // Cập nhật lại phòng cho Host.
            await room.Host.SendAsync(
                Packet.Create(
                    PacketType.RoomUpdate,
                    new RoomUpdateDto
                    {
                        Room = ToRoomInfoDto(room)
                    }));
        }

        // ============================================================
        // 7. ĐẶT TÀU
        // ============================================================

        private async Task HandlePlaceShipsAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<PlaceShipsDto>();

            if (dto == null)
                return;

            // Client có thể không gửi RoomId,
            // khi đó tìm phòng theo người gửi.
            var room = !string.IsNullOrWhiteSpace(dto.RoomId)
                ? _roomManager.GetRoom(dto.RoomId)
                : _roomManager.FindRoomBySession(session);

            if (room == null)
                return;

            bool placedOk = false;
            string errorMessage = string.Empty;

            lock (room.RoomLock)
            {
                var board = room.GetBoard(session);

                if (board != null &&
                    (room.State == RoomState.PlacementPhase ||
                     room.State == RoomState.ReadyCheck))
                {
                    placedOk = board.TryPlaceShips(
                        dto.Ships,
                        out errorMessage);

                    if (placedOk)
                    {
                        board.IsReady = false;
                    }
                }
            }

            if (!placedOk)
            {
                Console.WriteLine(
                    $"[TurnEngine] Đặt tàu thất bại: {errorMessage}");
            }

            await Task.CompletedTask;
        }

        // ============================================================
        // 8. READY VÀ BẮT ĐẦU TRẬN ĐẤU
        // ============================================================

        private async Task HandlePlayerReadyAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<PlayerReadyDto>();

            if (dto == null ||
                string.IsNullOrWhiteSpace(dto.RoomId))
            {
                return;
            }

            var room = _roomManager.GetRoom(dto.RoomId);

            if (room == null)
                return;

            bool startMatch = false;
            string firstTurnUsername = string.Empty;

            lock (room.RoomLock)
            {
                if (!room.IsFull || room.Player2 == null)
                    return;

                var board = room.GetBoard(session);

                if (board == null || board.Ships.Count == 0)
                {
                    Console.WriteLine(
                        $"[TurnEngine] {session.SessionId} chưa đặt tàu.");

                    return;
                }

                board.IsReady = dto.IsReady;

                room.State = RoomState.ReadyCheck;

                // Cả hai người chơi Ready thì bắt đầu trận đấu.
                if (room.HostBoard.IsReady &&
                    room.Player2Board.IsReady)
                {
                    room.State = RoomState.TurnBasedPlay;

                    // Host đánh lượt đầu tiên.
                    room.CurrentTurnSessionId = room.Host.SessionId;

                    firstTurnUsername = GetDisplayName(room.Host);

                    startMatch = true;

                    // Khởi động Timer 30 giây đầu tiên.
                    room.StartOrResetTurnTimer(
                        HandleTurnTimeoutAsync,
                        TurnTimeLimitSeconds);
                }
            }

            if (startMatch && room.Player2 != null)
            {
                var startPacket = Packet.Create(
                    PacketType.TurnChange,
                    new TurnChangedDto
                    {
                        RoomId = room.RoomId,
                        CurrentTurnUsername = firstTurnUsername,
                        TimeLimitSeconds = TurnTimeLimitSeconds,
                        Reason = "GameStart"
                    });

                var gameStartPacket = Packet.Create(
                    PacketType.GameStart,
                    new GameStartDto
                    {
                        RoomId = room.RoomId,
                        FirstTurnUsername = firstTurnUsername,
                        TimeLimitSeconds = TurnTimeLimitSeconds
                    });

                await room.Host.SendAsync(gameStartPacket);
                await room.Player2.SendAsync(gameStartPacket);

                await room.Host.SendAsync(startPacket);
                await room.Player2.SendAsync(startPacket);

                Console.WriteLine(
                    $"[TurnEngine] Phòng {room.RoomId} bắt đầu. " +
                    $"Lượt đầu: {firstTurnUsername}");
            }
        }

        // ============================================================
        // 9. XỬ LÝ BẮN (FIRESHOT)
        // ============================================================

        private async Task HandleFireShotAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<FireShotDto>();

            if (dto == null ||
                string.IsNullOrWhiteSpace(dto.RoomId))
            {
                return;
            }

            var room = _roomManager.GetRoom(dto.RoomId);

            if (room == null)
                return;

            // Đối thủ đang rớt mạng, ván tạm dừng: báo cho người bắn (Client gỡ ô đang chờ).
            if (room.IsPaused)
            {
                await session.SendAsync(Packet.Create(
                    PacketType.Error,
                    new ErrorDto { Message = "Đối thủ đang kết nối lại, vui lòng chờ." }));
                return;
            }

            ShotResultDto? shotResult = null;
            TurnChangedDto? turnChanged = null;
            GameOverDto? gameOver = null;

            IReadOnlyList<ShotRecord> shotsSnapshot = Array.Empty<ShotRecord>();

            ClientSession? hostSession = null;
            ClientSession? player2Session = null;

            lock (room.RoomLock)
            {
                // Chỉ được bắn khi trận đấu đang diễn ra.
                if (room.State != RoomState.TurnBasedPlay ||
                    room.Player2 == null ||
                    room.IsPaused)
                {
                    return;
                }

                // Kiểm tra đúng lượt người chơi.
                if (room.CurrentTurnSessionId != session.SessionId)
                {
                    Console.WriteLine(
                        $"[TurnEngine] {session.SessionId} bắn sai lượt.");

                    return;
                }

                var opponent = room.GetOpponent(session);

                var opponentBoard = room.GetOpponentBoard(session);

                if (opponent == null || opponentBoard == null)
                    return;

                hostSession = room.Host;
                player2Session = room.Player2;

                // Xử lý phát bắn.
                var (isValid, isHit, isSunk, sunkShipName) =
                    opponentBoard.ProcessShot(dto.X, dto.Y);

                string shooterName = GetDisplayName(session);

                string opponentName = GetDisplayName(opponent);

                // ----------------------------------------------------
                // 9.1. BẮN KHÔNG HỢP LỆ
                // ----------------------------------------------------

                if (!isValid)
                {
                    shotResult = new ShotResultDto
                    {
                        RoomId = room.RoomId,
                        ShooterUsername = shooterName,
                        X = dto.X,
                        Y = dto.Y,
                        IsValid = false,
                        IsHit = false,
                        IsSunk = false,
                        NextTurnUsername = shooterName
                    };
                }
                else
                {
                    // Ghi nhận lịch sử phát bắn hợp lệ (Mục 4.5).
                    room.ShotHistory.Add(
                        new ShotRecord(
                            shooterName,
                            dto.X,
                            dto.Y,
                            isHit,
                            DateTime.UtcNow));

                    // ------------------------------------------------
                    // 9.2. BẮN TRÚNG
                    // ------------------------------------------------

                    if (isHit)
                    {
                        // Kiểm tra toàn bộ tàu đối phương đã chìm chưa.
                        if (opponentBoard.AllShipsSunk)
                        {
                            // Dừng Timer và kết thúc trận đấu.
                            room.StopTurnTimer();

                            room.State = RoomState.GameOver;

                            room.CurrentTurnSessionId = null;

                            shotsSnapshot = room.ShotHistory.ToList();

                            shotResult = new ShotResultDto
                            {
                                RoomId = room.RoomId,
                                ShooterUsername = shooterName,
                                X = dto.X,
                                Y = dto.Y,
                                IsValid = true,
                                IsHit = true,
                                IsSunk = isSunk,
                                SunkShipName = sunkShipName,
                                NextTurnUsername = string.Empty
                            };

                            gameOver = new GameOverDto
                            {
                                RoomId = room.RoomId,
                                WinnerUsername = shooterName,
                                LoserUsername = opponentName,
                                Reason = "AllShipsSunk"
                            };
                        }
                        else
                        {
                            // Bắn trúng nhưng chưa chìm hết tàu:
                            // Giữ nguyên lượt cho người vừa bắn.
                            room.StartOrResetTurnTimer(
                                HandleTurnTimeoutAsync,
                                TurnTimeLimitSeconds);

                            shotResult = new ShotResultDto
                            {
                                RoomId = room.RoomId,
                                ShooterUsername = shooterName,
                                X = dto.X,
                                Y = dto.Y,
                                IsValid = true,
                                IsHit = true,
                                IsSunk = isSunk,
                                SunkShipName = sunkShipName,
                                NextTurnUsername = shooterName
                            };
                        }
                    }

                    // ------------------------------------------------
                    // 9.3. BẮN HỤT
                    // ------------------------------------------------

                    else
                    {
                        // Chuyển lượt sang đối thủ.
                        room.CurrentTurnSessionId = opponent.SessionId;

                        // Đặt lại Timer 30 giây.
                        room.StartOrResetTurnTimer(
                            HandleTurnTimeoutAsync,
                            TurnTimeLimitSeconds);

                        shotResult = new ShotResultDto
                        {
                            RoomId = room.RoomId,
                            ShooterUsername = shooterName,
                            X = dto.X,
                            Y = dto.Y,
                            IsValid = true,
                            IsHit = false,
                            IsSunk = false,
                            NextTurnUsername = opponentName
                        };

                        turnChanged = new TurnChangedDto
                        {
                            RoomId = room.RoomId,
                            CurrentTurnUsername = opponentName,
                            TimeLimitSeconds = TurnTimeLimitSeconds,
                            Reason = "Miss"
                        };
                    }

                    // Lưu kết quả để gửi bù nếu có người rớt mạng (mục 4.9).
                    if (shotResult != null)
                        room.ShotResults.Add(shotResult);
                }
            }

            // --------------------------------------------------------
            // 9.4. BÁO KẾT QUẢ BẮN KHÔNG HỢP LỆ
            // --------------------------------------------------------

            if (shotResult != null && !shotResult.IsValid)
            {
                await session.SendAsync(
                    Packet.Create(
                        PacketType.ShotResult,
                        shotResult));

                return;
            }

            // --------------------------------------------------------
            // 9.5. GỬI KẾT QUẢ BẮN CHO HAI NGƯỜI
            // --------------------------------------------------------

            if (shotResult != null &&
                hostSession != null &&
                player2Session != null)
            {
                var shotPacket = Packet.Create(
                    PacketType.ShotResult,
                    shotResult);

                await hostSession.SendAsync(shotPacket);
                await player2Session.SendAsync(shotPacket);
            }

            // --------------------------------------------------------
            // 9.6. THÔNG BÁO ĐỔI LƯỢT DO BẮN HỤT
            // --------------------------------------------------------

            if (turnChanged != null &&
                hostSession != null &&
                player2Session != null)
            {
                var turnPacket = Packet.Create(
                    PacketType.TurnChange,
                    turnChanged);

                await hostSession.SendAsync(turnPacket);
                await player2Session.SendAsync(turnPacket);
            }

            // --------------------------------------------------------
            // 9.7. KẾT THÚC TRẬN ĐẤU
            // --------------------------------------------------------

            if (gameOver != null &&
                hostSession != null &&
                player2Session != null)
            {
                var overPacket = Packet.Create(
                    PacketType.GameOver,
                    gameOver);

                await hostSession.SendAsync(overPacket);
                await player2Session.SendAsync(overPacket);

                Console.WriteLine(
                    $"[TurnEngine] Phòng {room.RoomId} kết thúc. " +
                    $"Người thắng: {gameOver.WinnerUsername}");

                // Gọi sự kiện lưu lịch sử trận đấu
                // kèm danh sách phát bắn.
                await _roomManager.RaiseMatchFinishedAsync(
                    gameOver,
                    shotsSnapshot);
            }
        }

        // ============================================================
        // 10. XỬ LÝ TIMEOUT 30 GIÂY
        // ============================================================

        private async Task HandleTurnTimeoutAsync(GameRoom room, int expectedVersion)
        {
            TurnChangedDto? turnChanged = null;

            ClientSession? hostSession = null;
            ClientSession? player2Session = null;

            lock (room.RoomLock)
            {
                if (!room.IsTurnVersionCurrent(expectedVersion) ||
                    room.State != RoomState.TurnBasedPlay ||
                    room.Player2 == null ||
                    room.IsPaused)
                {
                    return;
                }

                // Xác định người chơi tiếp theo.
                var nextPlayer =
                    room.CurrentTurnSessionId == room.Host.SessionId
                        ? room.Player2
                        : room.Host;

                room.CurrentTurnSessionId = nextPlayer.SessionId;

                string nextTurnName = GetDisplayName(nextPlayer);

                hostSession = room.Host;
                player2Session = room.Player2;

                turnChanged = new TurnChangedDto
                {
                    RoomId = room.RoomId,
                    CurrentTurnUsername = nextTurnName,
                    TimeLimitSeconds = TurnTimeLimitSeconds,
                    Reason = "Timeout"
                };

                // Khởi động Timer mới cho người tiếp theo.
                room.StartOrResetTurnTimer(
                    HandleTurnTimeoutAsync,
                    TurnTimeLimitSeconds);
            }

            if (turnChanged != null &&
                hostSession != null &&
                player2Session != null)
            {
                var timeoutPacket = Packet.Create(
                    PacketType.TurnChange,
                    turnChanged);

                await hostSession.SendAsync(timeoutPacket);
                await player2Session.SendAsync(timeoutPacket);

                Console.WriteLine(
                    $"[TurnTimer] Phòng {room.RoomId} hết 30 giây. " +
                    $"Chuyển lượt: {turnChanged.CurrentTurnUsername}");
            }
        }

        // ============================================================
        // 11. XỬ LÝ KHI CLIENT MẤT KẾT NỐI
        // ============================================================

        // Hàm này cần được gọi từ TCP Server khi Client disconnect.
        // Mục 4.9: rớt mạng giữa trận thì KHÔNG xử thua ngay. Giữ ván ReconnectGraceSeconds giây,
        // nếu người đó nối lại bằng token thì chơi tiếp, hết hạn mới xử thắng cho đối thủ.
        public async Task HandleSessionDisconnectedAsync(
            ClientSession session)
        {
            var room = _roomManager.FindRoomBySession(session);

            if (room == null)
                return;

            ClientSession? opponent = null;
            CancellationToken graceToken = default;
            bool startGrace = false;
            bool abortRoom = false;

            lock (room.RoomLock)
            {
                if (room.State == RoomState.TurnBasedPlay &&
                    !string.IsNullOrEmpty(session.ResumeToken))
                {
                    if (!room.IsPaused)
                    {
                        opponent = room.GetOpponent(session);

                        if (opponent != null)
                        {
                            room.StopTurnTimer();
                            graceToken = room.PauseForReconnect(session.SessionId);
                            startGrace = true;
                        }
                    }
                    else if (room.PausedSessionId != session.SessionId)
                    {
                        // Người còn lại cũng rớt mạng khi ván đang tạm dừng: hủy ván, không tính thắng thua.
                        room.CancelGrace();
                        room.StopTurnTimer();
                        room.State = RoomState.GameOver;
                        room.CurrentTurnSessionId = null;
                        abortRoom = true;
                    }
                }
            }

            if (startGrace && opponent != null)
            {
                Console.WriteLine(
                    $"[Reconnect] {GetDisplayName(session)} rớt mạng giữa trận ở phòng {room.RoomId}. " +
                    $"Giữ ván {ReconnectGraceSeconds} giây.");

                await opponent.SendAsync(
                    Packet.Create(
                        PacketType.OpponentReconnecting,
                        new OpponentReconnectDto
                        {
                            RoomId = room.RoomId,
                            Username = GetDisplayName(session),
                            GraceSeconds = ReconnectGraceSeconds
                        }));

                _ = ForfeitAfterGraceAsync(room, session, graceToken);
                return;
            }

            if (abortRoom)
            {
                _roomManager.RemoveRoom(room.RoomId);

                Console.WriteLine(
                    $"[Reconnect] Cả hai người chơi cùng rớt mạng. Hủy phòng {room.RoomId}, không tính thắng thua.");
                return;
            }

            await ProcessPlayerLeaveOrDisconnectAsync(
                session,
                room.RoomId);
        }

        // Hết hạn giữ ván mà người đó chưa nối lại thì xử thắng cho đối thủ như trước.
        private async Task ForfeitAfterGraceAsync(
            GameRoom room,
            ClientSession session,
            CancellationToken token)
        {
            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(ReconnectGraceSeconds),
                    token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            lock (room.RoomLock)
            {
                if (token.IsCancellationRequested ||
                    room.PausedSessionId != session.SessionId)
                {
                    return;
                }

                room.CancelGrace();
            }

            Console.WriteLine(
                $"[Reconnect] Hết {ReconnectGraceSeconds} giây, {GetDisplayName(session)} chưa nối lại. Xử thua.");

            await ProcessPlayerLeaveOrDisconnectAsync(
                session,
                room.RoomId);
        }

        // ============================================================
        // 11b. NỐI LẠI VÁN BẰNG TOKEN (MỤC 4.9)
        // ============================================================

        private async Task HandleReconnectAsync(
            ClientSession session,
            Packet packet)
        {
            var dto = packet.DeserializePayload<ReconnectRequestDto>();

            async Task FailAsync(string message)
            {
                Console.WriteLine($"[Reconnect] Từ chối: {message}");
                await session.SendAsync(Packet.Create(
                    PacketType.ReconnectResponse,
                    new ReconnectResponseDto { Success = false, Message = message }));
            }

            if (dto == null ||
                string.IsNullOrWhiteSpace(dto.Username) ||
                string.IsNullOrWhiteSpace(dto.ResumeToken))
            {
                await FailAsync("Yêu cầu nối lại không hợp lệ.");
                return;
            }

            if (session.IsLoggedIn)
            {
                await FailAsync("Phiên này đã đăng nhập.");
                return;
            }

            // Tìm phòng đang chờ đúng người này.
            GameRoom? room = _roomManager.GetAllRooms().FirstOrDefault(r =>
            {
                var paused = r.PausedSessionId;
                if (paused == null) return false;

                var slot = r.Host.SessionId == paused ? r.Host : r.Player2;
                return slot != null &&
                       string.Equals(slot.Username, dto.Username.Trim(), StringComparison.OrdinalIgnoreCase);
            });

            if (room == null)
            {
                await FailAsync("Không có ván nào đang chờ bạn nối lại (có thể đã quá hạn).");
                return;
            }

            ReconnectResponseDto? response = null;
            ClientSession? opponent = null;
            string failMessage = "";

            lock (room.RoomLock)
            {
                var pausedId = room.PausedSessionId;
                var oldSession = pausedId == null
                    ? null
                    : (room.Host.SessionId == pausedId ? room.Host : room.Player2);

                if (oldSession == null ||
                    room.State != RoomState.TurnBasedPlay)
                {
                    failMessage = "Ván đã kết thúc.";
                }
                else if (!ResumeTokens.Matches(oldSession, dto.ResumeToken) ||
                         !string.Equals(oldSession.Username, dto.Username.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    failMessage = "Token nối lại không đúng.";
                }
                else if (ResumeTokens.IsExpired(oldSession))
                {
                    oldSession.ResumeToken = null;   // hết hạn thì vô hiệu luôn
                    failMessage = "Token nối lại đã hết hạn.";
                }
                else if (!OnlineUsers.TryLogin(oldSession.Username!, session))
                {
                    failMessage = "Tài khoản này đang được đăng nhập ở nơi khác.";
                }
                else
                {
                    string newToken = ResumeTokens.NewToken();

                    session.UserId = oldSession.UserId;
                    session.Username = oldSession.Username;
                    session.IsLoggedIn = true;
                    session.ResumeToken = newToken;
                    oldSession.ResumeToken = null;   // token cũ chỉ dùng được một lần

                    room.CancelGrace();
                    room.ReplaceSession(oldSession.SessionId, session);

                    // Lượt hiện tại tính lại đủ thời gian.
                    room.StartOrResetTurnTimer(
                        HandleTurnTimeoutAsync,
                        TurnTimeLimitSeconds);

                    int received = Math.Max(0, dto.ShotsReceived);
                    var missed = room.ShotResults.Skip(received).ToList();

                    string currentTurn = room.CurrentTurnSessionId == room.Host.SessionId
                        ? GetDisplayName(room.Host)
                        : GetDisplayName(room.Player2!);

                    opponent = room.GetOpponent(session);

                    response = new ReconnectResponseDto
                    {
                        Success = true,
                        Message = "Đã nối lại ván.",
                        RoomId = room.RoomId,
                        NewResumeToken = newToken,
                        CurrentTurnUsername = currentTurn,
                        TimeLimitSeconds = TurnTimeLimitSeconds,
                        MissedShots = missed
                    };
                }
            }

            if (response == null)
            {
                await FailAsync(failMessage);
                return;
            }

            Console.WriteLine(
                $"[Reconnect] {session.Username} đã nối lại phòng {room.RoomId}, gửi bù {response.MissedShots.Count} phát bắn.");

            await session.SendAsync(Packet.Create(PacketType.ReconnectResponse, response));

            // Gửi bù các phát bắn bị lỡ, rồi báo lượt hiện tại.
            foreach (var shot in response.MissedShots)
            {
                await session.SendAsync(Packet.Create(PacketType.ShotResult, shot));
            }

            var turnPacket = Packet.Create(
                PacketType.TurnChange,
                new TurnChangedDto
                {
                    RoomId = room.RoomId,
                    CurrentTurnUsername = response.CurrentTurnUsername,
                    TimeLimitSeconds = TurnTimeLimitSeconds,
                    Reason = "Reconnected"
                });

            await session.SendAsync(turnPacket);

            if (opponent != null)
            {
                await opponent.SendAsync(Packet.Create(
                    PacketType.OpponentReconnected,
                    new OpponentReconnectDto
                    {
                        RoomId = room.RoomId,
                        Username = session.Username ?? string.Empty,
                        GraceSeconds = ReconnectGraceSeconds
                    }));

                await opponent.SendAsync(turnPacket);
            }
        }

        // ============================================================
        // 12. XỬ LÝ NGƯỜI CHƠI RỜI PHÒNG HOẶC RỚT MẠNG
        // ============================================================

        private async Task ProcessPlayerLeaveOrDisconnectAsync(
            ClientSession session,
            string roomId)
        {
            var room = _roomManager.GetRoom(roomId);

            if (room == null)
                return;

            ClientSession? remainingPlayer = null;

            GameOverDto? forfeitGameOver = null;

            IReadOnlyList<ShotRecord> shotsSnapshot = Array.Empty<ShotRecord>();

            lock (room.RoomLock)
            {
                // Dừng bộ đếm giữ ván (nếu có): từ đây phòng được xử lý như một người đã rời.
                room.CancelGrace();

                // Xác định người chơi còn lại.
                remainingPlayer = room.GetOpponent(session);

                // Nếu đang đánh mà một người rời đi:
                // Người còn lại được xử thắng.
                if (room.State == RoomState.TurnBasedPlay &&
                    remainingPlayer != null)
                {
                    room.StopTurnTimer();

                    room.State = RoomState.GameOver;

                    room.CurrentTurnSessionId = null;

                    shotsSnapshot = room.ShotHistory.ToList();

                    forfeitGameOver = new GameOverDto
                    {
                        RoomId = room.RoomId,
                        WinnerUsername = GetDisplayName(remainingPlayer),
                        LoserUsername = GetDisplayName(session),
                        Reason = "OpponentDisconnected"
                    };
                }
            }

            // Xóa người chơi khỏi phòng.
            bool left = _roomManager.LeaveRoom(roomId, session);

            if (!left)
                return;

            // --------------------------------------------------------
            // 12.1. RỜI PHÒNG GIỮA TRẬN
            // --------------------------------------------------------

            if (forfeitGameOver != null &&
                remainingPlayer != null)
            {
                // Thông báo chiến thắng cho người còn lại.
                await remainingPlayer.SendAsync(
                    Packet.Create(
                        PacketType.GameOver,
                        forfeitGameOver));

                // Lưu lịch sử trận đấu
                // kèm danh sách phát bắn.
                await _roomManager.RaiseMatchFinishedAsync(
                    forfeitGameOver,
                    shotsSnapshot);

                // Xóa phòng sau khi kết thúc trận đấu.
                _roomManager.RemoveRoom(roomId);

                Console.WriteLine(
                    $"[TurnEngine] Người chơi {forfeitGameOver.LoserUsername} " +
                    $"mất kết nối. Người thắng: " +
                    $"{forfeitGameOver.WinnerUsername}");

                return;
            }

            // --------------------------------------------------------
            // 12.2. RỜI PHÒNG KHI ĐANG CHỜ
            // --------------------------------------------------------

            if (remainingPlayer != null)
            {
                var updatedRoom = _roomManager.GetRoom(roomId);

                var updateDto = new RoomUpdateDto
                {
                    Room = updatedRoom != null
                        ? ToRoomInfoDto(updatedRoom)
                        : null!
                };

                await remainingPlayer.SendAsync(
                    Packet.Create(
                        PacketType.RoomUpdate,
                        updateDto));
            }
        }

        // ============================================================
        // 13. LẤY TÊN HIỂN THỊ
        // ============================================================

        private static string GetDisplayName(ClientSession session)
        {
            return !string.IsNullOrWhiteSpace(session.Username)
                ? session.Username
                : session.SessionId;
        }

        // ============================================================
        // 14. CHUYỂN GAMEROOM THÀNH ROOMINFODTO
        // ============================================================

        private static RoomInfoDto ToRoomInfoDto(GameRoom room)
        {
            return new RoomInfoDto
            {
                RoomId = room.RoomId,

                RoomName = room.RoomId,

                HostName = room.Host.Username ?? room.Host.SessionId,

                GuestName = room.Player2 != null
                    ? (room.Player2.Username ?? room.Player2.SessionId)
                    : null,

                State = room.State == RoomState.WaitingForPlayers
                    ? Battleship.Shared.RoomState.Waiting
                    : Battleship.Shared.RoomState.Playing
            };
        }
    }
}
