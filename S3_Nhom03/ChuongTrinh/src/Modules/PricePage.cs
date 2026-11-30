using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;

namespace OOAD.Bakery.Modules;

public sealed class PricePage : UserControl
{
    private readonly DataGridView grid = Theme.Grid();
    private readonly TextBox search = Theme.TextInput(280);
    private DataTable? prices;

    public PricePage(Account a)
    {
        var ui = PreviewUi.Page(this, "Quản lý giá bán");
        var bar = PreviewUi.Bar();
        search.PlaceholderText = "Nhập tên sản phẩm";
        search.AutoSize = false; search.Height = 42;
        bar.Controls.AddRange(new Control[] { search,
            PreviewUi.Button("Tra cứu", false, Reload),
            PreviewUi.Button("Thiết lập tỷ lệ", true, Configure) });
        search.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reload(); } };
        ui.Controls.Add(bar, 0, 2);
        PreviewUi.Grid(grid); ui.Controls.Add(grid, 0, 3);
        Reload();
    }

    private static DataTable LoadPrices()
    {
        var t = Db.Table(@"SELECT sp.MaSP,sp.TenSP,sp.GiaBan AS GiaBanHienTai,
            (SELECT TOP 1 lo.GiaVon FROM LoHang lo WHERE lo.MaSP=sp.MaSP AND lo.SLCon>0
             AND (lo.NgayHetHan IS NULL OR lo.NgayHetHan>=GETDATE()) ORDER BY lo.NgayNhap,lo.MaLo) AS GiaVonFIFO,
            (SELECT TOP 1 cg.TyLeLN FROM CauHinhGiaBan cg WHERE cg.MaSP=sp.MaSP
             ORDER BY cg.NgayAD DESC,cg.MaCH DESC) AS TyLeMoiNhat
            FROM SanPham sp ORDER BY sp.MaSP DESC");
        t.PrimaryKey = new[] { t.Columns["MaSP"]! };
        foreach (string name in new[] { "GiaBanHienTai", "TyLeMoiNhat" }) t.Columns[name]!.ReadOnly = false;
        return t;
    }

    private void Reload()
    {
        try
        {
            prices ??= LoadPrices();
            var result = prices.Clone();
            foreach (DataRow r in prices.Rows)
                if (r["TenSP"].ToString()!.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)) result.ImportRow(r);
            grid.DataSource = result;
            var columns = new[] { ("Mã sản phẩm", 70, ""), ("Tên sản phẩm", 150, ""),
                ("Giá bán hiện tại", 110, "#,0.##"), ("Giá vốn FIFO", 110, "#,0.##"),
                ("Tỷ lệ lợi nhuận (%)", 120, "0.##%") };
            for (int i = 0; i < columns.Length; i++)
            {
                var c = grid.Columns[i];
                c.HeaderText = columns[i].Item1; c.FillWeight = columns[i].Item2;
                c.DefaultCellStyle.Format = columns[i].Item3;
            }
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }

    private void Configure()
    {
        if (grid.CurrentRow?.DataBoundItem is not DataRowView selected || prices is null) return;
        var row = prices.Rows.Find(selected["MaSP"])!;
        var text = FormsUi.Field(row.IsNull("TyLeMoiNhat") ? "" :
            (Convert.ToDecimal(row["TyLeMoiNhat"]) * 100m).ToString("0.####"));
        if (!PreviewUi.Editor(this, "Thiết lập tỷ lệ lợi nhuận", new (string, Control)[] {
            ("Sản phẩm", PreviewUi.Value(row["TenSP"].ToString()!)), ("Tỷ lệ lợi nhuận (%)", text) }, "Lưu", () =>
        {
            if (!decimal.TryParse(text.Text, out decimal percent)) throw new ArgumentException("Vui lòng nhập tỷ lệ bằng số.");
            decimal rate = percent / 100m;
            if (!row.IsNull("GiaVonFIFO")) row["GiaBanHienTai"] = Math.Round(Convert.ToDecimal(row["GiaVonFIFO"]) * (1m + rate), 2, MidpointRounding.AwayFromZero);
            row["TyLeMoiNhat"] = rate;
        })) return;
        Reload();
        MessageBox.Show(row.IsNull("GiaVonFIFO") ? "Đã thiết lập tỷ lệ. Chưa có giá vốn FIFO nên giá bán giữ nguyên." :
            "Thiết lập tỷ lệ lợi nhuận thành công.", "Minh họa");
    }
}
