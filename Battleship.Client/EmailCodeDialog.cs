using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Battleship.Shared;

namespace Battleship.Client
{
    /// <summary>
    /// Hộp nhập mã xác nhận email khi đăng ký. Gửi VerifyRegisterRequest rồi chờ VerifyRegisterResponse.
    /// Trả về thông báo thành công, hoặc null nếu người dùng hủy.
    /// </summary>
    internal static class EmailCodeDialog
    {
        public static async Task<string> AskAsync(IWin32Window owner, string username, string info)
        {
            string result = null;
            using (var form = new Form())
            {
                form.FormBorderStyle = FormBorderStyle.None;
                form.StartPosition = FormStartPosition.CenterParent;
                form.ClientSize = new Size(480, 270);
                form.BackColor = Theme.PanelBg;
                form.ShowInTaskbar = false;
                form.Paint += (s, e) =>
                {
                    using var pen = new Pen(Theme.PanelBorder, 3);
                    e.Graphics.DrawRectangle(pen, 1, 1, form.Width - 3, form.Height - 3);
                };

                var title = new Label { Text = "Xác nhận email", Font = new Font("Segoe UI", 12F, FontStyle.Bold), ForeColor = Theme.Gold, BackColor = Color.Transparent, Bounds = new Rectangle(22, 16, 436, 30) };
                var lblInfo = new Label { Text = info + "\nNhập mã 6 số để hoàn tất đăng ký.", Font = new Font("Segoe UI", 9.5F), ForeColor = Theme.Text, BackColor = Color.Transparent, Bounds = new Rectangle(22, 52, 436, 56) };
                var txt = new TextBox { MaxLength = 6, Font = new Font("Segoe UI", 16F, FontStyle.Bold), BackColor = Theme.InputBg, ForeColor = Theme.Cyan, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Center, Bounds = new Rectangle(150, 118, 180, 40) };
                var lblErr = new Label { Text = "", Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Red, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(22, 166, 436, 24) };
                var btnOk = new Button { Text = "XAC NHAN", Bounds = new Rectangle(110, 204, 140, 42) };
                var btnCancel = new Button { Text = "HUY", Bounds = new Rectangle(270, 204, 100, 42) };
                Theme.StyleButton(btnOk, Theme.Cyan, Theme.CyanDark, 10f);
                Theme.StyleButton(btnCancel, Theme.Red, Theme.RedDark, 10f);

                btnCancel.Click += (s, e) => form.DialogResult = DialogResult.Cancel;
                btnOk.Click += async (s, e) =>
                {
                    string code = txt.Text.Trim();
                    if (code.Length != 6) { lblErr.Text = "Mã gồm 6 chữ số."; return; }
                    btnOk.Enabled = false;
                    lblErr.ForeColor = Theme.Cyan; lblErr.Text = "Đang kiểm tra...";
                    try
                    {
                        await NetworkManager.Instance.SendAsync(Packet.Create(PacketType.VerifyRegisterRequest,
                            new VerifyRegisterRequestDto { Username = username, Code = code }));
                        var pkt = await NetworkManager.Instance.WaitForPacketAsync(PacketType.VerifyRegisterResponse);
                        var res = pkt?.DeserializePayload<VerifyRegisterResponseDto>();
                        if (res != null && res.Success)
                        {
                            result = res.Message;
                            form.DialogResult = DialogResult.OK;
                            return;
                        }
                        lblErr.ForeColor = Theme.Red;
                        lblErr.Text = res?.Message ?? "Không nhận được phản hồi từ máy chủ!";
                    }
                    catch
                    {
                        lblErr.ForeColor = Theme.Red;
                        lblErr.Text = "Lỗi kết nối máy chủ!";
                    }
                    btnOk.Enabled = true;
                };

                form.Controls.AddRange(new Control[] { title, lblInfo, txt, lblErr, btnOk, btnCancel });
                form.AcceptButton = btnOk;
                form.CancelButton = btnCancel;
                form.ShowDialog(owner);
            }
            return result;
        }
    }
}
