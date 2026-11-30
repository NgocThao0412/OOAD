using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;

namespace OOAD.Bakery.Modules;

// Order operations are persisted in SQL Server (no local state simulation).
internal static class OrderPreview
{
    // Always load current order data from SQL Server.
    internal static DataTable Orders => Load(@"SELECT d.MaDH,k.HoTen,d.NgayDat,d.TongTien,d.PTTT,d.TTThanhToan,d.TTDon,
        COALESCE(g.TTGiao, N'Chưa tạo giao nhận') AS TTGiao,
        d.LyDoHuy,y.TT AS TTHoanTien,y.PTNhanTien FROM DonHang d JOIN KhachHang k ON k.MaKH=d.MaKH
        LEFT JOIN GiaoNhan g ON g.MaDH=d.MaDH
        LEFT JOIN YeuCauHoanTien y ON y.MaDH=d.MaDH ORDER BY d.MaDH DESC", true);
    internal static DataTable Items => Load(@"SELECT ct.MaDH,s.TenSP,ct.SL,ct.DonGia,ct.ThanhTien AS TongTien
        FROM ChiTietDonHang ct JOIN SanPham s ON s.MaSP=ct.MaSP ORDER BY ct.MaCTDH");
    private static DataTable Load(string sql, bool key = false) {
        var t = Db.Table(sql);
        foreach (DataColumn c in t.Columns) c.ReadOnly = false;
        if (key) t.PrimaryKey = new[] { t.Columns["MaDH"]! };
        return t;
    }
}

// Hàm UI dùng chung với DeliveryPage.cs.
internal static class PreviewUi
{
    internal static System.Windows.Forms.Button Button(string text, bool primary, Action click, int width = 115) {
        var b = Theme.Button(text, primary);
        b.AutoSize = true; b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        b.MinimumSize = new Size(width, 42); b.Padding = new Padding(14, 5, 14, 5);
        b.Margin = new Padding(0, 0, 10, 6);
        b.Click += (_, _) => click();
        return b;
    }
    internal static TableLayoutPanel Page(Control owner, string heading, bool preview = true) {
        owner.BackColor = Theme.Background;
        var ui = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 4 };
        for (int i = 0; i < 3; i++) ui.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ui.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = FormsUi.Title(heading);
        title.Padding = new Padding(0, 6, 0, 10);
        title.MinimumSize = title.GetPreferredSize(Size.Empty);
        ui.Controls.Add(title, 0, 0); owner.Controls.Add(ui);
        return ui;
    }
    internal static FlowLayoutPanel Bar() => new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(0, 8, 0, 4) };
    internal static void Grid(DataGridView g) {
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        g.ColumnHeadersDefaultCellStyle.WrapMode = g.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
    }
    internal static bool Editor(IWin32Window owner, string title, (string Label, Control Field)[] fields, string caption, Action confirm, bool sample = true) {
        using var form = new Form { AutoScaleMode = AutoScaleMode.Font, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var ui = FormsUi.EditorLayout(form, title, fields.Length);
        if (sample) form.Text += " (minh họa)";
        for (int i = 0; i < fields.Length; i++) FormsUi.AddField(ui, i + 1, fields[i].Label, fields[i].Field);
        var save = Button(caption, true, () => {
            try { confirm(); form.DialogResult = DialogResult.OK; }
            catch (Exception ex) { FormsUi.Error(ex); }
        }, 165);
        ui.Controls.Add(save, 1, fields.Length + 1);
        ui.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ui.ColumnStyles[0].SizeType = SizeType.AutoSize;
        foreach (RowStyle r in ui.RowStyles) r.SizeType = SizeType.AutoSize;
        foreach (Control c in ui.Controls) {
            c.Margin = new Padding(0, 8, 12, 8);
            c.Dock = DockStyle.None;
            c.Anchor = c is Label ? AnchorStyles.Left : AnchorStyles.Left | AnchorStyles.Right;
            if (c is not Label && c != save)
                c.MinimumSize = new Size(260, Math.Max(c.MinimumSize.Height, c.PreferredSize.Height));
        }
        save.Anchor = AnchorStyles.Right; form.MinimumSize = Size.Empty;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        int width = Math.Max(1, Math.Min(820, area.Width - 100));
        form.ClientSize = new Size(width, 300);
        int height = Math.Max(280, ui.GetPreferredSize(new Size(width, 0)).Height + 25);
        form.ClientSize = new Size(width, Math.Max(1, Math.Min(height, area.Height - 100)));
        return form.ShowDialog(owner) == DialogResult.OK;
    }
    internal static ComboBox Combo(params string[] values) {
        var c = FormsUi.Combo(); c.Items.AddRange(values);
        if (values.Length > 0) c.SelectedIndex = 0;
        return c;
    }
    internal static Label Value(string text) => Theme.Label(text, 10, true);
}

public sealed class OperationPage : UserControl
{
    private readonly bool receiving;
    private readonly Account account;
    private readonly DataGridView grid = Theme.Grid();
    private readonly TextBox search = Theme.TextInput(300);
    public OperationPage(Account a, bool receipt) {
        account = a; receiving = receipt;
        var ui = PreviewUi.Page(this, receiving ? "Quản lý nhập kho" : "Quản lý đơn hàng", !receiving);
        var bar = PreviewUi.Bar();
        if (!receiving) {
            search.PlaceholderText = "Mã đơn hoặc tên khách hàng";
            search.AutoSize = false; search.Height = 42;
            search.Margin = new Padding(0, 0, 10, 6);
            bar.Controls.AddRange(new Control[] { search, PreviewUi.Button("Tra cứu", false, () => Reload(true)),
                PreviewUi.Button("Xử lý đơn hàng", false, ShowOrderDetail) });
            search.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reload(true); } };
            grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ShowOrderDetail(); };
            VisibleChanged += (_, _) => { if (Visible) Reload(); };
        }
        else {
            bar.Controls.Add(PreviewUi.Button("+ Nhập hàng", true, Receive));
            bar.Controls.Add(PreviewUi.Button("Tải lại", false, () => { search.Clear(); Reload(); }));
        }
        ui.Controls.Add(bar, 0, 2);
        PreviewUi.Grid(grid); ui.Controls.Add(grid, 0, 3);
        Reload();
    }
    private void Reload(bool notifyEmpty = false) {
        try {
            if (receiving)
                grid.DataSource = Db.Table(@"SELECT pn.MaPN,pn.NgayNhap,n.TenNCC,nv.HoTen,pn.TongTien,pn.TT
                    FROM PhieuNhapKho pn JOIN NhaCungCap n ON n.MaNCC=pn.MaNCC JOIN NhanVien nv ON nv.MaNV=pn.MaNV ORDER BY pn.MaPN DESC");
            else {
                var orders = OrderPreview.Orders;
                var t = orders.Clone();
                string q = search.Text.Trim();
                foreach (DataRow row in orders.Rows)
                    if (q == "" || row["MaDH"].ToString() == q || row["HoTen"].ToString()!.Contains(q, StringComparison.OrdinalIgnoreCase)) t.ImportRow(row);
                grid.DataSource = t;
                for (int i = 8; i < grid.Columns.Count; i++) grid.Columns[i].Visible = false;
            }
            var headers = receiving ? new[] { "Mã phiếu nhập", "Ngày nhập", "Nhà cung cấp", "Nhân viên", "Tổng tiền", "Trạng thái" }
                : new[] { "Mã đơn hàng", "Khách hàng", "Ngày đặt", "Tổng tiền", "Phương thức thanh toán", "Trạng thái thanh toán", "Trạng thái đơn hàng", "Trạng thái giao nhận" };
            for (int i = 0; i < headers.Length; i++) grid.Columns[i].HeaderText = headers[i];
            grid.Columns["TongTien"]!.DefaultCellStyle.Format = "#,0.##";
            grid.Columns[receiving ? "NgayNhap" : "NgayDat"]!.DefaultCellStyle.Format = "dd/MM/yyyy HH:mm";
            if (!receiving && notifyEmpty && grid.Rows.Count == 0) MessageBox.Show("Không tìm thấy kết quả.", "Tra cứu đơn hàng");
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void ShowOrderDetail() {
        if (grid.CurrentRow?.DataBoundItem is not DataRowView selected) { MessageBox.Show("Vui lòng chọn đơn hàng."); return; }
        var row = OrderPreview.Orders.Rows.Find(selected["MaDH"])!;
        int id = (int)row["MaDH"];
        string title = $"Chi tiết đơn hàng #{id}";
        var area = Screen.FromControl(this).WorkingArea;
        using var form = new Form { Text = title, StartPosition = FormStartPosition.CenterParent,
            AutoScaleMode = AutoScaleMode.Font, AutoScroll = true, ClientSize = new Size(Math.Max(1, Math.Min(1040, area.Width - 100)),
                Math.Max(1, Math.Min(720, area.Height - 100))) };
        var ui = PreviewUi.Page(form, title);
        ui.Dock = DockStyle.Top; ui.AutoSize = true;
        ui.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ui.RowStyles[2].SizeType = SizeType.Absolute; ui.RowStyles[2].Height = 190;
        ui.RowStyles[3].SizeType = SizeType.AutoSize;
        ui.ColumnCount = 2;
        for (int i = 0; i < 2; i++) ui.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        ui.SetColumnSpan(ui.GetControlFromPosition(0, 0)!, 2);
        void AddWide(Control c, int index) { ui.Controls.Add(c, 0, index); ui.SetColumnSpan(c, 2); }

        string refund = row["TTHoanTien"].ToString() ?? "";
        var left = Theme.Label($"Khách hàng: {row["HoTen"]}\nNgày đặt: {row["NgayDat"]:dd/MM/yyyy HH:mm}\nTổng tiền: {row["TongTien"]:#,0.##} đ\nPhương thức thanh toán: {row["PTTT"]}");
        var right = Theme.Label($"Trạng thái thanh toán: {row["TTThanhToan"]}\nTrạng thái đơn hàng: {row["TTDon"]}\nTrạng thái giao nhận: {row["TTGiao"]}\nLý do hủy: {row["LyDoHuy"]}\nTrạng thái hoàn tiền: {(refund == "" ? "Chưa có yêu cầu" : refund)}");
        left.Margin = right.Margin = new Padding(0, 8, 12, 12);
        ui.Controls.Add(left, 0, 1); ui.Controls.Add(right, 1, 1);
        void FitInfo() => left.MaximumSize = right.MaximumSize =
            new Size(Math.Max(1, (form.ClientSize.Width - ui.Padding.Horizontal - 40) / 2 - 16), 0);
        form.ClientSizeChanged += (_, _) => FitInfo(); FitInfo();

        var details = Theme.Grid();
        AddWide(details, 2);
        details.DataSource = new DataView(OrderPreview.Items, $"MaDH = {id}", "", DataViewRowState.CurrentRows)
            .ToTable(false, "TenSP", "SL", "DonGia", "TongTien");
        PreviewUi.Grid(details);
        var columns = new[] { ("Tên sản phẩm", 160), ("Số lượng", 70), ("Đơn giá", 90), ("Thành tiền", 100) };
        for (int i = 0; i < columns.Length; i++) {
            var col = details.Columns[i];
            col.HeaderText = columns[i].Item1; col.FillWeight = columns[i].Item2;
            if (i >= 2) col.DefaultCellStyle.Format = "#,0.##";
        }
        details.Margin = new Padding(0, 0, 0, 10);
        form.Shown += (_, _) => {
            int height = details.ColumnHeadersHeight + details.Margin.Vertical + 24 + details.Rows.Cast<DataGridViewRow>().Sum(r => r.Height);
            ui.RowStyles[2].Height = Math.Max(190, height);
            ui.PerformLayout();
        };

        var bar = PreviewUi.Bar();
        void ActionButton(string caption, Action action, bool primary = false) => bar.Controls.Add(PreviewUi.Button(caption, primary, action));
        void Done(string message) { MessageBox.Show(form, message, "Kết quả"); form.DialogResult = DialogResult.OK; }
        void EditOrder(string dialogTitle, string caption, string message, Action confirm, params (string, Control)[] fields) {
            var all = new[] { ("Mã đơn hàng", (Control)PreviewUi.Value(id.ToString())) }.Concat(fields).ToArray();
            if (PreviewUi.Editor(form, dialogTitle, all, caption, confirm, sample: false)) Done(message);
        }
        ActionButton("Xử lý đơn hàng", () => {
            if (MessageBox.Show(form, "Xác nhận xử lý đơn hàng và xuất kho FIFO?", "Xác nhận xử lý", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try {
                OperationsService.ProcessExistingOrder(account, id);
                Done("Đã xử lý đơn hàng và xuất kho FIFO vào SQL Server.");
            } catch (Exception ex) { FormsUi.Error(ex); }
        }, true);
        ActionButton("Hủy đơn hàng", () => {
            var reason = FormsUi.Field(row["LyDoHuy"].ToString() ?? "");
            reason.Multiline = true; reason.MinimumSize = new Size(260, 75);
            EditOrder("Hủy đơn hàng", "Xác nhận hủy", "Đã hủy đơn và hoàn tồn kho (nếu đã phân bổ) vào SQL Server.",
                () => OperationsService.CancelExistingOrder(account, id, reason.Text), ("Lý do hủy", reason));
        });
        ActionButton("Hoàn tiền", () => {
            var method = PreviewUi.Combo("Tiền mặt", "Chuyển khoản");
            if (method.Items.Contains(row["PTTT"].ToString())) method.SelectedItem = row["PTTT"].ToString();
            EditOrder("Yêu cầu hoàn tiền", "Gửi yêu cầu", "Đã lưu yêu cầu hoàn tiền ở trạng thái Chờ duyệt trong SQL Server.",
                () => OperationsService.RequestRefund(account, id, method.Text),
                ("Số tiền yêu cầu", PreviewUi.Value($"{row["TongTien"]:#,0.##} đ")), ("Phương thức nhận tiền", method));
        });
        ActionButton("Đóng", form.Close); AddWide(bar, 3);
        if (form.ShowDialog(FindForm()) == DialogResult.OK) Reload();
    }
    private void Receive() {
        try {
            var parties = OperationsService.Suppliers();
            var products = OperationsService.Products();
            if (parties.Rows.Count == 0 || products.Rows.Count == 0) throw new InvalidOperationException("Cần có đối tác và sản phẩm đang bán trước khi lập chứng từ.");
            var party = FormsUi.Combo(); party.DataSource = parties; party.ValueMember = "MaNCC"; party.DisplayMember = "TenNCC";
            var item = FormsUi.Combo(); item.DataSource = products; item.ValueMember = "MaSP"; item.DisplayMember = "TenSP";
            var quantity = FormsUi.Field("1"); var cost = FormsUi.Field("0");
            var expiry = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(2) };
            if (PreviewUi.Editor(this, "Lập phiếu nhập và tạo lô", new (string, Control)[] { ("Nhà cung cấp", party), ("Sản phẩm", item),
                ("Số lượng", quantity), ("Giá vốn / chiếc", cost), ("Ngày hết hạn", expiry) }, "Lưu thay đổi", () =>
            {
                if (!int.TryParse(quantity.Text, out int qty) || qty <= 0) throw new ArgumentException("Số lượng phải là số nguyên dương.");
                if (!decimal.TryParse(cost.Text, out decimal c)) throw new ArgumentException("Giá vốn không hợp lệ.");
                int id = OperationsService.Receive(account, Convert.ToInt32(party.SelectedValue), Convert.ToInt32(item.SelectedValue), qty, c, expiry.Value);
                MessageBox.Show($"Đã lưu chứng từ mã {id} vào SQL Server.", "Thành công");
            }, sample: false)) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
}
public sealed class StockReportPage:UserControl
{
    private readonly DataGridView grid=Theme.Grid();
    private readonly DateTimePicker start=new(){Format=DateTimePickerFormat.Short};
    private readonly DateTimePicker end=new(){Format=DateTimePickerFormat.Short};
    public StockReportPage()
    {
        BackColor=Theme.Background;
        start.Value=DateTime.Today.AddDays(-30);end.Value=DateTime.Today;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),RowCount=3};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        Controls.Add(layout);
        layout.Controls.Add(FormsUi.Title("Báo cáo Nhập – Xuất – Tồn theo kỳ"),0,0);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Fill};
        bar.Controls.Add(Theme.Label("Từ ngày:"));bar.Controls.Add(start);
        bar.Controls.Add(Theme.Label("Đến ngày:"));bar.Controls.Add(end);
        var button=Theme.Button("Xem báo cáo",true);button.Click+=(_,_)=>Reload();bar.Controls.Add(button);
        layout.Controls.Add(bar,0,1);layout.Controls.Add(grid,0,2);Reload();
    }
    private void Reload()
    {
        try{grid.DataSource=OperationsService.StockByPeriod(start.Value,end.Value);}
        catch(Exception ex){FormsUi.Error(ex);}
    }
}
