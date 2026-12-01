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
    private readonly DateTimePicker receiptStart = new() { Format=DateTimePickerFormat.Short, ShowCheckBox=true, Checked=false };
    private readonly DateTimePicker receiptEnd = new() { Format=DateTimePickerFormat.Short, ShowCheckBox=true, Checked=false };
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
            search.PlaceholderText="Mã phiếu / mã hoặc tên NCC";
            search.AutoSize=false;search.Height=42;search.Margin=new Padding(0,0,10,6);
            var filters=PreviewUi.Bar();filters.Controls.Add(search);
            receiptStart.Width=125;receiptEnd.Width=125;
            filters.Controls.Add(Theme.Label("Từ ngày"));filters.Controls.Add(receiptStart);
            filters.Controls.Add(Theme.Label("Đến ngày"));filters.Controls.Add(receiptEnd);
            filters.Controls.Add(PreviewUi.Button("Tra cứu",false,()=>Reload(true)));
            filters.Controls.Add(PreviewUi.Button("Làm mới",false,()=>{search.Clear();receiptStart.Checked=receiptEnd.Checked=false;Reload();}));
            ui.Controls.Add(filters,0,1);
            search.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Reload(true);}};
            bool canWrite=AuthService.CanManageCatalog(account);
            bar.Controls.Add(PreviewUi.Button("+ Nhập hàng",true,Receive));
            bar.Controls.Add(PreviewUi.Button("Sửa phiếu",false,EditSelectedReceipt));
            bar.Controls.Add(PreviewUi.Button("Hủy phiếu",false,CancelReceipt));
            bar.Controls.Add(PreviewUi.Button("Xem chi tiết",false,ShowReceiptDetail));
            bar.Controls.Add(PreviewUi.Button("Hoàn tất phiếu",false,CompleteReceipt));
            foreach(Control c in bar.Controls)if(c.Text!="Xem chi tiết")c.Enabled=canWrite;
            grid.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0)ShowReceiptDetail();};
        }
        ui.Controls.Add(bar, 0, 2);
        PreviewUi.Grid(grid); ui.Controls.Add(grid, 0, 3);
        Reload();
    }
    private void Reload(bool notifyEmpty = false) {
        try {
            if (receiving)
                grid.DataSource=OperationsService.Receipts(search.Text,receiptStart.Checked?receiptStart.Value:null,receiptEnd.Checked?receiptEnd.Value:null);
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
            if (receiving && notifyEmpty && grid.Rows.Count == 0) MessageBox.Show("Không tìm thấy kết quả.", "Tra cứu phiếu nhập kho");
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
    private int SelectedReceiptId() {
        if(grid.CurrentRow?.DataBoundItem is not DataRowView row)throw new InvalidOperationException("Vui lòng chọn phiếu nhập kho.");
        return Convert.ToInt32(row["MaPN"]);
    }
    private void Receive() => EditReceipt(null);
    private void EditSelectedReceipt() {
        try {
            var receipt=OperationsService.GetReceipt(SelectedReceiptId());
            if(receipt.Status!="Bản nháp")throw new InvalidOperationException("Chỉ sửa phiếu bản nháp.");
            EditReceipt(receipt);
        } catch(Exception ex){FormsUi.Error(ex);}
    }
    private void EditReceipt(OperationsService.ReceiptInfo? original) {
        try {
            var parties=OperationsService.Suppliers(); var products=OperationsService.Products();
            if(parties.Rows.Count==0 || products.Rows.Count==0)throw new InvalidOperationException("Cần có nhà cung cấp và sản phẩm đang bán.");
            if(original is not null) {
                foreach(var old in original.Lines)
                    if(!products.AsEnumerable().Any(r=>Convert.ToInt32(r["MaSP"])==old.ProductId))
                        products.Rows.Add(old.ProductId,old.Name,0m);
            }
            string title=original is null?"Lập phiếu nhập kho mới":$"Sửa phiếu nhập kho #{original.Id}";
            using var form=new Form {Text=title,StartPosition=FormStartPosition.CenterParent,AutoScaleMode=AutoScaleMode.Font,
                ClientSize=new Size(860,470),MinimumSize=new Size(600,390)};
            var ui=PreviewUi.Page(form,title,false);
            var party=FormsUi.Combo();party.Dock=DockStyle.None;party.Width=300;
            party.DataSource=parties;party.ValueMember="MaNCC";party.DisplayMember="TenNCC";
            if(original is not null)party.SelectedValue=original.SupplierId;
            var header=PreviewUi.Bar();header.Controls.Add(Theme.Label("Nhà cung cấp"));header.Controls.Add(party);
            ui.Controls.Add(header,0,1);
            var lines=Theme.Grid();PreviewUi.Grid(lines);lines.ReadOnly=false;lines.AllowUserToAddRows=false;lines.AllowUserToDeleteRows=false;
            lines.SelectionMode=DataGridViewSelectionMode.CellSelect;lines.MultiSelect=false;
            lines.Columns.Add(new DataGridViewComboBoxColumn {Name="Product",HeaderText="Sản phẩm",DataSource=products,
                ValueMember="MaSP",DisplayMember="TenSP",ValueType=typeof(int),FillWeight=200});
            lines.Columns.Add(new DataGridViewTextBoxColumn {Name="Quantity",HeaderText="Số lượng"});
            lines.Columns.Add(new DataGridViewTextBoxColumn {Name="Cost",HeaderText="Giá vốn / chiếc"});
            lines.DataError+=(_,e)=>{e.ThrowException=false;FormsUi.Error(new ArgumentException("Dữ liệu dòng sản phẩm không hợp lệ."));};
            if(original is not null)foreach(var line in original.Lines)lines.Rows.Add(line.ProductId,line.Quantity,line.Cost);
            if(lines.Rows.Count==0)lines.Rows.Add(Convert.ToInt32(products.Rows[0]["MaSP"]),1,0m);
            var bar=PreviewUi.Bar();
            bar.Controls.Add(PreviewUi.Button("+ Thêm dòng",false,()=>{lines.Rows.Add(null,1,0m);}));
            bar.Controls.Add(PreviewUi.Button("Bỏ dòng",false,()=>{
                if(lines.CurrentRow is not null && MessageBox.Show(form,"Bỏ dòng sản phẩm đang chọn khỏi bản nháp?","Xác nhận",MessageBoxButtons.YesNo)==DialogResult.Yes)
                    lines.Rows.RemoveAt(lines.CurrentRow.Index);
            }));
            bar.Controls.Add(PreviewUi.Button("Lưu bản nháp",true,()=>{
                try {
                    if(!lines.EndEdit())throw new ArgumentException("Dữ liệu dòng sản phẩm không hợp lệ.");
                    if(party.SelectedValue is not int supplier)throw new ArgumentException("Chọn nhà cung cấp.");
                    var items=new List<OperationsService.ReceiptLineInput>();
                    foreach(DataGridViewRow row in lines.Rows) {
                        if(row.Cells["Product"].Value is not int product)throw new ArgumentException("Chọn sản phẩm cho từng dòng.");
                        if(!int.TryParse(Convert.ToString(row.Cells["Quantity"].Value),out int qty)||qty<=0)
                            throw new ArgumentException("Số lượng phải là số nguyên dương.");
                        if(!decimal.TryParse(Convert.ToString(row.Cells["Cost"].Value),out decimal cost)||cost<0)
                            throw new ArgumentException("Giá vốn không hợp lệ.");
                        items.Add(new OperationsService.ReceiptLineInput(product,qty,cost));
                    }
                    int id=OperationsService.SaveReceiptDraft(account,original,supplier,items);
                    MessageBox.Show(form,$"Đã lưu bản nháp phiếu nhập #{id}.","Thành công");form.DialogResult=DialogResult.OK;
                }catch(Exception ex){FormsUi.Error(ex);}
            }));
            bar.Controls.Add(PreviewUi.Button("Đóng",false,form.Close));
            ui.Controls.Add(bar,0,2);ui.Controls.Add(lines,0,3);
            if(form.ShowDialog(FindForm())==DialogResult.OK)Reload();
        }catch(Exception ex){FormsUi.Error(ex);}
    }
    private void ShowReceiptDetail() {
        try {
            var receipt=OperationsService.GetReceipt(SelectedReceiptId());
            string title=$"Chi tiết phiếu nhập kho #{receipt.Id}";
            using var form=new Form {Text=title,StartPosition=FormStartPosition.CenterParent,AutoScaleMode=AutoScaleMode.Font,
                ClientSize=new Size(860,450),MinimumSize=new Size(600,350)};
            var ui=PreviewUi.Page(form,title,false);
            ui.Controls.Add(Theme.Label($"Nhà cung cấp: {receipt.Supplier}\nNhân viên: {receipt.Employee}\nNgày nhập/lập: {receipt.Date:dd/MM/yyyy HH:mm}\nTổng tiền: {receipt.Total:#,0.##} đ\nTrạng thái: {receipt.Status}"),0,1);
            var bar=PreviewUi.Bar();bar.Controls.Add(PreviewUi.Button("Đóng",false,form.Close));ui.Controls.Add(bar,0,2);
            var detail=Theme.Grid();PreviewUi.Grid(detail);
            var table=new DataTable();table.Columns.Add("Mã SP",typeof(int));table.Columns.Add("Tên sản phẩm");
            table.Columns.Add("Số lượng",typeof(int));table.Columns.Add("Giá vốn",typeof(decimal));table.Columns.Add("Thành tiền",typeof(decimal));
            table.Columns.Add("HSD sớm nhất");
            foreach(var line in receipt.Lines)table.Rows.Add(line.ProductId,line.Name,line.Quantity,line.Cost,line.Quantity*line.Cost,
                line.Expiry?.ToString("dd/MM/yyyy")??"Chưa xác định");
            ui.Controls.Add(detail,0,3);
            detail.BindingContext=form.BindingContext;
            detail.DataSource=table;

            if(detail.Columns.Contains("Giá vốn"))
                detail.Columns["Giá vốn"]!.DefaultCellStyle.Format="#,0.##";

            if(detail.Columns.Contains("Thành tiền"))
                detail.Columns["Thành tiền"]!.DefaultCellStyle.Format="#,0.##";

            form.ShowDialog(FindForm());
        }catch(Exception ex){FormsUi.Error(ex);}
    }
    private void CancelReceipt() {
        try {
            var receipt=OperationsService.GetReceipt(SelectedReceiptId());
            if(receipt.Status!="Bản nháp")throw new InvalidOperationException("Chỉ hủy phiếu bản nháp.");
            if(MessageBox.Show($"Xác nhận hủy phiếu nhập #{receipt.Id}?","Xác nhận hủy",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            OperationsService.CancelReceipt(account,receipt);MessageBox.Show("Đã hủy phiếu nhập kho.","Thành công");Reload();
        }catch(Exception ex){FormsUi.Error(ex);}
    }
    private void CompleteReceipt() {
        try {
            var receipt=OperationsService.GetReceipt(SelectedReceiptId());
            if(receipt.Status!="Bản nháp")throw new InvalidOperationException("Chỉ hoàn tất phiếu bản nháp.");
            if(receipt.Lines.Count==0)throw new InvalidOperationException("Phiếu không có sản phẩm.");
            var fields=new List<(string Label,Control Field)>();var dates=new Dictionary<int,DateTimePicker>();
            foreach(var line in receipt.Lines) {
                var date=new DateTimePicker {Format=DateTimePickerFormat.Short,MinDate=DateTime.Today,Value=DateTime.Today.AddDays(2)};
                dates.Add(line.Id,date);fields.Add(($"HSD - {line.Name}",date));
            }
            if(PreviewUi.Editor(this,$"Hoàn tất phiếu nhập #{receipt.Id}",fields.ToArray(),"Xác nhận hoàn tất",()=>{
                OperationsService.CompleteReceipt(account,receipt,dates.ToDictionary(x=>x.Key,x=>x.Value.Value));
                MessageBox.Show("Đã hoàn tất phiếu nhập và tạo lô hàng.","Thành công");
            },sample:false))Reload();
        }catch(Exception ex){FormsUi.Error(ex);}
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
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=2};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        Controls.Add(layout);
        layout.Controls.Add(FormsUi.Title("Thống kê & báo cáo"),0,0);

        var tabs=new TabControl{Dock=DockStyle.Fill};
        tabs.TabPages.Add(BuildOrderRevenueTab());
        tabs.TabPages.Add(BuildBestSellingTab());
        tabs.TabPages.Add(BuildReceivingStatsTab());
        tabs.TabPages.Add(BuildConsolidatedReportTab());
        tabs.TabPages.Add(BuildStockTab());
        layout.Controls.Add(tabs,0,1);
    }

    private static TabPage BuildOrderRevenueTab()
    {
        var page=new TabPage("Đơn hàng & doanh thu"){BackColor=Theme.Background,Padding=new Padding(8)};
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(8)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,92));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,45));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,55));
        page.Controls.Add(layout);

        var filters=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,Padding=new Padding(0,6,0,0)};
        var start=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today.AddDays(-30),Width=130};
        var end=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today,Width=130};
        var view=Theme.Button("Xem thống kê",true);
        filters.Controls.AddRange(new Control[]{Theme.Label("Từ ngày:"),start,Theme.Label("Đến ngày:"),end,view});
        layout.Controls.Add(filters,0,0);

        var metrics=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        metrics.Controls.Add(ReportMetric("TỔNG SỐ ĐƠN HÀNG"),0,0);
        metrics.Controls.Add(ReportMetric("TỔNG DOANH THU"),1,0);
        layout.Controls.Add(metrics,0,1);

        var chartPanel=ReportPanel("Biểu đồ doanh thu theo khoảng thời gian");
        layout.Controls.Add(chartPanel,0,2);

        var details=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2};
        details.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
        details.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        details.Controls.Add(Theme.Label("Chi tiết theo mốc thời gian"),0,0);
        var table=Theme.Grid();
        AddReportColumn(table,"ThoiGian","Thời gian");
        AddReportColumn(table,"SoDonHang","Số lượng đơn hàng");
        AddReportColumn(table,"DoanhThu","Doanh thu");
        details.Controls.Add(table,0,1);
        layout.Controls.Add(details,0,3);
        return page;
    }

    private static TabPage BuildBestSellingTab()
    {
        var page=new TabPage("Sản phẩm bán chạy"){BackColor=Theme.Background,Padding=new Padding(8)};
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,58));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,92));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        page.Controls.Add(layout);

        var filters=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,Padding=new Padding(0,6,0,0)};
        var start=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today.AddDays(-30),Width=130};
        var end=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today,Width=130};
        var sort=PreviewUi.Combo("Số lượng bán", "Doanh thu");
        sort.Width=160;
        var view=Theme.Button("Thống kê",true);
        filters.Controls.AddRange(new Control[]{Theme.Label("Từ ngày:"),start,Theme.Label("Đến ngày:"),end,
            Theme.Label("Sắp xếp theo:"),sort,view});
        layout.Controls.Add(filters,0,0);

        var summary=ReportPanel("Bảng xếp hạng sản phẩm bán chạy theo tiêu chí và khoảng thời gian đã chọn");
        layout.Controls.Add(summary,0,1);

        var table=Theme.Grid();
        AddReportColumn(table,"Hang","Xếp hạng",55);
        AddReportColumn(table,"MaSP","Mã sản phẩm",80);
        AddReportColumn(table,"TenSP","Tên sản phẩm",180);
        AddReportColumn(table,"DanhMuc","Danh mục",120);
        AddReportColumn(table,"SoLuongBan","Số lượng bán",100);
        AddReportColumn(table,"DoanhThu","Doanh thu",120);
        layout.Controls.Add(table,0,2);
        return page;
    }

    private static TabPage BuildReceivingStatsTab()
    {
        var page=new TabPage("Thống kê nhập kho"){BackColor=Theme.Background,Padding=new Padding(8)};
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(8)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,82));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,52));
        page.Controls.Add(layout);

        var filters=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,Padding=new Padding(0,6,0,0)};
        var start=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today.AddDays(-30),Width=130};
        var end=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today,Width=130};
        var view=Theme.Button("Thống kê",true);
        var detailsButton=Theme.Button("Xem chi tiết",false);
        filters.Controls.AddRange(new Control[]{Theme.Label("Từ ngày:"),start,Theme.Label("Đến ngày:"),end,view,detailsButton});
        layout.Controls.Add(filters,0,0);

        var metrics=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        metrics.Controls.Add(ReportMetric("SỐ ĐỢT NHẬP KHO"),0,0);
        metrics.Controls.Add(ReportMetric("TỔNG GIÁ TRỊ NHẬP"),1,0);
        layout.Controls.Add(metrics,0,1);

        var batches=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2};
        batches.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
        batches.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        batches.Controls.Add(Theme.Label("Danh sách các đợt nhập kho"),0,0);
        var batchGrid=Theme.Grid();
        AddReportColumn(batchGrid,"MaPN","Mã phiếu nhập",75);
        AddReportColumn(batchGrid,"NgayNhap","Ngày nhập",100);
        AddReportColumn(batchGrid,"NhaCungCap","Nhà cung cấp",140);
        AddReportColumn(batchGrid,"NhanVien","Nhân viên",120);
        AddReportColumn(batchGrid,"TongTien","Tổng tiền",100);
        batches.Controls.Add(batchGrid,0,1);
        layout.Controls.Add(batches,0,2);

        var items=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2};
        items.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
        items.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        items.Controls.Add(Theme.Label("Chi tiết sản phẩm của đợt nhập được chọn"),0,0);
        var itemGrid=Theme.Grid();
        AddReportColumn(itemGrid,"TenSP","Sản phẩm",180);
        AddReportColumn(itemGrid,"SoLuong","Số lượng",80);
        AddReportColumn(itemGrid,"GiaVon","Giá vốn",100);
        AddReportColumn(itemGrid,"ThanhTien","Thành tiền",100);
        items.Controls.Add(itemGrid,0,1);
        layout.Controls.Add(items,0,3);
        return page;
    }

    private static TabPage BuildConsolidatedReportTab()
    {
        var page=new TabPage("Báo cáo tổng hợp"){BackColor=Theme.Background,Padding=new Padding(8)};
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,92));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        page.Controls.Add(layout);

        var filters=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,Padding=new Padding(0,6,0,0)};
        var start=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today.AddDays(-30),Width=130};
        var end=new DateTimePicker{Format=DateTimePickerFormat.Short,Value=DateTime.Today,Width=130};
        var create=Theme.Button("Tạo báo cáo",true);
        filters.Controls.AddRange(new Control[]{Theme.Label("Từ ngày:"),start,Theme.Label("Đến ngày:"),end,create});
        layout.Controls.Add(filters,0,0);

        var metrics=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1};
        for(int i=0;i<3;i++)metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        metrics.Controls.Add(ReportMetric("TỔNG NHẬP"),0,0);
        metrics.Controls.Add(ReportMetric("TỔNG XUẤT"),1,0);
        metrics.Controls.Add(ReportMetric("TỒN CUỐI KỲ"),2,0);
        layout.Controls.Add(metrics,0,1);

        var table=Theme.Grid();
        AddReportColumn(table,"MaSP","Mã sản phẩm",75);
        AddReportColumn(table,"TenSP","Tên sản phẩm",150);
        AddReportColumn(table,"TonDau","Tồn đầu kỳ",100);
        AddReportColumn(table,"Nhap","Nhập trong kỳ",110);
        AddReportColumn(table,"Xuat","Xuất trong kỳ",110);
        AddReportColumn(table,"TonCuoi","Tồn cuối kỳ",100);
        layout.Controls.Add(table,0,2);
        return page;
    }

    private TabPage BuildStockTab()
    {
        var page=new TabPage("NXT theo kỳ (hiện có)"){BackColor=Theme.Background,Padding=new Padding(8)};
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Padding=new Padding(8)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        page.Controls.Add(layout);

        var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,Padding=new Padding(0,6,0,0)};
        bar.Controls.Add(Theme.Label("Từ ngày:"));bar.Controls.Add(start);
        bar.Controls.Add(Theme.Label("Đến ngày:"));bar.Controls.Add(end);
        var button=Theme.Button("Xem báo cáo",true);button.Click+=(_,_)=>Reload();bar.Controls.Add(button);
        layout.Controls.Add(bar,0,0);layout.Controls.Add(grid,0,1);Reload();
        return page;
    }

    private static Panel ReportMetric(string title)
    {
        var panel=new Panel{Dock=DockStyle.Fill,BackColor=Theme.PinkSoft,Margin=new Padding(5),Padding=new Padding(12)};
        panel.Controls.Add(new Label
        {
            Text=$"{title}\n—",
            Dock=DockStyle.Fill,
            TextAlign=ContentAlignment.MiddleCenter,
            Font=new Font("Segoe UI",12,FontStyle.Bold),
            ForeColor=Theme.AccentDark
        });
        return panel;
    }

    private static Panel ReportPanel(string title)
    {
        var panel=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Paper,Margin=new Padding(5),Padding=new Padding(10),BorderStyle=BorderStyle.FixedSingle};
        panel.Controls.Add(new Label
        {
            Text=$"{title}\n\nKhu vực hiển thị",
            Dock=DockStyle.Fill,
            TextAlign=ContentAlignment.MiddleCenter,
            Font=new Font("Segoe UI",11),
            ForeColor=Theme.Muted
        });
        return panel;
    }

    private static void AddReportColumn(DataGridView grid,string name,string header,float fillWeight=100)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name=name,HeaderText=header,FillWeight=fillWeight});
    }

    private void Reload()
    {
        try{grid.DataSource=OperationsService.StockByPeriod(start.Value,end.Value);}
        catch(Exception ex){FormsUi.Error(ex);}
    }
}
