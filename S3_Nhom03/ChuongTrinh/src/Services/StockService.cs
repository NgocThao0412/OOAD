using System;
using System.Data;

namespace OOAD.Bakery.Services;

/// <summary>
/// Read-only stock calculations plus the administrator's minimum-stock threshold.
/// Stock available for sale excludes expired lots, consistent with FIFO allocation.
/// Alerts are calculated from current data rather than stored in a separate table.
/// </summary>
public static class StockService
{
    public static DataTable ListStocks() => Db.Table(@"
        SELECT sp.MaSP, sp.TenSP, sp.NguongTon, sp.TT,
               COALESCE(lots.Total, 0) AS TonThucTe,
               COALESCE(lots.Available, 0) AS TonKhaDung,
               COALESCE(lots.Expired, 0) AS TonHetHan,
               CASE
                   WHEN COALESCE(lots.Available, 0) = 0 THEN N'Hết hàng'
                   WHEN COALESCE(lots.Available, 0) <= sp.NguongTon THEN N'Sắp hết hàng'
                   ELSE N'Bình thường'
               END AS CanhBao
        FROM SanPham AS sp
        OUTER APPLY (
            SELECT SUM(lo.SLCon) AS Total,
                   SUM(CASE WHEN lo.NgayHetHan IS NULL OR lo.NgayHetHan >= CONVERT(date, GETDATE())
                            THEN lo.SLCon ELSE 0 END) AS Available,
                   SUM(CASE WHEN lo.NgayHetHan < CONVERT(date, GETDATE())
                            THEN lo.SLCon ELSE 0 END) AS Expired
            FROM LoHang AS lo
            WHERE lo.MaSP = sp.MaSP
        ) AS lots
        ORDER BY sp.TenSP, sp.MaSP");

    public static DataTable LotsForProduct(int productId)
    {
        if (productId <= 0) throw new ArgumentException("Sản phẩm không hợp lệ.");
        return Db.Table(@"
            SELECT lo.MaLo, lo.MaCTPN, lo.NgayNhap, lo.NgayHetHan,
                   lo.SLNhap, lo.SLCon, lo.GiaVon,
                   CASE
                       WHEN lo.NgayHetHan < CONVERT(date, GETDATE()) THEN N'Hết hạn'
                       WHEN lo.SLCon = 0 THEN N'Đã xuất hết'
                       ELSE N'Còn sử dụng'
                   END AS TrangThai
            FROM LoHang AS lo
            WHERE lo.MaSP = @id
            ORDER BY lo.NgayNhap ASC, lo.MaLo ASC", Db.P("@id", productId));
    }

    public static void SetMinimum(Account user, int productId, int minimum)
    {
        if (user.Role != "Admin")
            throw new UnauthorizedAccessException("Chỉ Admin được thay đổi ngưỡng tồn kho.");
        if (minimum < 0)
            throw new ArgumentException("Ngưỡng tồn phải là số nguyên không âm.");
        if (productId <= 0)
            throw new ArgumentException("Sản phẩm không hợp lệ.");
        if (Db.Run("UPDATE SanPham SET NguongTon=@value WHERE MaSP=@id",
            Db.P("@value", minimum), Db.P("@id", productId)) != 1)
            throw new InvalidOperationException("Sản phẩm không còn tồn tại.");
    }
}
