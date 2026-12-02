using System.Data;
namespace OOAD.Bakery.Services;

public static class CatalogService
{
    private static void Demand(Account a)
    {
        if (!AuthService.CanManageCatalog(a)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý danh mục và sản phẩm.");
    }
    public static DataTable Categories(string search = "") => Db.Table(
    "SELECT MaDM AS [Mã DM],TenDM AS [Tên danh mục],MoTa AS [Mô tả],TT AS [Trạng thái] FROM DanhMuc WHERE TenDM LIKE @s ORDER BY MaDM ASC",
    Db.P("@s", "%" + search.Trim() + "%"));
    public static DataTable CategoryOptions(int? currentId = null) =>
     Db.Table(
         @"SELECT MaDM, TenDM
          FROM DanhMuc
          WHERE TT = N'Đang dùng' OR MaDM = @id
          ORDER BY TenDM",
         Db.P("@id", currentId)
     );
    public static DataTable Products(string search = "", decimal? minPrice = null, decimal? maxPrice = null) => Db.Table(@"
        SELECT sp.MaSP AS [Mã SP],sp.TenSP AS [Tên sản phẩm],sp.MaDM AS [Mã DM],dm.TenDM AS [Danh mục],
          sp.GiaBan AS [Giá bán],sp.TrongLuong AS [Trọng lượng (g)],sp.HSD AS [HSD (ngày)],
          sp.NguongTon AS [Ngưỡng tồn],COALESCE(stock.Total,0) AS [Tồn hiện tại],sp.TT AS [Trạng thái],
          sp.ThanhPhan AS [Thành phần],sp.MoTa AS [Mô tả],sp.HinhAnh AS [Hình ảnh]
        FROM SanPham sp JOIN DanhMuc dm ON dm.MaDM=sp.MaDM
        OUTER APPLY (SELECT SUM(SLCon) AS Total FROM LoHang WHERE MaSP=sp.MaSP) stock
        WHERE (sp.TenSP LIKE @s OR dm.TenDM LIKE @s OR sp.MaSP=TRY_CONVERT(INT,@code))
          AND (@minPrice IS NULL OR sp.GiaBan>=@minPrice)
          AND (@maxPrice IS NULL OR sp.GiaBan<=@maxPrice)
        ORDER BY sp.MaSP ASC",
        Db.P("@s", "%" + search.Trim() + "%"), Db.P("@code", search.Trim()),
        Db.P("@minPrice", minPrice), Db.P("@maxPrice", maxPrice));


    public sealed record ProductInfo(
        int Id,
        string Name,
        string Category,
        string Image,
        string Ingredients,
        string Description,
        decimal? Weight,
        decimal Price,
        int? ShelfLife,
        int LowStock,
        int CurrentStock,
        string Status
    );

    public static ProductInfo GetProductDetails(Account a, int id)
    {
        Demand(a);

        var data = Db.Table(@"
            SELECT
                sp.MaSP, sp.TenSP, dm.TenDM,
                sp.HinhAnh, sp.ThanhPhan, sp.MoTa,
                sp.TrongLuong, sp.GiaBan, sp.HSD,
                sp.NguongTon, sp.TT,
                COALESCE(
                    (SELECT SUM(lo.SLCon)
                     FROM LoHang lo
                     WHERE lo.MaSP = sp.MaSP), 0
                ) AS TonHienTai
            FROM SanPham sp
            INNER JOIN DanhMuc dm ON dm.MaDM = sp.MaDM
            WHERE sp.MaSP = @id",
            Db.P("@id", id));

        if (data.Rows.Count == 0)
            throw new InvalidOperationException("Sản phẩm không tồn tại.");

        var r = data.Rows[0];

        string Str(string col) =>
            r[col] == DBNull.Value ? "" : Convert.ToString(r[col]) ?? "";

        return new ProductInfo(
            Convert.ToInt32(r["MaSP"]),
            Str("TenSP"),
            Str("TenDM"),
            Str("HinhAnh"),
            Str("ThanhPhan"),
            Str("MoTa"),
            r["TrongLuong"] == DBNull.Value ? null : Convert.ToDecimal(r["TrongLuong"]),
            Convert.ToDecimal(r["GiaBan"]),
            r["HSD"] == DBNull.Value ? null : Convert.ToInt32(r["HSD"]),
            Convert.ToInt32(r["NguongTon"]),
            Convert.ToInt32(r["TonHienTai"]),
            Str("TT")
        );
    }
    public static void SaveCategory(Account a, int? id, string name, string description, string status)
    {
        Demand(a); name = name.Trim(); description = description.Trim();
        if (name.Length == 0 || name.Length > 100) throw new ArgumentException("Tên danh mục phải từ 1 đến 100 ký tự.");
        if (description.Length > 255) throw new ArgumentException("Mô tả tối đa 255 ký tự.");
        if (status is not ("Đang dùng" or "Ngừng dùng")) throw new ArgumentException("Trạng thái danh mục không hợp lệ.");
        if (Convert.ToInt32(Db.Scalar("SELECT COUNT(*) FROM DanhMuc WHERE TenDM=@n AND (@id IS NULL OR MaDM<>@id)",
            Db.P("@n", name), Db.P("@id", id))) > 0) throw new ArgumentException("Tên danh mục đã tồn tại.");

        if (id is null)
        {
            Db.Transaction((conn, tx) =>
            {
                Db.CommandScalar(conn, tx,
                    "SELECT COUNT_BIG(*) FROM dbo.DanhMuc WITH (TABLOCKX, HOLDLOCK)");

                int newId = Convert.ToInt32(
                    Db.CommandScalar(conn, tx, @"
                SELECT MIN(c.MaDM)
                FROM (
                    SELECT CAST(1 AS BIGINT) AS MaDM
                    UNION ALL
                    SELECT CAST(MaDM AS BIGINT) + 1
                    FROM dbo.DanhMuc
                    WHERE MaDM >= 1
                ) c
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM dbo.DanhMuc d
                    WHERE d.MaDM = c.MaDM
                )
            "));

                Db.CommandRun(conn, tx, @"
            SET IDENTITY_INSERT dbo.DanhMuc ON;

            BEGIN TRY
                INSERT INTO dbo.DanhMuc
                    (MaDM, TenDM, MoTa, TT)
                VALUES (@id, @n, @m, @t);
            END TRY
            BEGIN CATCH
                SET IDENTITY_INSERT dbo.DanhMuc OFF;
                THROW;
            END CATCH;

            SET IDENTITY_INSERT dbo.DanhMuc OFF;
        ",
                    Db.P("@id", newId),
                    Db.P("@n", name),
                    Db.P("@m", description),
                    Db.P("@t", status));

                return newId;
            });
        }
        else
        {
            Db.Transaction((conn, tx) =>
            {
                var current = Db.CommandScalar(conn, tx,
                    "SELECT TT FROM dbo.DanhMuc WITH (UPDLOCK,HOLDLOCK) WHERE MaDM=@id", Db.P("@id", id));
                if (current is null)
                    throw new InvalidOperationException("Danh mục không còn tồn tại.");
                if (status == "Ngừng dùng")
                    EnsureCategoryEmpty(conn, tx, id.Value);
                if (Db.CommandRun(conn, tx,
                    "UPDATE DanhMuc SET TenDM=@n,MoTa=@m,TT=@t WHERE MaDM=@id",
                    Db.P("@n", name), Db.P("@m", description), Db.P("@t", status), Db.P("@id", id)) != 1)
                    throw new InvalidOperationException("Danh mục không còn tồn tại.");
                return true;
            });
        }
    }

    private static void EnsureCategoryEmpty(Microsoft.Data.SqlClient.SqlConnection conn,
        Microsoft.Data.SqlClient.SqlTransaction tx, int id)
    {
        long count = Convert.ToInt64(Db.CommandScalar(conn, tx,
            "SELECT COUNT_BIG(*) FROM dbo.SanPham WITH (UPDLOCK,HOLDLOCK) WHERE MaDM=@id",
            Db.P("@id", id)));
        if (count > 0)
            throw new InvalidOperationException("Không thể ẩn danh mục vì vẫn còn sản phẩm liên kết.");
    }

    public static string HideCategory(Account a, int id)
    {
        Demand(a);
        return Db.Transaction((conn, tx) =>
        {
            var status = Db.CommandScalar(conn, tx,
                "SELECT TT FROM dbo.DanhMuc WITH (UPDLOCK,HOLDLOCK) WHERE MaDM=@id", Db.P("@id", id));
            if (status is null)
                throw new InvalidOperationException("Danh mục không còn tồn tại.");
            EnsureCategoryEmpty(conn, tx, id);
            if (Convert.ToString(status) == "Ngừng dùng")
                return "Danh mục đã ở trạng thái Ngừng dùng.";
            if (Db.CommandRun(conn, tx,
                "UPDATE dbo.DanhMuc SET TT=N'Ngừng dùng' WHERE MaDM=@id", Db.P("@id", id)) != 1)
                throw new InvalidOperationException("Danh mục không còn tồn tại.");
            return "Ẩn danh mục thành công.";
        });
    }

    public sealed record ProductInput(int? Id, string Name, int CategoryId, string Image, string Ingredients, string Description,
        decimal? Weight, decimal Price, int? ShelfLife, int LowStock, string Status);
    public static void SaveProduct(Account a, ProductInput p)
    {
        Demand(a);
        string name = p.Name.Trim();
        if (a.Role != "Admin")
        {
            if (p.Id is null && p.LowStock != 0)
                throw new UnauthorizedAccessException("Chỉ Admin được đặt ngưỡng tồn kho.");
            if (p.Id is int productId)
            {
                object? threshold = Db.Scalar("SELECT NguongTon FROM SanPham WHERE MaSP=@id", Db.P("@id", productId));
                if (threshold is null)
                    throw new InvalidOperationException("Sản phẩm không còn tồn tại.");
                if (Convert.ToInt32(threshold) != p.LowStock)
                    throw new UnauthorizedAccessException("Chỉ Admin được thay đổi ngưỡng tồn kho.");
            }
        }
        if (name.Length is < 1 or > 150) throw new ArgumentException("Tên sản phẩm phải từ 1 đến 150 ký tự.");
        if (p.Price < 0 || p.Weight is <= 0 || p.ShelfLife is <= 0 || p.LowStock < 0) throw new ArgumentException("Giá bán, trọng lượng, HSD hoặc ngưỡng tồn không hợp lệ.");
        if (p.Image.Length > 255) throw new ArgumentException("Đường dẫn hình ảnh tối đa 255 ký tự.");
        if (p.Status is not ("Đang bán" or "Ẩn"))
            throw new ArgumentException("Trạng thái không hợp lệ.");
        Db.Transaction((conn, tx) =>
        {
            int validCategory = Convert.ToInt32(Db.CommandScalar(conn, tx,
    @"SELECT COUNT(*)
      FROM dbo.DanhMuc WITH (UPDLOCK,HOLDLOCK)
      WHERE MaDM = @categoryId
        AND (
            TT = N'Đang dùng'
            OR (
                @productId IS NOT NULL
                AND MaDM = (
                    SELECT MaDM
                    FROM SanPham
                    WHERE MaSP = @productId
                )
            )
        )",
    Db.P("@categoryId", p.CategoryId),
    Db.P("@productId", p.Id)
));

            if (validCategory == 0)
                throw new ArgumentException(
                    "Danh mục không tồn tại hoặc đã ngừng dùng.");
            const string values = "TenSP=@n,MaDM=@dm,HinhAnh=@h,ThanhPhan=@tp,MoTa=@m,TrongLuong=@w,GiaBan=@g,HSD=@hs,NguongTon=@nt,TT=@tt";
            const string valuesNoThreshold = "TenSP=@n,MaDM=@dm,HinhAnh=@h,ThanhPhan=@tp,MoTa=@m,TrongLuong=@w,GiaBan=@g,HSD=@hs,TT=@tt";
            var args = new[]{Db.P("@n",name),Db.P("@dm",p.CategoryId),Db.P("@h",NullIfEmpty(p.Image)),Db.P("@tp",NullIfEmpty(p.Ingredients)),
                Db.P("@m",NullIfEmpty(p.Description)),Db.P("@w",p.Weight),Db.P("@g",p.Price),Db.P("@hs",p.ShelfLife),Db.P("@nt",p.LowStock),Db.P("@tt",p.Status),Db.P("@id",p.Id)};
            if (p.Id is null)
            {
                if (a.Role == "Admin")
                    Db.CommandRun(conn, tx, "INSERT INTO SanPham(TenSP,MaDM,HinhAnh,ThanhPhan,MoTa,TrongLuong,GiaBan,HSD,NguongTon,TT) VALUES(@n,@dm,@h,@tp,@m,@w,@g,@hs,@nt,@tt)", args);
                else
                    Db.CommandRun(conn, tx, "INSERT INTO SanPham(TenSP,MaDM,HinhAnh,ThanhPhan,MoTa,TrongLuong,GiaBan,HSD,TT) VALUES(@n,@dm,@h,@tp,@m,@w,@g,@hs,@tt)", args);
            }
            else if (Db.CommandRun(conn, tx, "UPDATE SanPham SET " + (a.Role == "Admin" ? values : valuesNoThreshold) + " WHERE MaSP=@id", args) != 1)
                throw new InvalidOperationException("Sản phẩm không còn tồn tại.");
            return true;
        });
    }
    private static object? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    public static string DeleteProduct(Account a, int id)
    {
        Demand(a);
        return Db.Transaction((conn, tx) =>
        {
            object? productId = Db.CommandScalar(conn, tx,
                "SELECT MaSP FROM dbo.SanPham WITH (UPDLOCK,HOLDLOCK) WHERE MaSP=@id", Db.P("@id", id));
            if (productId is null)
                throw new InvalidOperationException("Sản phẩm không còn tồn tại.");

            decimal currentStock = Convert.ToDecimal(Db.CommandScalar(conn, tx,
                "SELECT COALESCE(SUM(CONVERT(BIGINT,SLCon)),0) FROM dbo.LoHang WITH (UPDLOCK,HOLDLOCK) WHERE MaSP=@id",
                Db.P("@id", id)));

            long references = Convert.ToInt64(
                Db.CommandScalar(conn, tx, @"SELECT
        (SELECT COUNT_BIG(*)
         FROM dbo.ChiTietPhieuNhap WITH (UPDLOCK,HOLDLOCK)
         WHERE MaSP=@id) +

        (SELECT COUNT_BIG(*)
         FROM dbo.ChiTietDonHang WITH (UPDLOCK,HOLDLOCK)
         WHERE MaSP=@id) +

        (SELECT COUNT_BIG(*)
         FROM dbo.CauHinhGiaBan WITH (UPDLOCK,HOLDLOCK)
         WHERE MaSP=@id) +

        (SELECT COUNT_BIG(*)
         FROM dbo.LoHang WITH (UPDLOCK,HOLDLOCK)
         WHERE MaSP=@id)",
                    Db.P("@id", id)));


            if (currentStock > 0 || references > 0)
            {
                if (Db.CommandRun(conn, tx, "UPDATE dbo.SanPham SET TT=N'Ẩn' WHERE MaSP=@id", Db.P("@id", id)) != 1)
                    throw new InvalidOperationException("Không thể cập nhật trạng thái sản phẩm.");
                return "Sản phẩm còn tồn kho hoặc có dữ liệu nghiệp vụ liên quan nên đã được ẩn để bảo toàn dữ liệu.";
            }

            if (Db.CommandRun(conn, tx, "DELETE FROM dbo.SanPham WHERE MaSP=@id", Db.P("@id", id)) != 1)
                throw new InvalidOperationException("Không thể xóa sản phẩm.");
            return "Sản phẩm không còn tồn kho và chưa phát sinh dữ liệu nghiệp vụ nên đã được xóa vĩnh viễn.";
        });
    }
}
