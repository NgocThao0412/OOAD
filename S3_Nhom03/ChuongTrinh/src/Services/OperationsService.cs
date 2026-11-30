using System.Data;
using Microsoft.Data.SqlClient;
namespace OOAD.Bakery.Services;
public static class OperationsService
{
    private static void Demand(Account user)
    {
        if(!AuthService.CanManageCatalog(user))throw new UnauthorizedAccessException("Không có quyền thực hiện nghiệp vụ này.");
    }
    public static DataTable Suppliers()=>Db.Table("SELECT MaNCC,TenNCC FROM NhaCungCap ORDER BY TenNCC");
    public static DataTable Customers()=>Db.Table("SELECT MaKH,HoTen FROM KhachHang ORDER BY HoTen");
    public static DataTable Products()=>Db.Table("SELECT MaSP,TenSP,GiaBan FROM SanPham WHERE TT=N'Đang bán' ORDER BY TenSP");
    public static int Receive(Account user,int supplierId,int productId,int quantity,decimal cost,DateTime expiry)
    {
        Demand(user);
        if(quantity<=0 || cost<0 || expiry.Date<DateTime.Today)throw new ArgumentException("Số lượng, giá vốn hoặc hạn sử dụng không hợp lệ.");
        return Db.Transaction((conn,tx)=>
        {
            if(Convert.ToInt32(Db.CommandScalar(conn,tx,"SELECT COUNT(*) FROM NhaCungCap WHERE MaNCC=@id",Db.P("@id",supplierId)))==0)
                throw new ArgumentException("Nhà cung cấp không tồn tại.");
            if(Convert.ToInt32(Db.CommandScalar(conn,tx,"SELECT COUNT(*) FROM SanPham WHERE MaSP=@id AND TT=N'Đang bán'",Db.P("@id",productId)))==0)
                throw new ArgumentException("Sản phẩm không tồn tại hoặc đã ngừng bán.");
            DateTime now=DateTime.Now;
            int receipt=Convert.ToInt32(Db.CommandScalar(conn,tx,
                "INSERT INTO PhieuNhapKho(NgayNhap,MaNCC,MaNV,TongTien,TT) OUTPUT INSERTED.MaPN VALUES(@now,@supplier,@employee,@total,N'Hoàn tất')",
                Db.P("@now",now),Db.P("@supplier",supplierId),Db.P("@employee",user.EmployeeId),Db.P("@total",quantity*cost)));
            int line=Convert.ToInt32(Db.CommandScalar(conn,tx,
                "INSERT INTO ChiTietPhieuNhap(MaPN,MaSP,SLNhap,GiaVon) OUTPUT INSERTED.MaCTPN VALUES(@pn,@sp,@q,@cost)",
                Db.P("@pn",receipt),Db.P("@sp",productId),Db.P("@q",quantity),Db.P("@cost",cost)));
            Db.CommandRun(conn,tx,@"INSERT INTO LoHang(MaCTPN,MaSP,NgayNhap,NgayHetHan,SLNhap,SLCon,GiaVon)
                VALUES(@line,@sp,@now,@expiry,@q,@q,@cost)",Db.P("@line",line),Db.P("@sp",productId),
                Db.P("@now",now),Db.P("@expiry",expiry.Date.AddDays(1).AddTicks(-1)),Db.P("@q",quantity),Db.P("@cost",cost));
            return receipt;
        });
    }
    public static int CreateCounterOrder(Account user,int customerId,int productId,int quantity,string paymentMethod,bool paid)
    {
        if(quantity<=0)throw new ArgumentException("Số lượng đặt phải lớn hơn 0.");
        if(string.IsNullOrWhiteSpace(paymentMethod))throw new ArgumentException("Chọn phương thức thanh toán.");
        return Db.Transaction((conn,tx)=>
        {
            if(Convert.ToInt32(Db.CommandScalar(conn,tx,"SELECT COUNT(*) FROM KhachHang WHERE MaKH=@id",Db.P("@id",customerId)))==0)
                throw new ArgumentException("Khách hàng không tồn tại.");
            object? priceObj=Db.CommandScalar(conn,tx,"SELECT GiaBan FROM SanPham WHERE MaSP=@sp AND TT=N'Đang bán'",Db.P("@sp",productId));
            if(priceObj is null)throw new ArgumentException("Sản phẩm không tồn tại hoặc không còn bán.");
            decimal price=Convert.ToDecimal(priceObj);
            var lots=new List<(int id,int quantity)>();
            using(var command=new SqlCommand(@"SELECT MaLo,SLCon FROM LoHang WITH (UPDLOCK,HOLDLOCK)
                WHERE MaSP=@sp AND SLCon>0 AND (NgayHetHan IS NULL OR NgayHetHan>=@today)
                ORDER BY NgayNhap,MaLo",conn,tx))
            {
                command.Parameters.Add(Db.P("@sp",productId));command.Parameters.Add(Db.P("@today",DateTime.Today));
                using var rd=command.ExecuteReader();
                while(rd.Read())lots.Add((rd.GetInt32(0),rd.GetInt32(1)));
            }
            if(lots.Sum(x=>x.quantity)<quantity)throw new InvalidOperationException("Số lượng tồn khả dụng không đủ, hoặc hàng đã hết hạn.");
            int orderId=Convert.ToInt32(Db.CommandScalar(conn,tx,@"INSERT INTO DonHang
                (MaKH,MaNV,NgayDat,TongTien,PTTT,TTThanhToan,TTDon,GhiChu)
                OUTPUT INSERTED.MaDH VALUES(@kh,@nv,@now,@total,@method,@payment,N'Đã xử lý',N'Bán tại quầy, đã xuất kho FIFO')",
                Db.P("@kh",customerId),Db.P("@nv",user.EmployeeId),Db.P("@now",DateTime.Now),
                Db.P("@total",price*quantity),Db.P("@method",paymentMethod),Db.P("@payment",paid?"Đã thanh toán":"Chưa thanh toán")));
            int detailId=Convert.ToInt32(Db.CommandScalar(conn,tx,
                "INSERT INTO ChiTietDonHang(MaDH,MaSP,SL,DonGia) OUTPUT INSERTED.MaCTDH VALUES(@dh,@sp,@q,@price)",
                Db.P("@dh",orderId),Db.P("@sp",productId),Db.P("@q",quantity),Db.P("@price",price)));
            int rest=quantity;
            foreach(var lot in lots)
            {
                int picked=Math.Min(rest,lot.quantity);
                if(picked<=0)continue;
                if(Db.CommandRun(conn,tx,"UPDATE LoHang SET SLCon=SLCon-@q WHERE MaLo=@lo AND SLCon>=@q",
                    Db.P("@q",picked),Db.P("@lo",lot.id))!=1)throw new InvalidOperationException("Lô hàng đã thay đổi tồn kho.");
                Db.CommandRun(conn,tx,"INSERT INTO PhanBoXuatLo(MaCTDH,MaLo,SLXuat) VALUES(@detail,@lo,@q)",
                    Db.P("@detail",detailId),Db.P("@lo",lot.id),Db.P("@q",picked));
                rest-=picked;if(rest==0)break;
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

    public static DataTable StockByPeriod(DateTime start,DateTime end)
    {
        if(start.Date>end.Date)throw new ArgumentException("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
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
            Db.P("@start",start.Date),Db.P("@end",end.Date.AddDays(1)));
    }
}
