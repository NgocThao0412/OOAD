using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;

namespace OOAD.Bakery.Modules;

/// <summary>UC8.1, UC8.2, UC8.3: stock, FIFO lots, minimum thresholds and alerts.</summary>
public sealed class StockPage : UserControl
{
    private readonly Account account;
    private readonly DataGridView grid = Theme.Grid();
    private readonly Label summary = Theme.Label("", 10, false, Theme.Muted);
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 20000 };
    private bool warningsOnly;
    private bool isBusy;

    public StockPage(Account account)
    {
        this.account = account;
        if (account.Role != "Admin")
            throw new UnauthorizedAccessException("Chỉ Admin được xem tồn kho và cảnh báo.");
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(FormsUi.Title("Quản lý tồn kho và cảnh báo"), 0, 0);

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(0, 4, 0, 0)
        };
        var details = ToolbarButton("Xem lô FIFO", 142, true);
        var threshold = ToolbarButton("Cài đặt ngưỡng", 180);
        var warnings = ToolbarButton("Xem cảnh báo", 158);
        var all = ToolbarButton("Tất cả sản phẩm", 165);
        var refresh = ToolbarButton("Tải lại", 105);
        details.Click += (_, _) => OpenLots();
        threshold.Click += (_, _) => EditMinimum();
        warnings.Click += (_, _) => { warningsOnly = true; Reload(); };
        all.Click += (_, _) => { warningsOnly = false; Reload(); };
        refresh.Click += (_, _) => Reload();
        bar.Controls.AddRange(new Control[] { details, threshold, warnings, all, refresh });
        layout.Controls.Add(bar, 0, 1);

        summary.Dock = DockStyle.Fill;
        summary.TextAlign = ContentAlignment.MiddleLeft;
        summary.AutoSize = false;
        layout.Controls.Add(summary, 0, 2);
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.ColumnHeadersHeight = 45;
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        layout.Controls.Add(grid, 0, 3);
        Controls.Add(layout);

        timer.Tick += (_, _) => { if (Visible && !isBusy && !IsDisposed) Reload(false); };
        Disposed += (_, _) => timer.Dispose();
        Reload();
        timer.Start();
    }

    private static Button ToolbarButton(string label, int width, bool primary = false)
    {
        var button = Theme.Button(label, primary);
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowOnly;
        button.MinimumSize = new Size(width, 42);
        button.Width = width;
        button.Height = 42;
        button.Padding = new Padding(10, 0, 10, 0);
        button.Margin = new Padding(0, 0, 10, 5);
        return button;
    }

    private DataRowView? Selected() => grid.CurrentRow?.DataBoundItem as DataRowView;

    private void Reload(bool showErrors = true)
    {
        try
        {
            int selectedId = Selected() is DataRowView old ? Convert.ToInt32(old["MaSP"]) : 0;
            DataTable stocks = StockService.ListStocks(account);
            var view = stocks.DefaultView;
            if (warningsOnly) view.RowFilter = "CanhBao <> 'Bình thường'";
            grid.DataSource = view;

            foreach (DataGridViewColumn col in grid.Columns)
            {
                col.Visible = col.Name != "MaSP";
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            }
            SetColumn("TenSP", "Tên sản phẩm", 210);
            SetColumn("NguongTon", "Ngưỡng tối thiểu", 96);
            SetColumn("TonThucTe", "Tồn thực tế", 95);
            SetColumn("TonKhaDung", "Tồn khả dụng", 100);
            SetColumn("TonHetHan", "Tồn hết hạn", 95);
            SetColumn("CanhBao", "Cảnh báo", 115);
            SetColumn("TT", "Trạng thái sản phẩm", 105);

            if (selectedId > 0)
                foreach (DataGridViewRow row in grid.Rows)
                    if (row.DataBoundItem is DataRowView data && Convert.ToInt32(data["MaSP"]) == selectedId)
                    {
                        row.Selected = true;
                        grid.CurrentCell = row.Cells["TenSP"];
                        break;
                    }

            summary.Text = warningsOnly
                ? view.Count == 0
                    ? "Hiện không có sản phẩm cần cảnh báo. Số liệu lấy trực tiếp từ SQL Server."
                    : $"Có {view.Count} sản phẩm cần cảnh báo (tồn khả dụng <= ngưỡng hoặc bằng 0)."
                : $"Có {view.Count} sản phẩm. Tồn khả dụng không tính các lô đã hết hạn. Tự tải lại mỗi 20 giây.";
        }
        catch (Exception ex)
        {
            summary.Text = "Không thể tải dữ liệu tồn kho.";
            if (showErrors) FormsUi.Error(ex);
        }
    }

    private void SetColumn(string name, string caption, float weight)
    {
        if (!grid.Columns.Contains(name)) return;
        var col = grid.Columns[name]!;
        col.HeaderText = caption;
        col.FillWeight = weight;
    }

    private void OpenLots()
    {
        var current = Selected();
        if (current is null)
        {
            MessageBox.Show("Hãy chọn sản phẩm cần xem lô FIFO.", "Thông báo");
            return;
        }
        try
        {
            isBusy = true;
            int productId = Convert.ToInt32(current["MaSP"]);
            string productName = Convert.ToString(current["TenSP"]) ?? "";
            using var modal = new Form
            {
                Text = "Chi tiết lô FIFO",
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(1000, 620),
                MinimumSize = new Size(760, 480),
                BackColor = Theme.Background
            };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(14) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.Controls.Add(FormsUi.Title($"Lô FIFO – {productName}"), 0, 0);
            var lots = Theme.Grid();
            lots.DataSource = StockService.LotsForProduct(account, productId);
            lots.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
            foreach (DataGridViewColumn col in lots.Columns)
            {
                col.HeaderText = col.Name switch
                {
                    "MaLo" => "Mã lô", "MaCTPN" => "CT phiếu nhập", "NgayNhap" => "Ngày nhập",
                    "NgayHetHan" => "Ngày hết hạn", "SLNhap" => "SL nhập", "SLCon" => "SL còn",
                    "GiaVon" => "Giá vốn", "TrangThai" => "Trạng thái", _ => col.HeaderText
                };
            }
            if (lots.Columns.Contains("NgayNhap")) lots.Columns["NgayNhap"]!.DefaultCellStyle.Format = "dd/MM/yyyy";
            if (lots.Columns.Contains("NgayHetHan")) lots.Columns["NgayHetHan"]!.DefaultCellStyle.Format = "dd/MM/yyyy";
            if (lots.Columns.Contains("GiaVon")) lots.Columns["GiaVon"]!.DefaultCellStyle.Format = "N0";
            layout.Controls.Add(lots, 0, 1);
            var tip = Theme.Label(lots.Rows.Count == 0
                ? "Sản phẩm chưa có lô nhập kho."
                : "Thứ tự ưu tiên FIFO: Ngày nhập tăng dần, sau đó đến mã lô. Lô hết hạn không được xuất bán.", 10, false, Theme.Muted);
            tip.Dock = DockStyle.Fill;
            layout.Controls.Add(tip, 0, 2);
            modal.Controls.Add(layout);
            modal.ShowDialog(FindForm());
        }
        catch (Exception ex) { FormsUi.Error(ex); }
        finally { isBusy = false; }
    }

    private void EditMinimum()
    {
        var current = Selected();
        if (current is null)
        {
            MessageBox.Show("Hãy chọn sản phẩm cần đặt ngưỡng tồn.", "Thông báo");
            return;
        }
        if (account.Role != "Admin")
        {
            MessageBox.Show("Chỉ Admin được cài đặt ngưỡng tồn kho.", "Không đủ quyền");
            return;
        }
        try
        {
            isBusy = true;
            int productId = Convert.ToInt32(current["MaSP"]);
            string productName = Convert.ToString(current["TenSP"]) ?? "";
            using var modal = new Form();
            var ui = FormsUi.EditorLayout(modal, "Cài đặt ngưỡng tồn kho", 2);
            // UC8.2: hien du nhan tieng Viet, khong bi cat chu.
            ui.ColumnStyles[0].Width = 235;
            modal.ClientSize = new Size(740, 320);
            modal.MinimumSize = new Size(700, 350);
            modal.AutoScroll = false;
            var name = Theme.Label(productName, 10, true, Theme.AccentDark);
            name.Dock = DockStyle.Fill;
            var minimum = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 100000000,
                Value = Math.Max(0, Convert.ToDecimal(current["NguongTon"])),
                Font = new Font("Segoe UI", 11)
            };
            FormsUi.AddField(ui, 1, "Sản phẩm", name);
            FormsUi.AddField(ui, 2, "Ngưỡng tồn kho tối thiểu", minimum);
                        // FIX_UC8_LABEL_V2: display the entire threshold label on two lines.
            if (ui.GetControlFromPosition(0, 2) is Label minimumLabelV2)
            {
                minimumLabelV2.Text = "Ng\u01b0\u1ee1ng t\u1ed3n kho" + Environment.NewLine + "t\u1ed1i thi\u1ec3u";
                minimumLabelV2.AutoSize = false;
                minimumLabelV2.Dock = DockStyle.Fill;
                minimumLabelV2.TextAlign = ContentAlignment.MiddleLeft;
                minimumLabelV2.Margin = new Padding(0, 0, 8, 0);
            }
            ui.RowStyles[2].Height = Math.Max(ui.RowStyles[2].Height, 70);
            FormsUi.SaveButton(ui, 3, () =>
            {
                try
                {
                    StockService.SetMinimum(account, productId, Decimal.ToInt32(minimum.Value));
                    modal.DialogResult = DialogResult.OK;
                    modal.Close();
                }
                catch (Exception ex) { FormsUi.Error(ex); }
            });
            if (modal.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
        finally { isBusy = false; }
    }
}
