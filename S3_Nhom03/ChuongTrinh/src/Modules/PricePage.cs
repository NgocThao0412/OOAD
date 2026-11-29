using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;

namespace OOAD.Bakery.Modules;

public sealed class PricePage : UserControl
{
    private readonly Account account;
    private readonly DataGridView grid = Theme.Grid();
    private readonly TextBox search = Theme.TextInput(250);

    public PricePage(Account a)
    {
        account = a;
        BackColor = Theme.Background;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(14),
            ColumnCount = 1, RowCount = 3
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        layout.Controls.Add(FitLabel(FormsUi.Title("Quản lý giá bán")), 0, 0);

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
            Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 4)
        };
        search.PlaceholderText = "Nhập tên sản phẩm";
        search.AutoSize = false;
        search.Size = new Size(280, 42);
        search.Margin = new Padding(0, 0, 12, 6);
        var lookup = UiButton("Tra cứu", false, 132);
        lookup.Click += (_, _) => Reload();
        var configure = UiButton("Thiết lập tỷ lệ", true, 196);
        configure.Enabled = AuthService.CanManageCatalog(account);
        configure.Click += (_, _) => Configure();
        bar.Controls.AddRange(new Control[] { search, lookup, configure });
        layout.Controls.Add(bar, 0, 1);
        grid.Dock = DockStyle.Fill;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        grid.RowTemplate.Height = 35;
        layout.Controls.Add(grid, 0, 2);
        Reload();
    }

    private static Label FitLabel(Label label)
    {
        label.MaximumSize = Size.Empty;
        label.MinimumSize = Size.Empty;
        label.AutoSize = true;
        label.AutoEllipsis = false;
        label.Dock = DockStyle.None;
        label.Anchor = AnchorStyles.Left;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Padding = new Padding(0, 8, 0, 8);
        label.MinimumSize = label.GetPreferredSize(Size.Empty);
        return label;
    }

    private static Button UiButton(string text, bool primary, int width)
    {
        var button = Theme.Button(text, primary);
        button.MaximumSize = Size.Empty;
        button.MinimumSize = new Size(width, 42);
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.Padding = new Padding(12, 4, 12, 4);
        button.TextAlign = ContentAlignment.MiddleCenter;
        button.Margin = new Padding(0, 0, 12, 6);
        button.Size = button.GetPreferredSize(Size.Empty);
        return button;
    }

    private void Reload()
    {
        try
        {
            grid.DataSource = Db.Table(@"SELECT sp.MaSP,sp.TenSP,sp.GiaBan AS GiaBanHienTai,
                (SELECT TOP 1 lo.GiaVon FROM LoHang lo WHERE lo.MaSP=sp.MaSP AND lo.SLCon>0
                 AND (lo.NgayHetHan IS NULL OR lo.NgayHetHan>=GETDATE()) ORDER BY lo.NgayNhap,lo.MaLo) AS GiaVonFIFO,
                (SELECT TOP 1 cg.TyLeLN FROM CauHinhGiaBan cg WHERE cg.MaSP=sp.MaSP ORDER BY cg.NgayAD DESC,cg.MaCH DESC) AS TyLeMoiNhat
                FROM SanPham sp WHERE sp.TenSP LIKE @q ORDER BY sp.MaSP DESC",
                Db.P("@q", "%" + search.Text.Trim() + "%"));
            SetColumn("MaSP", "Mã sản phẩm", 70);
            SetColumn("TenSP", "Tên sản phẩm", 150);
            SetColumn("GiaBanHienTai", "Giá bán hiện tại", 110, "#,0.##");
            SetColumn("GiaVonFIFO", "Giá vốn FIFO", 110, "#,0.##");
            SetColumn("TyLeMoiNhat", "Tỷ lệ lợi nhuận (%)", 120, "0.##%");
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }

    private void SetColumn(string name, string header, float weight, string? format = null)
    {
        var col = grid.Columns[name] ?? throw new InvalidOperationException(
            $"Không tìm thấy cột '{name}' trong dữ liệu giá bán.");
        col.HeaderText = header;
        col.FillWeight = weight;
        if (format != null) col.DefaultCellStyle.Format = format;
    }

    private void Configure()
    {
        if (grid.CurrentRow?.DataBoundItem is not DataRowView row) return;
        int id = Convert.ToInt32(row["MaSP"]);
        using var form = new Form();
        var ui = FormsUi.EditorLayout(form, "Thiết lập tỷ lệ lợi nhuận", 2);
        form.Text = "Thiết lập tỷ lệ lợi nhuận";
        form.Font = new Font("Segoe UI", 11F);
        form.AutoScaleMode = AutoScaleMode.Font;
        form.FormBorderStyle = FormBorderStyle.FixedDialog;
        form.StartPosition = FormStartPosition.CenterParent;
        form.MaximizeBox = false;
        form.MinimizeBox = false;
        form.BackColor = Theme.Background;
        form.MaximumSize = Size.Empty;
        form.MinimumSize = Size.Empty;
        form.AutoSize = false;
        ui.Dock = DockStyle.Fill;
        ui.AutoSize = false;
        ui.Padding = new Padding(20);
        ui.ColumnStyles.Clear();
        ui.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ui.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ui.RowStyles.Clear();
        ui.RowCount = 4;
        for (int i = 0; i < 3; i++) ui.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ui.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var product = Theme.Label(Convert.ToString(row["TenSP"]) ?? "", 11, true);
        FormsUi.AddField(ui, 1, "Sản phẩm:", product);
        product.AutoSize = false;
        product.AutoEllipsis = true;
        product.Dock = DockStyle.Fill;
        var text = FormsUi.Field(row.Row.IsNull("TyLeMoiNhat") ? "" :
            (Convert.ToDecimal(row["TyLeMoiNhat"]) * 100m).ToString("0.####"));
        text.Font = form.Font;
        text.AutoSize = false;
        text.MinimumSize = new Size(240, 42);
        FormsUi.AddField(ui, 2, "Tỷ lệ lợi nhuận (%):", text);
        text.Dock = DockStyle.None;
        text.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        text.Height = 42;
        if (ui.GetControlFromPosition(0, 0) is Label title)
        {
            title.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            ui.SetColumnSpan(title, 2);
        }
        foreach (Control control in ui.Controls)
            if (control is Label label && control != product) FitLabel(label);

                var save = UiButton("Lưu", true, 124);
        var cancel = UiButton("Hủy", false, 104);
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 12, 0, 0), WrapContents = false
        };
        actions.Controls.AddRange(new Control[] { save, cancel });
        ui.Controls.Add(actions, 0, 3);
        ui.SetColumnSpan(actions, 2);
        cancel.Click += (_, _) => form.DialogResult = DialogResult.Cancel;
        save.Click += (_, _) => SaveRate(form, text, id);
        form.ClientSize = new Size(660, 300);
        var preferred = ui.GetPreferredSize(Size.Empty);
        form.ClientSize = new Size(Math.Max(660, preferred.Width + 8), Math.Max(300, preferred.Height + 8));
        form.MinimumSize = form.Size;
        if (form.ShowDialog(FindForm()) != DialogResult.OK) return;
        Reload();
        MessageBox.Show("Thiết lập tỷ lệ lợi nhuận thành công.", "Thông báo",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void SaveRate(Form form, TextBox text, int id)
    {
        try
        {
            if (!decimal.TryParse(text.Text, out decimal percent) || percent < 0 || percent > 10000)
                throw new ArgumentException("Tỷ lệ lợi nhuận phải là số từ 0 đến 10000 (%).");
            decimal rate = percent / 100m;
            Db.Transaction<object?>((conn, tx) =>
            {
                object? cost = Db.CommandScalar(conn, tx, @"SELECT TOP 1 GiaVon FROM LoHang WITH (UPDLOCK,HOLDLOCK)
                    WHERE MaSP=@id AND SLCon>0 AND (NgayHetHan IS NULL OR NgayHetHan>=GETDATE())
                    ORDER BY NgayNhap,MaLo", Db.P("@id", id));
                if (cost is null) throw new InvalidOperationException("Chưa có lô còn hàng hợp lệ để xác định giá vốn FIFO.");
                decimal price = Math.Round(Convert.ToDecimal(cost) * (1m + rate), 2, MidpointRounding.AwayFromZero);
                Db.CommandRun(conn, tx, "INSERT INTO CauHinhGiaBan(MaSP,TyLeLN,MaNV) VALUES(@id,@rate,@employee)",
                    Db.P("@id", id), Db.P("@rate", rate), Db.P("@employee", account.EmployeeId));
                Db.CommandRun(conn, tx, "UPDATE SanPham SET GiaBan=@price WHERE MaSP=@id",
                    Db.P("@price", price), Db.P("@id", id));
                return null;
            });
            form.DialogResult = DialogResult.OK;
            form.Close();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
}
