using Battleship.Shared;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing.Drawing2D;

namespace Battleship.Client
{
    public partial class Lobby : UserControl
    {
        private bool isLoggedIn = false;
        private bool _isLoggingOut = false;
        private joinRoom pnlJoinRoom;
        private Profile pnlProfile;
        private frmLeaderboard pnlLeaderboard;
        private FlowLayoutPanel chatPanel;
        private Button btnLogin;
        private Button btnSignUp;
        private Label lblChatToggle;
        private bool _chatOpen = false;
        private ResponsiveScaler _scaler;
        private bool _hasNewChat = false;


        // màu cho logo Battleship
        private Font _logoFont;

        private static readonly Color LogoTop = Color.FromArgb(255, 210, 76);    // #FFD24C
        private static readonly Color LogoBottom = Color.FromArgb(232, 59, 59);  // #E83B3B
        private static readonly Color LogoExtrude = Color.FromArgb(122, 20, 34); // #7A1422
        private static readonly Color LogoOutline = Color.FromArgb(8, 14, 28);   // #080E1C

        private static readonly Size LockedSize = new Size(978, 641);

        public Lobby()
        {
            InitializeComponent();

            // Tắt tự động co giãn theo DPI/Font của Windows
            this.AutoScaleMode = AutoScaleMode.None;
            this.Dock = DockStyle.None;
            this.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            this.Size = LockedSize; // kích thước thiết kế; cửa sổ đổi cỡ thì ResponsiveScaler co giãn

            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

            this.Load += Lobby_Load;
            boxChat.KeyDown += boxChat_KeyDown;

            // Hai nút đăng nhập / đăng ký ngay trên menu chính
            btnLogin = new Button { Name = "btnLogin", Text = "Login", Location = new Point(0, 520), Size = new Size(140, 33), TabIndex = 11 };
            btnLogin.Click += btnLogin_Click;
            btnSignUp = new Button { Name = "btnSignUp", Text = "Sign Up", Location = new Point(140, 520), Size = new Size(204, 33), TabIndex = 13 };
            btnSignUp.Click += btnSignUp_Click;
            this.Controls.Add(btnLogin);
            this.Controls.Add(btnSignUp);

            // Chữ "Chat" ở góc dưới bên phải: bấm vào mới hiện khung chat, bấm ra ngoài thì ẩn
            lblChatToggle = new Label { Name = "lblChatToggle", Text = "Chat", AutoSize = false, Location = new Point(858, 600), Size = new Size(110, 36), TextAlign = ContentAlignment.MiddleRight, Cursor = Cursors.Hand, BackColor = Color.Transparent, ForeColor = ColorTranslator.FromHtml("#F4D35E") };
            lblChatToggle.Click += (s, e) => { if (_chatOpen) CloseChat(); else OpenChat(); };
            this.Controls.Add(lblChatToggle);

            
        }

