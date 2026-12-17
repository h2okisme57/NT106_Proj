using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Battleship.Shared;

namespace Battleship.Client
{
    public class ucForgotPassword : UserControl
    {
        private readonly TextBox txtUser = new TextBox();
        private readonly TextBox txtCode = new TextBox();
        private readonly TextBox txtNewPass = new TextBox();
        private readonly Button btnSend = new Button();
        private readonly Button btnReset = new Button();
        private readonly Label lblMessage = new Label();
        private readonly LinkLabel llblBack = new LinkLabel();
        private readonly float k;

        public ucForgotPassword()
        {
            k = this.DeviceDpi / 96f;
            this.DoubleBuffered = true;
            this.AutoScaleMode = AutoScaleMode.None;
            this.BackColor = Theme.BgBottom;
            this.Size = new Size(S(400), S(304));

            this.Controls.Add(new Label
            {
                Text = "QUÊN MẬT KHẨU",
                Font = FontManager.GetFont(13f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Color.Transparent,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(S(340), S(30)),
                Location = new Point((this.Width - S(340)) / 2, S(10))
            });

            // Hàng 1: Tên đăng nhập + nút Gửi mã
            AddField("Tên đăng nhập", txtUser, 42, 56, 210, false);
            SetupButton(btnSend, "GỬI MÃ", Theme.Cyan, Theme.CyanDark, 268, 74, 96, 34, 8.5f, btnSend_Click);

            // Hàng 2: Mã 6 số (ngắn) + Mật khẩu mới nằm cùng 1 hàng
            AddField("Mã 6 số", txtCode, 42, 120, 96, false);
            txtCode.MaxLength = 6;
            txtCode.TextAlign = HorizontalAlignment.Center;

            AddField("Mật khẩu mới", txtNewPass, 162, 120, 196, true);

            // Nút xác nhận
            SetupButton(btnReset, "ĐỔI MẬT KHẨU", Theme.Red, Theme.RedDark, 110, 190, 180, 38, 9f, btnReset_Click);

            lblMessage.AutoSize = false;
            lblMessage.TextAlign = ContentAlignment.MiddleCenter;
            lblMessage.BackColor = Color.Transparent;
            lblMessage.Font = FontManager.GetVietnameseFont(9f, FontStyle.Regular);
            lblMessage.Bounds = new Rectangle(S(20), S(248), this.Width - S(40), S(22));
            this.Controls.Add(lblMessage);

            llblBack.Text = "Quay lại đăng nhập";
            llblBack.AutoSize = false;
            llblBack.TextAlign = ContentAlignment.MiddleCenter;
            llblBack.BackColor = Color.Transparent;
            llblBack.Font = FontManager.GetVietnameseFont(9F, FontStyle.Bold); // font pixel thiếu dấu tiếng Việt
            llblBack.LinkBehavior = LinkBehavior.NeverUnderline;
            llblBack.LinkColor = llblBack.VisitedLinkColor = Theme.Gold;
            llblBack.ActiveLinkColor = Color.White;
            llblBack.Bounds = new Rectangle(S(20), S(272), this.Width - S(40), S(22));
            llblBack.LinkClicked += (s, e) => SwitchToLogin();
            this.Controls.Add(llblBack);

            SetStep2Enabled(false);
            Theme.ApplyRetroFont(this);
            llblBack.Font = FontManager.GetVietnameseFont(9F, FontStyle.Bold); // phông pixel không có dấu tiếng Việt
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.DrawCrtBackground(e.Graphics, this.ClientRectangle);
            Theme.DrawCard(e.Graphics, new Rectangle(S(20), S(46), this.Width - S(40), S(196)));
            foreach (var box in new[] { txtUser, txtCode, txtNewPass })
                Theme.DrawInputSlot(e.Graphics, box, S(6));
        }

        private int S(int v) => (int)Math.Round(v * k);

        private void AddField(string caption, TextBox box, int x, int top, int width, bool isPassword)
        {
            this.Controls.Add(new Label
            {
                Text = caption,
                AutoSize = true,
                BackColor = Color.Transparent,
                Font = FontManager.GetFont(8.5f, FontStyle.Regular),
                ForeColor = Theme.Text,
                Location = new Point(S(x - 6), S(top))
            });

            Theme.StyleTextBox(box, 9.5f);
            box.ForeColor = Theme.Text;
            box.Location = new Point(S(x), S(top + 24));
            box.Width = S(width);
            box.Enter += (s, e) => this.Invalidate();
            box.Leave += (s, e) => this.Invalidate();
            if (isPassword) box.PasswordChar = '●';
            this.Controls.Add(box);
        }

        private void SetupButton(Button btn, string text, Color face, Color lip, int x, int y, int w, int h, float fontSize, EventHandler onClick)
        {
            btn.Text = text;
            btn.Bounds = new Rectangle(S(x), S(y), S(w), S(h));
            Theme.StyleButton(btn, face, lip, fontSize);
            btn.Click += onClick;
            this.Controls.Add(btn);
        }

        private void SetStep2Enabled(bool enabled)
        {
            txtCode.Enabled = txtNewPass.Enabled = btnReset.Enabled = enabled;
            btnReset.BackColor = enabled ? Theme.Red : Theme.Slate;
        }

        private void ShowMessage(string text, Color color)
        {
            lblMessage.ForeColor = color;
            lblMessage.Text = text;
        }

        private async Task<TRes?> SendRequestAsync<TRes>(string loadingText, PacketType reqType, object reqDto, PacketType resType) where TRes : class
        {
            ShowMessage(loadingText, Theme.Cyan);
            try
            {
                if (!NetworkManager.Instance.IsConnected && !await NetworkManager.Instance.ConnectAsync())
                {
                    ShowMessage("Không thể kết nối đến máy chủ!", Theme.Red);
                    return null;
                }

                await NetworkManager.Instance.SendAsync(Packet.Create(reqType, reqDto));
                var resp = await NetworkManager.Instance.WaitForPacketAsync(resType);
                if (resp == null)
                {
                    ShowMessage("Không nhận được phản hồi từ máy chủ!", Theme.Red);
                    return null;
                }

                return resp.DeserializePayload<TRes>();
            }
            catch
            {
                ShowMessage("Lỗi kết nối máy chủ!", Theme.Red);
                return null;
            }
        }

        private async void btnSend_Click(object sender, EventArgs e)
        {
            string user = txtUser.Text.Trim();
            if (string.IsNullOrWhiteSpace(user))
            {
                ShowMessage("Vui lòng nhập tên đăng nhập!", Theme.Red);
                return;
            }

            btnSend.Enabled = false;
            var res = await SendRequestAsync<ForgotPasswordResponseDto>(
                "Đang gửi mã...",
                PacketType.ForgotPasswordRequest,
                new ForgotPasswordRequestDto { Username = user },
                PacketType.ForgotPasswordResponse);

            if (!this.IsDisposed) btnSend.Enabled = true;
            if (res == null) return;

            if (res.Success)
            {
                ShowMessage(res.Message, Theme.Green);
                SetStep2Enabled(true);
                txtCode.Focus();
            }
            else
            {
                ShowMessage(res.Message ?? "Không gửi được mã!", Theme.Red);
            }
        }

        private async void btnReset_Click(object sender, EventArgs e)
        {
            string user = txtUser.Text.Trim();
            string code = txtCode.Text.Trim();
            string newPass = txtNewPass.Text;

            if (code.Length != 6 || !code.All(char.IsDigit))
            {
                ShowMessage("Mã xác nhận gồm 6 chữ số.", Theme.Red);
                return;
            }
            if (string.IsNullOrEmpty(newPass))
            {
                ShowMessage("Vui lòng nhập mật khẩu mới!", Theme.Red);
                return;
            }

            btnReset.Enabled = false;
            var res = await SendRequestAsync<ResetPasswordResponseDto>(
                "Đang xử lý...",
                PacketType.ResetPasswordRequest,
                new ResetPasswordRequestDto { Username = user, Code = code, NewPassword = newPass },
                PacketType.ResetPasswordResponse);

            if (res != null && res.Success)
            {
                ShowMessage(res.Message, Theme.Green);
                await Task.Delay(1500);
                if (!this.IsDisposed) SwitchToLogin();
                return;
            }

            if (!this.IsDisposed) btnReset.Enabled = true;
            if (res != null) ShowMessage(res.Message ?? "Đặt lại mật khẩu không thành công!", Theme.Red);
        }

        private void SwitchToLogin()
        {
            Form popup = this.FindForm();
            if (popup == null) return;

            popup.Controls.Clear();
            var loginScreen = new ucLogin();
            popup.Controls.Add(loginScreen);
            popup.ClientSize = loginScreen.Size;
        }
    }
}