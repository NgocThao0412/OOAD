using System.Data;
using Microsoft.Data.SqlClient;
namespace OOAD.Bakery.Services;

public static class OperationsService
{
    private static void Demand(Account user)
    {
        if (!AuthService.CanManageCatalog(user)) throw new UnauthorizedAccessException("Không có quyền thực hiện nghiệp vụ này.");
    }
    public static DataTable Suppliers() => Db.Table("SELECT MaNCC,TenNCC FROM NhaCungCap ORDER BY TenNCC");
    public static DataTable Customers() => Db.Table("SELECT MaKH,HoTen FROM KhachHang ORDER BY HoTen");
    public static DataTable Products() => Db.Table(@"
    SELECT sp.MaSP, sp.TenSP, sp.GiaBan
    FROM SanPham sp
    INNER JOIN DanhMuc dm ON sp.MaDM = dm.MaDM
    WHERE sp.TT = N'Đang bán'
      AND dm.TT = N'Đang dùng'
    ORDER BY sp.TenSP
");
    public static int Receive(Account user, int supplierId, int productId, int quantity, decimal cost, DateTime expiry)
    {
        Demand(user);
        if (quantity <= 0 || cost < 0 || expiry.Date < DateTime.Today) throw new ArgumentException("Số lượng, giá vốn hoặc hạn sử dụng không hợp lệ.");
        return Db.Transaction((conn, tx) =>
        {
            if (Convert.ToInt32(Db.CommandScalar(conn, tx, "SELECT COUNT(*) FROM NhaCungCap WHERE MaNCC=@id", Db.P("@id", supplierId))) == 0)
                throw new ArgumentException("Nhà cung cấp không tồn tại.");
            if (Convert.ToInt32(Db.CommandScalar(conn, tx, "SELECT COUNT(*) FROM SanPham WHERE MaSP=@id AND TT=N'Đang bán'", Db.P("@id", productId))) == 0)
                throw new ArgumentException("Sản phẩm không tồn tại hoặc đã ngừng bán.");
            DateTime now = DateTime.Now;
            int receipt = Convert.ToInt32(Db.CommandScalar(conn, tx,
                "INSERT INTO PhieuNhapKho(NgayNhap,MaNCC,MaNV,TongTien,TT) OUTPUT INSERTED.MaPN VALUES(@now,@supplier,@employee,@total,N'Hoàn tất')",
                Db.P("@now", now), Db.P("@supplier", supplierId), Db.P("@employee", user.EmployeeId), Db.P("@total", quantity * cost)));
            int line = Convert.ToInt32(Db.CommandScalar(conn, tx,
                "INSERT INTO ChiTietPhieuNhap(MaPN,MaSP,SLNhap,GiaVon) OUTPUT INSERTED.MaCTPN VALUES(@pn,@sp,@q,@cost)",
                Db.P("@pn", receipt), Db.P("@sp", productId), Db.P("@q", quantity), Db.P("@cost", cost)));
            Db.CommandRun(conn, tx, @"INSERT INTO LoHang(MaCTPN,MaSP,NgayNhap,NgayHetHan,SLNhap,SLCon,GiaVon)
                VALUES(@line,@sp,@now,@expiry,@q,@q,@cost)", Db.P("@line", line), Db.P("@sp", productId),
                Db.P("@now", now), Db.P("@expiry", expiry.Date.AddDays(1).AddTicks(-1)), Db.P("@q", quantity), Db.P("@cost", cost));
            return receipt;
        });
    }
    public sealed record ReceiptLineInput(int ProductId, int Quantity, decimal Cost);
    public sealed record ReceiptLine(int Id, int ProductId, string Name, int Quantity, decimal Cost, DateTime? Expiry);
    public sealed record ReceiptInfo(int Id, int SupplierId, string Supplier, string Employee, DateTime Date,
        decimal Total, string Status, List<ReceiptLine> Lines);

    public static DataTable Receipts(string search, DateTime? start, DateTime? end)
    {
        if (start.HasValue && end.HasValue && start.Value.Date > end.Value.Date)
            throw new ArgumentException("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        string q = search.Trim();
        return Db.Table(@"SELECT pn.MaPN,pn.NgayNhap,n.TenNCC,nv.HoTen,pn.TongTien,pn.TT
            FROM PhieuNhapKho pn JOIN NhaCungCap n ON n.MaNCC=pn.MaNCC JOIN NhanVien nv ON nv.MaNV=pn.MaNV
            WHERE (@q=N'' OR CONVERT(nvarchar(20),pn.MaPN)=@q OR CONVERT(nvarchar(20),pn.MaNCC)=@q OR n.TenNCC LIKE @name)
              AND (@start IS NULL OR pn.NgayNhap>=@start)
              AND (@end IS NULL OR pn.NgayNhap<@end)
            ORDER BY pn.MaPN ASC", Db.P("@q", q), Db.P("@name", "%" + q + "%"),
            new SqlParameter("@start", SqlDbType.DateTime2) { Value = (object?)start?.Date ?? DBNull.Value },
            new SqlParameter("@end", SqlDbType.DateTime2) { Value = (object?)end?.Date.AddDays(1) ?? DBNull.Value });
    }
    private static ReceiptInfo ReadReceipt(SqlConnection conn, SqlTransaction tx, int id)
    {
        int supplier; string supplierName, employee, status; DateTime date; decimal total;
        using (var cmd = new SqlCommand(@"SELECT pn.MaNCC,n.TenNCC,nv.HoTen,pn.NgayNhap,pn.TongTien,pn.TT
            FROM PhieuNhapKho pn WITH (UPDLOCK,HOLDLOCK) JOIN NhaCungCap n ON n.MaNCC=pn.MaNCC
            JOIN NhanVien nv ON nv.MaNV=pn.MaNV WHERE pn.MaPN=@id", conn, tx))
        {
            cmd.Parameters.Add(Db.P("@id", id)); using var rd = cmd.ExecuteReader();
            if (!rd.Read()) throw new InvalidOperationException("Phiếu nhập không tồn tại.");
            supplier = rd.GetInt32(0); supplierName = rd.GetString(1); employee = rd.GetString(2);
            date = rd.GetDateTime(3); total = rd.GetDecimal(4); status = rd.GetString(5);
        }
        var lines = new List<ReceiptLine>();
        using (var cmd = new SqlCommand(@"SELECT ct.MaCTPN,ct.MaSP,s.TenSP,ct.SLNhap,ct.GiaVon,
            (SELECT MIN(lo.NgayHetHan) FROM LoHang lo WHERE lo.MaCTPN=ct.MaCTPN)
            FROM ChiTietPhieuNhap ct JOIN SanPham s ON s.MaSP=ct.MaSP WHERE ct.MaPN=@id ORDER BY ct.MaCTPN", conn, tx))
        {
            cmd.Parameters.Add(Db.P("@id", id)); using var rd = cmd.ExecuteReader();
            while (rd.Read()) lines.Add(new ReceiptLine(rd.GetInt32(0), rd.GetInt32(1), rd.GetString(2), rd.GetInt32(3), rd.GetDecimal(4), rd.IsDBNull(5) ? null : rd.GetDateTime(5)));
        }
        return new ReceiptInfo(id, supplier, supplierName, employee, date, total, status, lines);
    }
    public static ReceiptInfo GetReceipt(int id) => Db.Transaction((conn, tx) => ReadReceipt(conn, tx, id));

    private static ReceiptInfo CheckDraft(SqlConnection conn, SqlTransaction tx, ReceiptInfo expected)
    {
        var current = ReadReceipt(conn, tx, expected.Id);
        if (current.Status != "Bản nháp") throw new InvalidOperationException("Chỉ thao tác với phiếu bản nháp.");
        if (current.SupplierId != expected.SupplierId || current.Date != expected.Date || current.Total != expected.Total ||
            !current.Lines.SequenceEqual(expected.Lines))
            throw new InvalidOperationException("Phiếu đã thay đổi. Hãy tải lại và thử lại.");
        if (Convert.ToInt32(Db.CommandScalar(conn, tx, @"SELECT COUNT(*) FROM LoHang lo JOIN ChiTietPhieuNhap ct
            ON lo.MaCTPN=ct.MaCTPN WHERE ct.MaPN=@id", Db.P("@id", expected.Id))) != 0)
            throw new InvalidOperationException("Phiếu đã có lô hàng. Không thể sửa, hủy hoặc hoàn tất lại.");
        return current;
    }
    private static decimal ValidateReceipt(SqlConnection conn, SqlTransaction tx, int supplierId, IReadOnlyList<ReceiptLineInput> lines)
    {
        if (lines.Count == 0 || lines.Select(x => x.ProductId).Distinct().Count() != lines.Count)
            throw new ArgumentException("Phiếu phải có sản phẩm và không được trùng sản phẩm.");
        if (Convert.ToInt32(Db.CommandScalar(conn, tx, "SELECT COUNT(*) FROM NhaCungCap WHERE MaNCC=@id", Db.P("@id", supplierId))) == 0)
            throw new ArgumentException("Nhà cung cấp không tồn tại.");
        decimal total = 0;
        foreach (var line in lines)
        {
            if (line.Quantity <= 0 || line.Cost < 0 || decimal.Round(line.Cost, 2) != line.Cost)
                throw new ArgumentException("Số lượng phải lớn hơn 0, giá vốn không âm và tối đa 2 chữ số thập phân.");
            if (Convert.ToInt32(Db.CommandScalar(conn, tx, "SELECT COUNT(*) FROM SanPham WHERE MaSP=@sp AND TT=N'Đang bán'", Db.P("@sp", line.ProductId))) == 0)
                throw new ArgumentException("Sản phẩm không tồn tại hoặc đã ngừng bán.");
            total += line.Quantity * line.Cost;
            if (total > 9999999999999999.99m) throw new ArgumentException("Tổng tiền vượt giới hạn lưu trữ.");
        }
        return total;
    }
    public static int SaveReceiptDraft(Account user, ReceiptInfo? original, int supplierId, IReadOnlyList<ReceiptLineInput> lines)
    {
        Demand(user);
        return Db.Transaction((conn, tx) =>
        {
            var current = original is null ? null : CheckDraft(conn, tx, original);
            if (current is not null && current.Lines.Select(x => x.ProductId).Distinct().Count() != current.Lines.Count)
                throw new InvalidOperationException("Phiếu bản nháp có nhiều dòng trùng sản phẩm. Cần kiểm tra dữ liệu trước khi sửa.");
            decimal total = ValidateReceipt(conn, tx, supplierId, lines);
            int id = current?.Id ?? Convert.ToInt32(Db.CommandScalar(conn, tx, @"INSERT INTO PhieuNhapKho(NgayNhap,MaNCC,MaNV,TongTien,TT)
                OUTPUT INSERTED.MaPN VALUES(@now,@supplier,@employee,@total,N'Bản nháp')", Db.P("@now", DateTime.Now),
                Db.P("@supplier", supplierId), Db.P("@employee", user.EmployeeId), Db.P("@total", total)));
            if (current is not null)
            {
                Db.CommandRun(conn, tx, "UPDATE PhieuNhapKho SET MaNCC=@supplier,TongTien=@total WHERE MaPN=@id AND TT=N'Bản nháp'",
                    Db.P("@supplier", supplierId), Db.P("@total", total), Db.P("@id", id));
                // Chi xoa dong chi tiet ban nhap ma nguoi dung da bo trong giao dien, khong xoa phieu hay lo hang.
                foreach (var old in current.Lines.Where(x => !lines.Any(n => n.ProductId == x.ProductId)))
                    Db.CommandRun(conn, tx, "DELETE FROM ChiTietPhieuNhap WHERE MaCTPN=@line AND MaPN=@pn", Db.P("@line", old.Id), Db.P("@pn", id));
            }
            foreach (var line in lines)
            {
                var old = current?.Lines.FirstOrDefault(x => x.ProductId == line.ProductId);
                if (old is not null)
                    Db.CommandRun(conn, tx, "UPDATE ChiTietPhieuNhap SET SLNhap=@q,GiaVon=@cost WHERE MaCTPN=@line AND MaPN=@pn",
                        Db.P("@q", line.Quantity), Db.P("@cost", line.Cost), Db.P("@line", old.Id), Db.P("@pn", id));
                else
                    Db.CommandRun(conn, tx, "INSERT INTO ChiTietPhieuNhap(MaPN,MaSP,SLNhap,GiaVon) VALUES(@pn,@sp,@q,@cost)",
                        Db.P("@pn", id), Db.P("@sp", line.ProductId), Db.P("@q", line.Quantity), Db.P("@cost", line.Cost));
            }
            return id;
        });
    }
    public static void CancelReceipt(Account user, ReceiptInfo original)
    {
        Demand(user);
        Db.Transaction<object?>((conn, tx) =>
        {
            CheckDraft(conn, tx, original);
            if (Db.CommandRun(conn, tx, "UPDATE PhieuNhapKho SET TT=N'Đã hủy' WHERE MaPN=@id AND TT=N'Bản nháp'", Db.P("@id", original.Id)) != 1)
                throw new InvalidOperationException("Không thể hủy phiếu.");
            return null;
        });
    }
    public static void CompleteReceipt(Account user, ReceiptInfo original, IReadOnlyDictionary<int, DateTime> expiries)
    {
        Demand(user);
        Db.Transaction<object?>((conn, tx) =>
        {
            var current = CheckDraft(conn, tx, original);
            decimal total = ValidateReceipt(conn, tx, current.SupplierId, current.Lines.Select(x => new ReceiptLineInput(x.ProductId, x.Quantity, x.Cost)).ToList());
            DateTime now = DateTime.Now;
            foreach (var line in current.Lines)
            {
                if (!expiries.TryGetValue(line.Id, out DateTime expiry) || expiry.Date < now.Date)
                    throw new ArgumentException("Ngày hết hạn không được trước ngày nhập.");
                Db.CommandRun(conn, tx, @"INSERT INTO LoHang(MaCTPN,MaSP,NgayNhap,NgayHetHan,SLNhap,SLCon,GiaVon)
                    VALUES(@line,@sp,@now,@expiry,@q,@q,@cost)", Db.P("@line", line.Id), Db.P("@sp", line.ProductId),
                    Db.P("@now", now), Db.P("@expiry", expiry.Date.AddDays(1).AddSeconds(-1)), Db.P("@q", line.Quantity), Db.P("@cost", line.Cost));
            }
            if (Db.CommandRun(conn, tx, "UPDATE PhieuNhapKho SET NgayNhap=@now,TongTien=@total,TT=N'Hoàn tất' WHERE MaPN=@id AND TT=N'Bản nháp'",
                Db.P("@now", now), Db.P("@total", total), Db.P("@id", current.Id)) != 1)
                throw new InvalidOperationException("Không thể hoàn tất phiếu.");
            return null;
        });
    }
    public static int CreateCounterOrder(Account user, int customerId, int productId, int quantity, string paymentMethod, bool paid)
    {
        if (quantity <= 0) throw new ArgumentException("Số lượng đặt phải lớn hơn 0.");
        if (string.IsNullOrWhiteSpace(paymentMethod)) throw new ArgumentException("Chọn phương thức thanh toán.");
        return Db.Transaction((conn, tx) =>
        {
            if (Convert.ToInt32(Db.CommandScalar(conn, tx, "SELECT COUNT(*) FROM KhachHang WHERE MaKH=@id", Db.P("@id", customerId))) == 0)
                throw new ArgumentException("Khách hàng không tồn tại.");
            object? priceObj = Db.CommandScalar(conn, tx, "SELECT GiaBan FROM SanPham WHERE MaSP=@sp AND TT=N'Đang bán'", Db.P("@sp", productId));
            if (priceObj is null) throw new ArgumentException("Sản phẩm không tồn tại hoặc không còn bán.");
            decimal price = Convert.ToDecimal(priceObj);
            var lots = new List<(int id, int quantity)>();
            using (var command = new SqlCommand(@"SELECT MaLo,SLCon FROM LoHang WITH (UPDLOCK,HOLDLOCK)
                WHERE MaSP=@sp AND SLCon>0 AND (NgayHetHan IS NULL OR NgayHetHan>=@today)
                ORDER BY NgayNhap,MaLo", conn, tx))
            {
                command.Parameters.Add(Db.P("@sp", productId)); command.Parameters.Add(Db.P("@today", DateTime.Today));
                using var rd = command.ExecuteReader();
                while (rd.Read()) lots.Add((rd.GetInt32(0), rd.GetInt32(1)));
            }
            if (lots.Sum(x => x.quantity) < quantity) throw new InvalidOperationException("Số lượng tồn khả dụng không đủ, hoặc hàng đã hết hạn.");
            int orderId = Convert.ToInt32(Db.CommandScalar(conn, tx, @"INSERT INTO DonHang
                (MaKH,MaNV,NgayDat,TongTien,PTTT,TTThanhToan,TTDon,GhiChu)
                OUTPUT INSERTED.MaDH VALUES(@kh,@nv,@now,@total,@method,@payment,N'Đã xử lý',N'Bán tại quầy, đã xuất kho FIFO')",
                Db.P("@kh", customerId), Db.P("@nv", user.EmployeeId), Db.P("@now", DateTime.Now),
                Db.P("@total", price * quantity), Db.P("@method", paymentMethod), Db.P("@payment", paid ? "Đã thanh toán" : "Chưa thanh toán")));
            int detailId = Convert.ToInt32(Db.CommandScalar(conn, tx,
                "INSERT INTO ChiTietDonHang(MaDH,MaSP,SL,DonGia) OUTPUT INSERTED.MaCTDH VALUES(@dh,@sp,@q,@price)",
                Db.P("@dh", orderId), Db.P("@sp", productId), Db.P("@q", quantity), Db.P("@price", price)));
            int rest = quantity;
            foreach (var lot in lots)
            {
                int picked = Math.Min(rest, lot.quantity);
                if (picked <= 0) continue;
                if (Db.CommandRun(conn, tx, "UPDATE LoHang SET SLCon=SLCon-@q WHERE MaLo=@lo AND SLCon>=@q",
                    Db.P("@q", picked), Db.P("@lo", lot.id)) != 1) throw new InvalidOperationException("Lô hàng đã thay đổi tồn kho.");
                Db.CommandRun(conn, tx, "INSERT INTO PhanBoXuatLo(MaCTDH,MaLo,SLXuat) VALUES(@detail,@lo,@q)",
                    Db.P("@detail", detailId), Db.P("@lo", lot.id), Db.P("@q", picked));
                rest -= picked; if (rest == 0) break;
            }
            return orderId;
        });
    }
    // Update SQL and allocate lots in FIFO order when a new order is processed.
    // All statements run in one serializable transaction to avoid negative stock.
    public static void ProcessExistingOrder(Account user, int orderId)
    {
        if (user.Role is not ("Admin" or "Quản lý" or "Nhân viên"))
            throw new UnauthorizedAccessException("Không có quyền xử lý đơn hàng.");
        if (orderId <= 0) throw new ArgumentException("Mã đơn hàng không hợp lệ.");
        Db.Transaction<object?>((conn, tx) =>
        {
            string current = Convert.ToString(Db.CommandScalar(conn, tx,
                "SELECT TTDon FROM DonHang WITH (UPDLOCK, HOLDLOCK) WHERE MaDH=@id",
                Db.P("@id", orderId))) ??
                throw new InvalidOperationException("Đơn hàng không còn tồn tại.");
            if (current != "Mới")
                throw new InvalidOperationException("Chỉ xử lý đơn hàng đang ở trạng thái Mới.");

            var lines = new List<(int detailId, int productId, int quantity)>();
            using (var cmd = new SqlCommand("SELECT MaCTDH,MaSP,SL FROM ChiTietDonHang WHERE MaDH=@id ORDER BY MaCTDH", conn, tx))
            {
                cmd.Parameters.Add(Db.P("@id", orderId));
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) lines.Add((reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));
            }
            if (lines.Count == 0)
                throw new InvalidOperationException("Đơn hàng không có sản phẩm.");
            int alreadyAllocated = Convert.ToInt32(Db.CommandScalar(conn, tx, @"
                SELECT COUNT(*) FROM PhanBoXuatLo pb
                JOIN ChiTietDonHang ct ON ct.MaCTDH=pb.MaCTDH
                WHERE ct.MaDH=@id", Db.P("@id", orderId)));
            if (alreadyAllocated != 0)
                throw new InvalidOperationException("Đơn hàng đã có phân bổ xuất lô, không thể xuất lặp.");

            foreach (var line in lines)
            {
                var lots = new List<(int lotId, int available)>();
                using (var cmd = new SqlCommand(@"
                    SELECT MaLo, SLCon FROM LoHang WITH (UPDLOCK, HOLDLOCK)
                    WHERE MaSP=@sp AND SLCon>0
                      AND (NgayHetHan IS NULL OR NgayHetHan>=@today)
                    ORDER BY NgayNhap, MaLo", conn, tx))
                {
                    cmd.Parameters.Add(Db.P("@sp", line.productId));
                    cmd.Parameters.Add(Db.P("@today", DateTime.Today));
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read()) lots.Add((reader.GetInt32(0), reader.GetInt32(1)));
                }
                if (lots.Sum(x => x.available) < line.quantity)
                    throw new InvalidOperationException($"Sản phẩm mã {line.productId} không đủ tồn khả dụng (không tính lô hết hạn).");

                int needed = line.quantity;
                foreach (var lot in lots)
                {
                    if (needed == 0) break;
                    int picked = Math.Min(needed, lot.available);
                    if (Db.CommandRun(conn, tx,
                        "UPDATE LoHang SET SLCon=SLCon-@q WHERE MaLo=@lo AND SLCon>=@q",
                        Db.P("@q", picked), Db.P("@lo", lot.lotId)) != 1)
                        throw new InvalidOperationException("Tồn kho đã thay đổi, vui lòng thử lại.");
                    Db.CommandRun(conn, tx,
                        "INSERT INTO PhanBoXuatLo(MaCTDH,MaLo,SLXuat) VALUES (@detail,@lo,@q)",
                        Db.P("@detail", line.detailId), Db.P("@lo", lot.lotId), Db.P("@q", picked));
                    needed -= picked;
                }
            }
            if (Db.CommandRun(conn, tx,
                "UPDATE DonHang SET TTDon=N'Đã xử lý' WHERE MaDH=@id AND TTDon=N'Mới'",
                Db.P("@id", orderId)) != 1)
                throw new InvalidOperationException("Không thể lưu trạng thái xử lý đơn hàng.");
            return null;
        });
    }

    // Only orders without a delivery slip can be cancelled. Restore any FIFO allocations.
    public static void CancelExistingOrder(Account user, int orderId, string reason)
    {
        if (user.Role is not ("Admin" or "Quản lý" or "Nhân viên"))
            throw new UnauthorizedAccessException("Không có quyền hủy đơn hàng.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 255)
            throw new ArgumentException("Hãy nhập lý do hủy (tối đa 255 ký tự).");
        Db.Transaction<object?>((conn, tx) =>
        {
            string current = Convert.ToString(Db.CommandScalar(conn, tx,
                "SELECT TTDon FROM DonHang WITH (UPDLOCK, HOLDLOCK) WHERE MaDH=@id",
                Db.P("@id", orderId))) ??
                throw new InvalidOperationException("Đơn hàng không còn tồn tại.");
            if (current is not ("Mới" or "Đã xử lý"))
                throw new InvalidOperationException("Đơn hàng không còn được phép hủy.");
            int deliveryCount = Convert.ToInt32(Db.CommandScalar(conn, tx,
                "SELECT COUNT(*) FROM GiaoNhan WHERE MaDH=@id", Db.P("@id", orderId)));
            if (deliveryCount != 0)
                throw new InvalidOperationException("Đơn đã tạo giao nhận; không thể hủy ở màn hình đơn hàng.");

            var allocations = new List<(int lotId, int quantity)>();
            using (var cmd = new SqlCommand(@"
                SELECT pb.MaLo, SUM(pb.SLXuat) AS SoLuong
                FROM PhanBoXuatLo pb
                JOIN ChiTietDonHang ct ON ct.MaCTDH=pb.MaCTDH
                WHERE ct.MaDH=@id GROUP BY pb.MaLo", conn, tx))
            {
                cmd.Parameters.Add(Db.P("@id", orderId));
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) allocations.Add((reader.GetInt32(0), reader.GetInt32(1)));
            }
            foreach (var alloc in allocations)
            {
                if (Db.CommandRun(conn, tx,
                    "UPDATE LoHang SET SLCon=SLCon+@q WHERE MaLo=@lo AND SLCon+@q<=SLNhap",
                    Db.P("@q", alloc.quantity), Db.P("@lo", alloc.lotId)) != 1)
                    throw new InvalidOperationException("Không thể hoàn tồn kho cho lô đã xuất.");
            }
            Db.CommandRun(conn, tx, @"
                DELETE pb FROM PhanBoXuatLo pb
                JOIN ChiTietDonHang ct ON ct.MaCTDH=pb.MaCTDH
                WHERE ct.MaDH=@id", Db.P("@id", orderId));
            Db.CommandRun(conn, tx,
                "UPDATE DonHang SET TTDon=N'Đã hủy',LyDoHuy=@reason WHERE MaDH=@id",
                Db.P("@reason", reason.Trim()), Db.P("@id", orderId));
            return null;
        });
    }

    // Record a refund request (approval/payment is a separate business step).
    // This avoids a button that changes only an in-memory DataRow.
    public static void RequestRefund(Account user, int orderId, string receivingMethod)
    {
        if (user.Role is not ("Admin" or "Quản lý" or "Nhân viên"))
            throw new UnauthorizedAccessException("Không có quyền tạo yêu cầu hoàn tiền.");
        if (receivingMethod is not ("Tiền mặt" or "Chuyển khoản"))
            throw new ArgumentException("Phương thức nhận tiền không hợp lệ.");
        Db.Transaction<object?>((conn, tx) =>
        {
            string current = Convert.ToString(Db.CommandScalar(conn, tx,
                "SELECT TTDon FROM DonHang WITH (UPDLOCK,HOLDLOCK) WHERE MaDH=@id", Db.P("@id", orderId))) ??
                throw new InvalidOperationException("Đơn hàng không tồn tại.");
            if (current is not ("Đã xử lý" or "Đã hủy"))
                throw new InvalidOperationException("Chỉ tiếp nhận hoàn tiền cho đơn đã xử lý hoặc đã hủy.");
            string payment = Convert.ToString(Db.CommandScalar(conn, tx,
                "SELECT TTThanhToan FROM DonHang WHERE MaDH=@id", Db.P("@id", orderId))) ?? "";
            if (payment != "Đã thanh toán")
                throw new InvalidOperationException("Đơn chưa thanh toán nên không có tiền để hoàn.");
            int existing = Convert.ToInt32(Db.CommandScalar(conn, tx,
                "SELECT COUNT(*) FROM YeuCauHoanTien WHERE MaDH=@id", Db.P("@id", orderId)));
            if (existing > 0)
                throw new InvalidOperationException("Đơn hàng đã có yêu cầu hoàn tiền.");
            int shipping = Convert.ToInt32(Db.CommandScalar(conn, tx,
                "SELECT COUNT(*) FROM GiaoNhan WHERE MaDH=@id AND TTGiao IN (N'Chờ giao',N'Đang giao')", Db.P("@id", orderId)));
            if (shipping > 0)
                throw new InvalidOperationException("Đơn còn đang giao. Hãy xử lý giao nhận trước khi yêu cầu hoàn tiền.");
            decimal amount = Convert.ToDecimal(Db.CommandScalar(conn, tx,
                "SELECT TongTien FROM DonHang WHERE MaDH=@id", Db.P("@id", orderId)) ?? 0m);
            if (amount <= 0)
                throw new InvalidOperationException("Số tiền hoàn phải lớn hơn 0.");
            Db.CommandRun(conn, tx, @"
                INSERT INTO YeuCauHoanTien(MaDH,SoTien,PTNhanTien,TT)
                VALUES(@id,@amount,@method,N'Chờ duyệt')",
                Db.P("@id", orderId), Db.P("@amount", amount), Db.P("@method", receivingMethod));
            Db.CommandRun(conn, tx,
                "UPDATE DonHang SET TTDon=N'Chờ hoàn tiền' WHERE MaDH=@id",
                Db.P("@id", orderId));
            return null;
        });
    }

    public static DataTable StockByPeriod(DateTime start, DateTime end)
    {
        if (start.Date > end.Date) throw new ArgumentException("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        // Dung lich su nhap da hoan tat va xuat theo phan bo FIFO; khong tinh phieu nhap nhap/huy.
        return Db.Table(@"SELECT s.MaSP,s.TenSP,
            (SELECT COALESCE(SUM(ct.SLNhap),0) FROM ChiTietPhieuNhap ct JOIN PhieuNhapKho pn ON ct.MaPN=pn.MaPN
                WHERE ct.MaSP=s.MaSP AND pn.TT=N'Hoàn tất' AND pn.NgayNhap<@start)
            - (SELECT COALESCE(SUM(pb.SLXuat),0) FROM PhanBoXuatLo pb JOIN LoHang lo ON lo.MaLo=pb.MaLo
                WHERE lo.MaSP=s.MaSP AND pb.NgayXuat<@start) AS [Tồn đầu kỳ],
            (SELECT COALESCE(SUM(ct.SLNhap),0) FROM ChiTietPhieuNhap ct JOIN PhieuNhapKho pn ON ct.MaPN=pn.MaPN
                WHERE ct.MaSP=s.MaSP AND pn.TT=N'Hoàn tất' AND pn.NgayNhap>=@start AND pn.NgayNhap<@end) AS [Nhập trong kỳ],
            (SELECT COALESCE(SUM(pb.SLXuat),0) FROM PhanBoXuatLo pb JOIN LoHang lo ON lo.MaLo=pb.MaLo
                WHERE lo.MaSP=s.MaSP AND pb.NgayXuat>=@start AND pb.NgayXuat<@end) AS [Xuất trong kỳ],
            (SELECT COALESCE(SUM(ct.SLNhap),0) FROM ChiTietPhieuNhap ct JOIN PhieuNhapKho pn ON ct.MaPN=pn.MaPN
                WHERE ct.MaSP=s.MaSP AND pn.TT=N'Hoàn tất' AND pn.NgayNhap<@end)
            - (SELECT COALESCE(SUM(pb.SLXuat),0) FROM PhanBoXuatLo pb JOIN LoHang lo ON lo.MaLo=pb.MaLo
                WHERE lo.MaSP=s.MaSP AND pb.NgayXuat<@end) AS [Tồn cuối kỳ]
            FROM SanPham s ORDER BY s.TenSP",
            Db.P("@start", start.Date), Db.P("@end", end.Date.AddDays(1)));
    }
}