        private void Lobby_Load(object sender, EventArgs e)
        {
            Theme.ApplyRetroFont(this);
            boxChat.BorderStyle = BorderStyle.None;
            CreateTransparentChatBox();
            lblChatToggle.UseCompatibleTextRendering = true;
            lblChatToggle.Font = FontManager.GetFont(14f, FontStyle.Regular);
            boxChat.Visible = false;
            HookOutsideClick(this);
            UpdateAuthButtons();

            Color textColorBtn = ColorTranslator.FromHtml("#F4D35E");
            _logoFont = FontManager.GetFont(40f, FontStyle.Bold);

            if (lblBattleshiptxt != null)
            {
                lblBattleshiptxt.Font = _logoFont;
                lblBattleshiptxt.Visible = false;
            }

            foreach (Control ctrl in this.Controls)
            {
                if (ctrl is Button btn)
                {
                    btn.UseCompatibleTextRendering = true;
                    // Bỏ khoảng trắng thừa và không dùng Bold giả: Bold làm đo sai độ rộng nên mất chữ cuối (Room, Board, Opponent)
                    btn.Text = btn.Text.Trim() + "  "; // 2 dấu cách cuối chống mất chữ cuối khi GDI+ đo sai độ rộng phông pixel
                    btn.Font = FontManager.GetFont(14f, FontStyle.Regular);
                    btn.FlatStyle = FlatStyle.Flat;
                    btn.BackColor = Color.Transparent;
                    btn.ForeColor = textColorBtn;
                    btn.TextAlign = ContentAlignment.MiddleLeft;
                    btn.Padding = new Padding(30, 0, 0, 0);
                    btn.FlatAppearance.BorderSize = 0;
                    btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(100, 22, 46, 147);
                    btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(150, 26, 25, 83);
                }

            }
            // Hai nút Login / Sign Up nằm chung một hàng nên lề trái nhỏ hơn để chữ không bị cắt
            btnLogin.Padding = new Padding(30, 0, 0, 0);
            btnSignUp.Padding = new Padding(8, 0, 0, 0);
            btnLogin.Size = new Size(165, 33);
            btnSignUp.Location = new Point(165, 520);
            btnSignUp.Size = new Size(179, 33);

            // Attach SAU khi đã đặt xong phông, padding của mọi nút để scaler ghi đúng giá trị gốc
            _scaler = ResponsiveScaler.Attach(this, LockedSize);
            this.Resize += (s, e) => Invalidate();

            this.BeginInvoke(new Action(() =>
            {
                if (this.IsDisposed) return;

                ShowNgrokDialog();

                if (NetworkManager.Instance != null)
                {
                    NetworkManager.Instance.OnPacketReceived -= NetworkManager_OnPacketReceived;
                    NetworkManager.Instance.OnPacketReceived += NetworkManager_OnPacketReceived;
                }

                // Nếu muốn mở luôn bảng đăng nhập ngay sau khi nối tunnel Pinggy thành công:
                if (NetworkManager.Instance != null && NetworkManager.Instance.IsConnected)
                {
                    CheckLogin();
                }
            }));

            // =========================================================
            // LẮNG NGHE TIN NHẮN CHAT TỪ NETWORKMANAGER
            // =========================================================
            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.OnPacketReceived += NetworkManager_OnPacketReceived;
            }
        }

        private void ShowNgrokDialog()
        {
            if (NetworkManager.Instance != null && NetworkManager.Instance.IsConnected)
                return;

            using (Form popup = new Form())
            {
                var ngrokPanel = new ucNgrokConnect();
                ngrokPanel.Location = new Point(0, 0);

                popup.Controls.Add(ngrokPanel);
                popup.ClientSize = ngrokPanel.Size;
                popup.FormBorderStyle = FormBorderStyle.None;
                popup.StartPosition = FormStartPosition.CenterParent;
                popup.BackColor = ngrokPanel.BackColor;

                popup.ShowDialog(this.FindForm());
            }
        }

