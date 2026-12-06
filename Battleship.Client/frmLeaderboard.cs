using Battleship.Client.Services;
using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Battleship.Client;

// UserControl Bảng xếp hạng: lấy dữ liệu qua REST API của Supabase rồi hiện lên ListView.
// Dùng đồng bộ với các UserControl khác trong Lobby (Profile, joinRoom, RoomWait).
public class frmLeaderboard : UserControl
{
    private readonly Label lblTitle;
    private readonly ListView listView;
    private readonly Button btnRefresh;
    private readonly Button btnBack;
    private readonly Label lblStatus;
    private readonly LeaderboardService _service = new LeaderboardService();

    private static readonly Color RowEvenBg = Theme.InputBg;
    private static readonly Color RowOddBg = Color.FromArgb(11, 34, 64);
    private static readonly Color RowSelectedBg = Color.FromArgb(24, 68, 112);

    public frmLeaderboard()
    {
        this.Size = new Size(520, 489);
        this.BackColor = Theme.BgBottom;
        this.DoubleBuffered = true;
        this.SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

        lblTitle = new Label
        {
            Text = "LEADER BOARD",
            Location = new Point(12, 12),
            Size = new Size(this.Width - 24, 34),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
            ForeColor = Theme.Gold,
            Font = FontManager.GetFont(13.5f, FontStyle.Bold)
        };

        lblStatus = new Label
        {
            Location = new Point(14, 50),
            Size = new Size(this.Width - 28, 22),
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent,
            ForeColor = Theme.Muted,
            Font = FontManager.GetFont(8.5f, FontStyle.Regular),
            Text = "Đang tải bảng xếp hạng..."
        };

        listView = new ListView
        {
            Location = new Point(14, 78),
            Size = new Size(this.Width - 28, 354),
            View = View.Details,
            FullRowSelect = true,
            GridLines = false,
            BorderStyle = BorderStyle.None,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BackColor = Theme.InputBg,
            ForeColor = Theme.Text,
            OwnerDraw = true
        };
        listView.Columns.Add("#", 54, HorizontalAlignment.Center);
        listView.Columns.Add("PLAYER", 196, HorizontalAlignment.Left);
        listView.Columns.Add("WINS", 76, HorizontalAlignment.Center);
        listView.Columns.Add("LOSSES", 82, HorizontalAlignment.Center);
        listView.Columns.Add("SCORE", 84, HorizontalAlignment.Center);

        listView.DrawColumnHeader += ListView_DrawColumnHeader;
        listView.DrawItem += ListView_DrawItem;
        listView.DrawSubItem += ListView_DrawSubItem;

        int btnY = 444;
        int btnH = 34;
        int gap = 10;
        int halfW = (this.Width - 28 - gap) / 2;

        btnRefresh = new Button
        {
            Text = "REFRESH",
            Location = new Point(14, btnY),
            Size = new Size(halfW, btnH)
        };
        Theme.StyleButton(btnRefresh, Theme.CyanDark, Color.FromArgb(0, 76, 128), 9.5f);
        btnRefresh.Click += async (s, e) => await LoadAsync();

        btnBack = new Button
        {
            Text = "BACK",
            Location = new Point(14 + halfW + gap, btnY),
            Size = new Size(this.Width - 28 - halfW - gap, btnH)
        };
        Theme.StyleButton(btnBack, Theme.Slate, Theme.SlateDark, 9.5f);
        btnBack.Click += BtnBack_Click;

        Controls.Add(lblTitle);
        Controls.Add(lblStatus);
        Controls.Add(listView);
        Controls.Add(btnRefresh);
        Controls.Add(btnBack);

        Theme.ApplyRetroFont(this);

        // Mở UserControl là tự tải luôn
        Load += async (s, e) => await LoadAsync();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Theme.DrawCrtBackground(e.Graphics, this.ClientRectangle);
        using (var pen = new Pen(Theme.PanelBorder, 2))
        {
            e.Graphics.DrawRectangle(pen, listView.Left - 1, listView.Top - 1, listView.Width + 1, listView.Height + 1);
        }
    }

