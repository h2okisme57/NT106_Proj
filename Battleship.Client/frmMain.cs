using System;
using System.Drawing;
using System.Windows.Forms;
using Battleship.Shared; // Thêm namespace này để dùng MatchFoundDto

namespace Battleship.Client
{
    public partial class frmMain : Form
    {
        public frmMain()
        {
            InitializeComponent();
            // Cho phép kéo giãn và phóng to cửa sổ; nội dung co giãn theo (ResponsiveScaler)
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = true;
            this.MinimumSize = new Size(640, 480);
            Load += frmMain_Load;
        }

        // Giữ chiều rộng người dùng đã kéo, chỉnh chiều cao theo tỉ lệ màn hình mới để không bị thừa viền
        private void KeepWidthSetHeight(int designW, int designH)
        {
            if (WindowState != FormWindowState.Normal) return;
            int w = Math.Max(ClientSize.Width, MinimumSize.Width);
            int h = (int)Math.Round(w * (double)designH / designW);
            var area = Screen.FromControl(this).WorkingArea;
            if (h > area.Height - 60) { h = area.Height - 60; w = (int)Math.Round(h * (double)designW / designH); }
            ClientSize = new Size(w, h);
            Location = new Point(Math.Max(area.Left, area.Left + (area.Width - Width) / 2), Math.Max(area.Top, area.Top + (area.Height - Height) / 2));
        }

        // Chuyển qua màn hình trận đấu Battleship
        public static void SwitchToGameScreen(MatchFoundDto? matchInfo = null, bool canKick = false)
        {
            frmMain mainForm = Application.OpenForms["frmMain"] as frmMain;
            if (mainForm == null) return;

            mainForm.KeepWidthSetHeight(978, 742);

            // matchInfo == null -> Chế độ Test cục bộ (IsOnlineMode = false)
            // matchInfo != null -> Chế độ Online thật từ RoomWait (IsOnlineMode = true)
            mainForm.Controls.Clear();

            var gameScreen = new BattleshipDesign(matchInfo) { CanKickInRoom = canKick };
            gameScreen.Dock = DockStyle.Fill;
            mainForm.Controls.Add(gameScreen);
            gameScreen.BringToFront();
        }

        // Quay trở về màn hình Lobby sau khi kết thúc trận đấu
        public static void SwitchToLobby(RoomInfoDto? waitingRoom = null, bool canKick = false)
        {
            frmMain mainForm = Application.OpenForms["frmMain"] as frmMain;
            if (mainForm == null) return;

            mainForm.Controls.Clear();
            mainForm.KeepWidthSetHeight(978, 644);

            mainForm.pnlContainer.Dock = DockStyle.Fill;
            mainForm.Controls.Add(mainForm.pnlContainer);
            var lobby = new Lobby();
            SwitchView(lobby);
            if (waitingRoom != null)
            {
                var roomWait = new RoomWait();
                roomWait.ApplyRoom(waitingRoom, asHost: true, canKick: canKick);
                lobby.ShowWaitingRoom(roomWait);
            }
        }

        // Chuyển đổi màn hình hiển thị trong pnlContainer sang UserControl khác
        public static void SwitchView(UserControl uc)
        {
            frmMain mainForm = Application.OpenForms["frmMain"] as frmMain;
            if (mainForm != null)
            {
                mainForm.pnlContainer.Controls.Clear();
                uc.Dock = DockStyle.Fill;
                mainForm.pnlContainer.Controls.Add(uc);
                uc.BringToFront();
            }
        }

        // Khi Form Main vừa mở lên, tự động hiển thị màn hình chơi game
        private void frmMain_Load(object sender, EventArgs e)
        {
            this.AutoScaleMode = AutoScaleMode.None;
            this.ClientSize = new Size(978, 644);
            Theme.ApplyRetroFont(this);
            SwitchView(new Lobby());

        }

        public void TestBoardGame()
        {
            Form testForm = new Form
            {
                Text = "Kiểm thử Bàn Cờ Battleship",
                Size = new Size(600, 600),
                StartPosition = FormStartPosition.CenterScreen
            };

            BoardGame testBoard = new BoardGame
            {
                Dock = DockStyle.Fill
            };

            testBoard.OnCellClicked += (col, row) =>
            {
                ThemedBox.Show($"Bạn vừa bấm vào ô: Cột {col} - Hàng {row}", "Test Click", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            testForm.Controls.Add(testBoard);
            testForm.ShowDialog();
        }

        private void pnlContainer_Paint(object sender, PaintEventArgs e)
        {
        }
    }
}