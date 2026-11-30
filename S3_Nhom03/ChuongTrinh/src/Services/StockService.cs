using System;
using System.Data;

namespace OOAD.Bakery.Services;

/// <summary>
/// UC8.1-UC8.3: xem ton kho theo lo FIFO, cau hinh nguong va tra cuu canh bao.
/// Khong thay doi cau truc SQL Server: chi su dung SanPham.NguongTon va LoHang.
/// Canh bao duoc tinh theo ton kha dung tai thoi diem truy van, khong luu cot rieng.
/// </summary>
public static class StockService
{
    private static void RequireAdmin(Account user)
    {
        if (user.Role != "Admin")
            throw new UnauthorizedAccessException("Chỉ Admin được quản lý tồn kho và cảnh báo.");
    }

    public static DataTable ListStocks(Account user)
    {
        RequireAdmin(user);
        return Db.Table(@"
            SELECT sp.MaSP, sp.TenSP, sp.NguongTon, sp.TT,
                   COALESCE(lots.Total, 0) AS TonThucTe,
                   COALESCE(lots.Available, 0) AS TonKhaDung,
                   COALESCE(lots.Expired, 0) AS TonHetHan,
                   CASE
                       WHEN COALESCE(lots.Available, 0) = 0 THEN N'Hết hàng'
                       WHEN COALESCE(lots.Available, 0) <= sp.NguongTon THEN N'Sắp hết hàng'
                       ELSE N'Bình thường'
                   END AS CanhBao
            FROM dbo.SanPham AS sp
            OUTER APPLY (
                SELECT SUM(lo.SLCon) AS Total,
                       SUM(CASE WHEN lo.NgayHetHan IS NULL
                                     OR lo.NgayHetHan >= CONVERT(date, GETDATE())
                                THEN lo.SLCon ELSE 0 END) AS Available,
                       SUM(CASE WHEN lo.NgayHetHan < CONVERT(date, GETDATE())
                                THEN lo.SLCon ELSE 0 END) AS Expired
                FROM dbo.LoHang AS lo
                WHERE lo.MaSP = sp.MaSP
            ) AS lots
            ORDER BY sp.TenSP, sp.MaSP");
    }

    public static DataTable LotsForProduct(Account user, int productId)
    {
        RequireAdmin(user);
        if (productId <= 0)
            throw new ArgumentException("Sản phẩm không hợp lệ.");
        return Db.Table(@"
            SELECT lo.MaLo, lo.MaCTPN, lo.NgayNhap, lo.NgayHetHan,
                   lo.SLNhap, lo.SLCon, lo.GiaVon,
                   CASE
                       WHEN lo.NgayHetHan < CONVERT(date, GETDATE()) THEN N'Hết hạn'
                       WHEN lo.SLCon = 0 THEN N'Đã xuất hết'
                       ELSE N'Còn sử dụng'
                   END AS TrangThai
            FROM dbo.LoHang AS lo
            WHERE lo.MaSP = @id
            ORDER BY lo.NgayNhap ASC, lo.MaLo ASC",
            Db.P("@id", productId));
    }

    public static void SetMinimum(Account user, int productId, int minimum)
    {
        RequireAdmin(user);
        if (minimum < 0)
            throw new ArgumentException("Ngưỡng tồn phải là số nguyên không âm.");
        if (productId <= 0)
            throw new ArgumentException("Sản phẩm không hợp lệ.");

        // Luu vao cot da co SanPham.NguongTon.
        // StockPage.Reload() goi ListStocks() va tu tinh lai trang thai canh bao.
        int changed = Db.Run(
            "UPDATE dbo.SanPham SET NguongTon=@minimum WHERE MaSP=@id",
            Db.P("@minimum", minimum), Db.P("@id", productId));
        if (changed != 1)
            throw new InvalidOperationException("Sản phẩm không còn tồn tại.");
    }
}