        // Đăng ký hủy sự kiện khi UserControl bị Dispose/đóng
        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.OnPacketReceived -= NetworkManager_OnPacketReceived;
            }
            base.OnHandleDestroyed(e);
        }

        // =========================================================
        // NHẬN PACKET BẤT ĐỒNG BỘ TỪ SERVER
        // =========================================================
        private void NetworkManager_OnPacketReceived(Packet packet)
        {
            if (packet.Type == PacketType.ChatMessage)
            {
                try
                {
                    var chatMsg = packet.DeserializePayload<ChatMessageDto>();
                    if (chatMsg != null && !string.IsNullOrEmpty(chatMsg.Content))
                    {
                        if (chatMsg.Content.StartsWith("[MATCH_CHAT:", StringComparison.Ordinal) ||
                            chatMsg.Content.StartsWith("[SYS_", StringComparison.Ordinal))
                        {
                            return;
                        }
                        AddChatMessage(chatMsg.Sender, chatMsg.Content);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Lỗi giải mã tin nhắn: {ex.Message}");
                }
            }
            else if (packet.Type == PacketType.LogoutResponse)
            {
                try
                {
                    var res = packet.DeserializePayload<LogoutResponseDto>();
                    if (this.IsDisposed || !this.IsHandleCreated) return;

                    this.Invoke(new Action(() =>
                    {
                        if (res != null && res.Success)
                        {
                            string msg = string.IsNullOrWhiteSpace(res.Message)
                                ? "Đăng xuất thành công!"
                                : res.Message;
                            PerformLocalLogout(msg);
                        }
                        else
                        {
                            _isLoggingOut = false;
                            btnQuit.Enabled = true;
                            string err = string.IsNullOrWhiteSpace(res?.Message)
                                ? "Đăng xuất thất bại."
                                : res.Message;
                            ThemedBox.Show(err, "Lỗi đăng xuất", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Lỗi giải mã LogoutResponse: {ex.Message}");
                }
            }
        }

        private void PerformLocalLogout(string message)
        {
            _isLoggingOut = false;
            btnQuit.Enabled = true;

            // 1. Xóa thông tin người chơi hiện tại
            isLoggedIn = false;
            PlayerProfile.CurrentUser = null;
            UpdateAuthButtons(); // Hoặc gọi PlayerProfile.Clear() nếu class bạn có hàm riêng

            // 2. Đóng toàn bộ panel con đang mở (Profile, JoinRoom, RoomWait)
            DeleteAccess();
            Control roomWait = this.Controls["pnlRoomWait"];
            if (roomWait != null)
            {
                this.Controls.Remove(roomWait);
                roomWait.Dispose();
            }

            // 3. Xóa và ẩn khung chat cũ
            if (chatPanel != null)
            {
                chatPanel.Controls.Clear();
                chatPanel.Visible = false;
            }
            boxChat.Clear();

            ThemedBox.Show(message, "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);

            // 4. Bật lại popup đăng nhập ngay (xóa dòng này nếu bạn muốn ở lại Lobby mà không hiện popup)
            CheckLogin();
        }

        public void CreateTransparentChatBox()
        {
            chatPanel = new FlowLayoutPanel();
            chatPanel.Name = "chatPanel";
            chatPanel.Location = new Point(566, 213);
            chatPanel.Size = new Size(412, 400);
            chatPanel.AutoScroll = true;
            chatPanel.BackColor = Color.FromArgb(120, 0, 0, 0);
            chatPanel.FlowDirection = FlowDirection.TopDown;
            chatPanel.WrapContents = false;

            // Ẩn chatPanel khi khởi tạo
            chatPanel.Visible = false;

            this.Controls.Add(chatPanel);

            // Gán sự kiện hiển thị khi bấm/focus vào boxChat

            // Ẩn khi click ra vùng trống trên Lobby
            this.Click += Lobby_Click;


        }

        private void AddChatMessage(string sender, string content)
        {
            if (chatPanel.IsDisposed || !chatPanel.IsHandleCreated) return;

            // Dùng Invoke để đảm bảo cập nhật UI trên Main Thread
            chatPanel.Invoke(new Action(() =>
            {
                Label msgLabel = new Label();
                msgLabel.Text = $"[{sender}]: {content}";
                msgLabel.Font = FontManager.GetVietnameseFont(9f, FontStyle.Regular);
                msgLabel.BackColor = Color.Transparent;
                msgLabel.ForeColor = Color.White;
                msgLabel.AutoSize = true;
                msgLabel.MaximumSize = new Size(370, 0);

                chatPanel.Controls.Add(msgLabel);

                // Khung chat đang đóng thì chỉ báo có tin mới ở chữ Chat
                if (!_chatOpen) { _hasNewChat = true; lblChatToggle.Text = "Chat *"; }

                chatPanel.ScrollControlIntoView(msgLabel);
            }));
        }

        // =========================================================
        // GỬI TIN NHẮN CHAT LÊN SERVER
        // =========================================================
        private async void boxChat_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true; // Ngăn tiếng píp beep của Windows
                string messageText = boxChat.Text.Trim();

                if (string.IsNullOrWhiteSpace(messageText)) return;

                if (!NetworkManager.Instance.IsConnected)
                {
                    AddChatMessage("Hệ thống", "Chưa kết nối đến máy chủ!");
                    return;
                }

                try
                {
                    var chatMsg = new ChatMessageDto
                    {
                        Sender = PlayerProfile.Username,
                        Content = messageText
                    };

                    var packet = Packet.Create(PacketType.ChatMessage, chatMsg);

                    boxChat.Clear();

                    await NetworkManager.Instance.SendAsync(packet);
                }
                catch (Exception ex)
                {
                    AddChatMessage("Hệ thống", $"Lỗi gửi tin nhắn: {ex.Message}");
                }
            }
        }

        private void DeleteAccess()
        {
            if (pnlJoinRoom != null && this.Controls.Contains(pnlJoinRoom))
            {
                this.Controls.Remove(pnlJoinRoom);
                pnlJoinRoom.Dispose();
                pnlJoinRoom = null;
            }

            if (pnlProfile != null && this.Controls.Contains(pnlProfile))
            {
                this.Controls.Remove(pnlProfile);
                pnlProfile.Dispose();
                pnlProfile = null;
            }

            if (pnlLeaderboard != null && this.Controls.Contains(pnlLeaderboard))
            {
                this.Controls.Remove(pnlLeaderboard);
                pnlLeaderboard.Dispose();
                pnlLeaderboard = null;
            }
        }

        private void btnLogin_Click(object sender, EventArgs e)
        {
            if (PlayerProfile.CurrentUser != null)
            {
                ThemedBox.Show("Bạn đã đăng nhập với tài khoản: " + PlayerProfile.Username, "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            CheckLogin();
        }

        private void btnSignUp_Click(object sender, EventArgs e)
        {
            if (PlayerProfile.CurrentUser != null)
            {
                ThemedBox.Show("Hãy đăng xuất trước khi tạo tài khoản mới.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (Form popup = new Form())
            {
                var reg = new ucRegister { Location = new Point(0, 0) };
                popup.Controls.Add(reg);
                popup.ClientSize = reg.Size;
                popup.FormBorderStyle = FormBorderStyle.None;
                popup.StartPosition = FormStartPosition.CenterParent;
                popup.BackColor = reg.BackColor;
                if (popup.ShowDialog(this.FindForm()) == DialogResult.OK) isLoggedIn = true;
                UpdateAuthButtons();
            }
        }

        private bool CheckLogin()
        {
            if (PlayerProfile.CurrentUser != null)
            {
                isLoggedIn = true;
                return true;
            }

            using (Form popupLogin = new Form())
            {
                ucLogin loginScreen = new ucLogin();

                // 1. Đặt vị trí UserControl bám góc (0,0) của Form chứa
                loginScreen.Location = new Point(0, 0);

                // 2. Thêm Control vào Form trước
                popupLogin.Controls.Add(loginScreen);

                // 3. Khóa kích thước Form vừa khít 100% với UserControl
                popupLogin.ClientSize = loginScreen.Size;
                popupLogin.FormBorderStyle = FormBorderStyle.None;
                popupLogin.StartPosition = FormStartPosition.CenterParent;

                // Tùy chọn: Đảm bảo nền Form khớp với nền UserControl
                popupLogin.BackColor = loginScreen.BackColor;

                // 4. Hiển thị Form căn giữa theo Form chính (Lobby)
                DialogResult result = popupLogin.ShowDialog(this.FindForm());
                UpdateAuthButtons();

                if (result == DialogResult.OK)
                {
                    isLoggedIn = true;
                    return true;
                }
                else
                {
                    return false;
                }
            }
        }

        internal void ShowWaitingRoom(RoomWait pnlRoomWait)
        {
            int centerX = (this.Width - pnlRoomWait.Width) / 2;
            int centerY = (this.Height - pnlRoomWait.Height) / 2;
            pnlRoomWait.Location = new Point(centerX, centerY);
            pnlRoomWait.Name = "pnlRoomWait";

            this.Controls.Add(pnlRoomWait);
            pnlRoomWait.BringToFront();
        }

        private async void btnFindRoom_Click(object sender, EventArgs e)
        {
            if (!CheckLogin()) return;
            DeleteAccess();

            RoomWait pnlRoomWait = new RoomWait();
            pnlRoomWait.SetAsMatchmaking(); // Chế độ tìm trận: cả 2 đều không có quyền Host

            ShowWaitingRoom(pnlRoomWait);

            if (NetworkManager.Instance != null && NetworkManager.Instance.IsConnected)
            {
                try
                {
                    var packet = Packet.Create(PacketType.MatchmakingJoinRequest, new { });
                    await NetworkManager.Instance.SendAsync(packet);
                }
                catch (Exception ex)
                {
                    ThemedBox.Show($"Lỗi gửi yêu cầu tìm trận: {ex.Message}", "Lỗi mạng", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                ThemedBox.Show("Chưa kết nối đến máy chủ!", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async void btnCreateRoom_Click(object sender, EventArgs e)
        {
            if (!CheckLogin()) return;
            DeleteAccess();

            RoomWait pnlRoomWait = new RoomWait();
            pnlRoomWait.SetAsHost(); // Tạo phòng mới -> có quyền Host

            ShowWaitingRoom(pnlRoomWait);

            if (NetworkManager.Instance != null && NetworkManager.Instance.IsConnected)
            {
                try
                {
                    string hostName = PlayerProfile.Username ?? "Bạn";

                    var createRoomDto = new CreateRoomDto
                    {
                        RoomName = $"Phòng của {hostName}"
                    };

                    var packet = Packet.Create(PacketType.CreateRoomRequest, createRoomDto);
                    await NetworkManager.Instance.SendAsync(packet);
                }
                catch (Exception ex)
                {
                    ThemedBox.Show($"Lỗi gửi yêu cầu tạo phòng: {ex.Message}", "Lỗi mạng", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                ThemedBox.Show("Mất kết nối với máy chủ!", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);

                this.Controls.Remove(pnlRoomWait);
                pnlRoomWait.Dispose();
            }
        }

        private void btnJoinRoom_Click(object sender, EventArgs e)
        {
            if (!CheckLogin()) return;
            DeleteAccess();

            if (pnlJoinRoom != null && this.Controls.Contains(pnlJoinRoom))
            {
                pnlJoinRoom.BringToFront();
                return;
            }

            pnlJoinRoom = new joinRoom();
            int centerX = (this.Width - pnlJoinRoom.Width) / 2;
            int centerY = (this.Height - pnlJoinRoom.Height) / 2;
            pnlJoinRoom.Location = new Point(centerX, centerY);
            pnlJoinRoom.BorderStyle = BorderStyle.FixedSingle;

            this.Controls.Add(pnlJoinRoom);
            pnlJoinRoom.BringToFront();
        }

        private void btnProfile_Click(object sender, EventArgs e)
        {
            if (!CheckLogin()) return;
            DeleteAccess();

            pnlProfile = new Profile();
            int centerX = (this.Width - pnlProfile.Width) / 2;
            int centerY = (this.Height - pnlProfile.Height) / 2;
            pnlProfile.Location = new Point(centerX, centerY);
            pnlProfile.BorderStyle = BorderStyle.FixedSingle;

            this.Controls.Add(pnlProfile);
            pnlProfile.BringToFront();
        }

        private async void btnQuit_Click(object sender, EventArgs e)
        {
            if (PlayerProfile.CurrentUser == null)
            {
                ThemedBox.Show("Bạn chưa đăng nhập!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var confirm = ThemedBox.Show(
                "Bạn có chắc chắn muốn đăng xuất không?",
                "Xác nhận đăng xuất",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes) return;

            if (_isLoggingOut) return;
            _isLoggingOut = true;
            btnQuit.Enabled = false;

            if (NetworkManager.Instance != null && NetworkManager.Instance.IsConnected)
            {
                try
                {
                    var logoutDto = new LogoutRequestDto
                    {
                        Username = PlayerProfile.Username
                    };

                    var packet = Packet.Create(PacketType.LogoutRequest, logoutDto);
                    await NetworkManager.Instance.SendAsync(packet);
                }
                catch (Exception ex)
                {
                    _isLoggingOut = false;
                    btnQuit.Enabled = true;
                    ThemedBox.Show($"Lỗi gửi yêu cầu đăng xuất: {ex.Message}", "Lỗi mạng", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                // Đã mất kết nối thì vẫn xóa phiên cục bộ để không bị kẹt trạng thái đăng nhập
                PerformLocalLogout("Đã đăng xuất cục bộ (không có kết nối máy chủ).");
            }
        }
        private void btnLeaderBoard_Click_1(object sender, EventArgs e)
        {
            DeleteAccess();

            if (pnlLeaderboard != null && this.Controls.Contains(pnlLeaderboard))
            {
                pnlLeaderboard.BringToFront();
                return;
            }

            pnlLeaderboard = new frmLeaderboard();
            int centerX = (this.Width - pnlLeaderboard.Width) / 2;
            int centerY = (this.Height - pnlLeaderboard.Height) / 2;
            pnlLeaderboard.Location = new Point(centerX, centerY);
            pnlLeaderboard.BorderStyle = BorderStyle.FixedSingle;

            this.Controls.Add(pnlLeaderboard);
            pnlLeaderboard.BringToFront();
        }

        private void OpenChat()
        {
            _chatOpen = true;
            _hasNewChat = false;
            lblChatToggle.Text = "Chat";
            chatPanel.Visible = true;
            boxChat.Visible = true;
            chatPanel.BringToFront();
            boxChat.BringToFront();
            lblChatToggle.BringToFront();
            boxChat.Focus();
        }

        private void CloseChat()
        {
            _chatOpen = false;
            if (chatPanel != null) chatPanel.Visible = false;
            boxChat.Visible = false;
        }

        // Bấm vào bất kỳ chỗ nào ngoài khung chat thì đóng chat
        private void HookOutsideClick(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c == chatPanel || c == boxChat || c == lblChatToggle) continue;
                c.MouseDown += (s, e) => CloseChat();
                HookOutsideClick(c);
            }
            if (root == this) this.MouseDown += (s, e) => CloseChat();
        }

        // Login / Sign Up chỉ hiện khi chưa đăng nhập
        private void UpdateAuthButtons()
        {
            bool loggedOut = PlayerProfile.CurrentUser == null;
            btnLogin.Visible = loggedOut;
            btnSignUp.Visible = loggedOut;
        }

        private void Lobby_Click(object sender, EventArgs e) { CloseChat(); }


        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawBattleshipLogo(e.Graphics);
        }

        private void DrawBattleshipLogo(Graphics g)
        {
            if (lblBattleshiptxt == null || _logoFont == null || string.IsNullOrWhiteSpace(lblBattleshiptxt.Text))
                return;

            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var path = new GraphicsPath())
            using (var sf = CreateStringFormat(lblBattleshiptxt.TextAlign))
            {
                // Đổi cỡ chữ từ pt sang px để GraphicsPath khớp kích thước với Label gốc
                float emSize = g.DpiY * _logoFont.SizeInPoints / 72f * (_scaler?.Scale ?? 1f);
                RectangleF layoutRect = lblBattleshiptxt.Bounds;

                path.AddString(lblBattleshiptxt.Text, _logoFont.FontFamily, (int)_logoFont.Style, emSize, layoutRect, sf);

                RectangleF bounds = path.GetBounds();
                if (bounds.Width <= 0 || bounds.Height <= 0)
                {
                    g.Restore(state);
                    return;
                }

                // 1. Bóng đổ mềm tách logo khỏi mảng mây sáng
                using (var shadowPath = (GraphicsPath)path.Clone())
                using (var shadowMatrix = new Matrix())
                using (var shadowBrush = new SolidBrush(Color.FromArgb(145, 2, 8, 20)))
                {
                    shadowMatrix.Translate(4, 10);
                    shadowPath.Transform(shadowMatrix);
                    g.FillPath(shadowBrush, shadowPath);
                }

                // 2. Khối nổi 3D dày 5px kèm viền xanh đen
                int extrudeDepth = 5;
                using (var outlinePen = new Pen(LogoOutline, 6f) { LineJoin = LineJoin.Round })
                using (var extrudeBrush = new SolidBrush(LogoExtrude))
                {
                    for (int i = extrudeDepth; i >= 1; i--)
                    {
                        using (var layer = (GraphicsPath)path.Clone())
                        using (var m = new Matrix())
                        {
                            m.Translate(0, i);
                            layer.Transform(m);
                            g.DrawPath(outlinePen, layer);
                            g.FillPath(extrudeBrush, layer);
                        }
                    }
                }

                // 3. Viền chính sắc nét quanh mặt chữ
                using (var mainOutlinePen = new Pen(LogoOutline, 5f) { LineJoin = LineJoin.Round })
                {
                    g.DrawPath(mainOutlinePen, path);
                }

                // 4. Tô mặt chữ Gradient dọc vừa khít chiều cao thực tế của chữ
                RectangleF gradRect = new RectangleF(bounds.X, bounds.Y - 1, bounds.Width, bounds.Height + 2);
                using (var gradBrush = new LinearGradientBrush(gradRect, LogoTop, LogoBottom, LinearGradientMode.Vertical))
                {
                    g.FillPath(gradBrush, path);
                }

                // 5. Đường bắt sáng mảnh dọc mép trên mặt chữ
                GraphicsState clipState = g.Save();
                g.SetClip(path);
                using (var innerHighlight = (GraphicsPath)path.Clone())
                using (var m = new Matrix())
                using (var highlightPen = new Pen(Color.FromArgb(120, 255, 255, 255), 1.4f) { LineJoin = LineJoin.Round })
                {
                    m.Translate(0, 1.5f);
                    innerHighlight.Transform(m);
                    g.DrawPath(highlightPen, innerHighlight);
                }
                g.Restore(clipState);
            }

            g.Restore(state);
        }

        private static StringFormat CreateStringFormat(ContentAlignment align)
        {
            var sf = new StringFormat(StringFormatFlags.NoClip | StringFormatFlags.NoWrap);

            if (align == ContentAlignment.TopCenter || align == ContentAlignment.MiddleCenter || align == ContentAlignment.BottomCenter)
                sf.Alignment = StringAlignment.Center;
            else if (align == ContentAlignment.TopRight || align == ContentAlignment.MiddleRight || align == ContentAlignment.BottomRight)
                sf.Alignment = StringAlignment.Far;
            else
                sf.Alignment = StringAlignment.Near;

            if (align == ContentAlignment.MiddleLeft || align == ContentAlignment.MiddleCenter || align == ContentAlignment.MiddleRight)
                sf.LineAlignment = StringAlignment.Center;
            else if (align == ContentAlignment.BottomLeft || align == ContentAlignment.BottomCenter || align == ContentAlignment.BottomRight)
                sf.LineAlignment = StringAlignment.Far;
            else
                sf.LineAlignment = StringAlignment.Near;

            return sf;
        }

        private void lblBattleshiptxt_Click(object sender, EventArgs e) { }
        private void richTextBox1_TextChanged(object sender, EventArgs e) { }
        private void textBox1_TextChanged(object sender, EventArgs e) { }
        private void Lobby_Load_1(object sender, EventArgs e) { }
        private void btnLeaderboard_Click(object sender, EventArgs e) { }

        private void button1_Click(object sender, EventArgs e)
        {
            frmMain.SwitchToGameScreen();
        }


    }
}