    private void ListView_DrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        using (var bgBrush = new SolidBrush(Theme.PanelBg))
        using (var borderPen = new Pen(Theme.InputBorder, 1))
        {
            e.Graphics.FillRectangle(bgBrush, e.Bounds);
            e.Graphics.DrawLine(borderPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        flags |= e.Header?.TextAlign == HorizontalAlignment.Center
            ? TextFormatFlags.HorizontalCenter
            : TextFormatFlags.Left;

        Rectangle textBounds = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? string.Empty, FontManager.GetFont(8.5f, FontStyle.Bold), textBounds, Theme.Gold, flags);
    }

    private void ListView_DrawItem(object? sender, DrawListViewItemEventArgs e)
    {
        e.DrawDefault = false;
    }

    private void ListView_DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.Item == null || e.SubItem == null) return;

        Color bg = e.Item.Selected
            ? RowSelectedBg
            : (e.ItemIndex % 2 == 0 ? RowEvenBg : RowOddBg);

        using (var bgBrush = new SolidBrush(bg))
        {
            e.Graphics.FillRectangle(bgBrush, e.Bounds);
        }

        Color fg = Theme.Text;
        if (e.ColumnIndex == 0)
        {
            if (e.ItemIndex == 0) fg = Theme.Gold;
            else if (e.ItemIndex == 1) fg = Theme.Cyan;
            else if (e.ItemIndex == 2) fg = Theme.Green;
            else fg = Theme.Muted;
        }
        else if (e.ColumnIndex == 4)
        {
            fg = Theme.Gold;
        }

        HorizontalAlignment align = listView.Columns[e.ColumnIndex].TextAlign;
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        flags |= align == HorizontalAlignment.Center
            ? TextFormatFlags.HorizontalCenter
            : TextFormatFlags.Left;

        Rectangle textBounds = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
        FontStyle style = (e.ColumnIndex == 0 || e.ColumnIndex == 4) ? FontStyle.Bold : FontStyle.Regular;
        TextRenderer.DrawText(e.Graphics, e.SubItem.Text, FontManager.GetFont(8.5f, style), textBounds, fg, flags);
    }

    private void BtnBack_Click(object? sender, EventArgs e)
    {
        this.Parent?.Controls.Remove(this);
        this.Dispose();
    }

    // Gọi REST rồi đổ dữ liệu vào ListView
    public async Task LoadAsync()
    {
        if (IsDisposed) return;

        btnRefresh.Enabled = false;
        lblStatus.ForeColor = Theme.Muted;
        lblStatus.Text = "Đang tải...";

        try
        {
            var list = await _service.GetTopAsync(10);
            if (IsDisposed) return;

            listView.BeginUpdate();
            listView.Items.Clear();
            int rank = 1;
            foreach (var p in list)
            {
                var item = new ListViewItem(rank.ToString());
                item.SubItems.Add(p.Username);
                item.SubItems.Add(p.Wins.ToString());
                item.SubItems.Add(p.Losses.ToString());
                item.SubItems.Add(p.Score.ToString());
                listView.Items.Add(item);
                rank++;
            }
            listView.EndUpdate();

            lblStatus.ForeColor = Theme.Green;
            lblStatus.Text = list.Count == 0 ? "Chưa có người chơi nào." : "Đã tải " + list.Count + " người chơi.";
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            // Mất mạng hoặc Supabase lỗi thì báo nhẹ nhàng, không cho app bị sập
            lblStatus.ForeColor = Theme.Red;
            lblStatus.Text = "Không tải được (kiểm tra mạng): " + ex.Message;
        }
        finally
        {
            if (!IsDisposed)
            {
                btnRefresh.Enabled = true;
            }
        }
    }
}
