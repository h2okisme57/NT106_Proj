using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Battleship.Client
{
    public partial class ucNgrokConnect : UserControl
    {
        private readonly TextBox txtEndpoint = new TextBox();
        private readonly Button btnConnect = new Button();
        private readonly Button btnLocal = new Button();
        private readonly Label lblStatus = new Label();
        private readonly float k;

        public ucNgrokConnect()
        {
            k = this.DeviceDpi / 96f;
            this.DoubleBuffered = true;
            this.AutoScaleMode = AutoScaleMode.None;
            this.BackColor = Theme.BgBottom;
            this.Size = new Size(S(430), S(250));

            this.Controls.Add(new Label
            {
                Text = "KẾT NỐI SERVER (NGROK)",
                Font = FontManager.GetFont(12.5f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Color.Transparent,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(S(20), S(12), this.Width - S(40), S(30))
            });

            this.Controls.Add(new Label
            {
                Text = "Nhập địa chỉ Ngrok (tcp://... :port) hoặc số Port:",
                AutoSize = true,
                BackColor = Color.Transparent,
                Font = FontManager.GetFont(8.5f, FontStyle.Regular),
                ForeColor = Theme.Text,
                Location = new Point(S(36), S(56))
            });

            Theme.StyleTextBox(txtEndpoint, 9.5f);
            txtEndpoint.ForeColor = Theme.Text;
            txtEndpoint.Text = "tcp://0.tcp.ap.ngrok.io:";
            txtEndpoint.Bounds = new Rectangle(S(42), S(82), this.Width - S(84), S(28));
            txtEndpoint.Enter += (s, e) => this.Invalidate();
            txtEndpoint.Leave += (s, e) => this.Invalidate();
            txtEndpoint.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    btnConnect.PerformClick();
                }
            };
            this.Controls.Add(txtEndpoint);

            // Nút kết nối Ngrok
            btnConnect.Text = "KẾT NỐI";
            btnConnect.Bounds = new Rectangle(S(42), S(132), S(195), S(40));
            Theme.StyleButton(btnConnect, Theme.Cyan, Theme.CyanDark, 9.5f);
            btnConnect.Click += BtnConnect_Click;
            this.Controls.Add(btnConnect);

            // Nút chọn nhanh Localhost khi test trên 1 máy
            btnLocal.Text = "LOCAL (8000)";
            btnLocal.Bounds = new Rectangle(S(247), S(132), S(141), S(40));
            Theme.StyleButton(btnLocal, Theme.Slate, Theme.InputBorder, 8.5f);
            btnLocal.Click += async (s, e) =>
            {
                txtEndpoint.Text = "127.0.0.1:8000";
                await ConnectToAsync("127.0.0.1", 8000);
            };
            this.Controls.Add(btnLocal);

            lblStatus.AutoSize = false;
            lblStatus.TextAlign = ContentAlignment.MiddleCenter;
            lblStatus.BackColor = Color.Transparent;
            lblStatus.Font = FontManager.GetVietnameseFont(9f, FontStyle.Regular);
            lblStatus.ForeColor = Theme.Muted;
            lblStatus.Text = "Ví dụ: tcp://0.tcp.ap.ngrok.io:14567";
            lblStatus.Bounds = new Rectangle(S(20), S(196), this.Width - S(40), S(36));
            this.Controls.Add(lblStatus);

            Theme.ApplyRetroFont(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.DrawCrtBackground(e.Graphics, this.ClientRectangle);
            Theme.DrawCard(e.Graphics, new Rectangle(S(20), S(46), this.Width - S(40), S(142)));
            Theme.DrawInputSlot(e.Graphics, txtEndpoint, S(6));
        }

        private int S(int v) => (int)Math.Round(v * k);

        private async void BtnConnect_Click(object sender, EventArgs e)
        {
            try
            {
                var (host, port) = NetworkManager.ParseEndpoint(txtEndpoint.Text);
                await ConnectToAsync(host, port);
            }
            catch (Exception ex)
            {
                lblStatus.ForeColor = Theme.Red;
                lblStatus.Text = ex.Message;
            }
        }

        private async System.Threading.Tasks.Task ConnectToAsync(string host, int port)
        {
            btnConnect.Enabled = false;
            btnLocal.Enabled = false;
            lblStatus.ForeColor = Theme.Cyan;
            lblStatus.Text = $"Đang kết nối tới {host}:{port}...";

            try
            {
                bool ok = await NetworkManager.Instance.ConnectAsync(host, port);
                if (ok)
                {
                    NetworkManager.ServerHost = host;
                    NetworkManager.ServerPort = port;

                    Form hostForm = this.FindForm();
                    if (hostForm != null)
                    {
                        hostForm.DialogResult = DialogResult.OK;
                        hostForm.Close();
                    }
                    return;
                }

                lblStatus.ForeColor = Theme.Red;
                lblStatus.Text = $"Không kết nối được tới {host}:{port}!";
            }
            catch (Exception ex)
            {
                lblStatus.ForeColor = Theme.Red;
                lblStatus.Text = $"Lỗi: {ex.Message}";
            }
            finally
            {
                if (!this.IsDisposed)
                {
                    btnConnect.Enabled = true;
                    btnLocal.Enabled = true;
                }
            }
        }
    }
}
