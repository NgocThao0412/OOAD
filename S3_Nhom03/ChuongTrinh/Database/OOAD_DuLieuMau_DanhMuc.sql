-- SILENCIO - Du lieu mau danh muc (ban sua ma 3-12 thanh 1-10).
-- Chi chay tren database thu nghiem cuc bo da sao luu.
-- Khong sua schema, khong xoa database, khong tac dong bang SanPham.
USE [OOAD_Bakery];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'OOAD_Bakery'
    THROW 50001, N'Sai database.', 1;
IF OBJECT_ID(N'dbo.DanhMuc', N'U') IS NULL OR OBJECT_ID(N'dbo.SanPham', N'U') IS NULL
    THROW 50002, N'Chưa có bảng cần thiết.', 1;
IF @@TRANCOUNT <> 0
    THROW 50003, N'Hãy chạy trong cửa sổ New Query không có transaction đang mở.', 1;
IF (SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.DanhMuc')) <> 4
    THROW 50004, N'Cấu trúc DanhMuc đã thay đổi. Dừng xử lý.', 1;

DECLARE @Mau TABLE (
    MaDM INT PRIMARY KEY, TenDM NVARCHAR(100) NOT NULL,
    MoTa NVARCHAR(255), TT NVARCHAR(30) NOT NULL
);
INSERT INTO @Mau (MaDM, TenDM, MoTa, TT) VALUES
    (1, N'Bánh kem', N'Bánh kem sinh nhật, bánh kem trang trí và bánh kem theo yêu cầu.', N'Đang dùng'),
    (2, N'Bánh mì', N'Các loại bánh mì ngọt và bánh mì mặn.', N'Đang dùng'),
    (3, N'Bánh ngọt', N'Các loại bánh ngọt dùng trong bữa nhẹ và tráng miệng.', N'Đang dùng'),
    (4, N'Bánh quy', N'Bánh quy bơ, bánh quy sô-cô-la và các loại bánh quy giòn.', N'Đang dùng'),
    (5, N'Bánh tart', N'Bánh tart trứng, tart trái cây và tart kem.', N'Đang dùng'),
    (6, N'Bánh su kem', N'Bánh su nhân kem sữa, vani hoặc sô-cô-la.', N'Đang dùng'),
    (7, N'Bánh mousse', N'Bánh mousse trái cây, sô-cô-la và các vị khác.', N'Đang dùng'),
    (8, N'Bánh cupcake', N'Bánh nhỏ trang trí kem, phù hợp cho tiệc và quà tặng.', N'Đang dùng'),
    (9, N'Bánh croissant', N'Bánh sừng bò truyền thống và các loại có nhân.', N'Đang dùng'),
    (10, N'Bánh trung thu', N'Danh mục bánh theo mùa, dùng để thử trạng thái ngừng dùng.', N'Ngừng dùng');

DECLARE @Luu TABLE (
    MaDM INT PRIMARY KEY, TenDM NVARCHAR(100) NOT NULL,
    MoTa NVARCHAR(255), TT NVARCHAR(30) NOT NULL
);
DECLARE @SoDong BIGINT, @Khoa BIGINT, @IdentityOn BIT = 0;

BEGIN TRY
    BEGIN TRANSACTION;
    SELECT @SoDong = COUNT_BIG(*) FROM dbo.DanhMuc WITH (TABLOCKX, HOLDLOCK);

    IF @SoDong = 0
    BEGIN
        INSERT INTO @Luu SELECT MaDM, TenDM, MoTa, TT FROM @Mau;
    END
    ELSE IF @SoDong = 10 AND NOT EXISTS (
        SELECT 1 FROM @Mau m
        WHERE NOT EXISTS (SELECT 1 FROM dbo.DanhMuc d WHERE d.MaDM = m.MaDM AND d.TenDM = m.TenDM)
    )
    BEGIN
        -- Da dung ma 1-10: giu nguyen du lieu, ke ca mo ta da sua.
        COMMIT TRANSACTION;
        PRINT N'Dữ liệu đã có mã 1-10. Không thay đổi.';
        SELECT MaDM, TenDM, MoTa, TT FROM dbo.DanhMuc ORDER BY MaDM;
        RETURN;
    END
    ELSE IF @SoDong = 10 AND NOT EXISTS (
        SELECT 1 FROM @Mau m
        WHERE NOT EXISTS (SELECT 1 FROM dbo.DanhMuc d WHERE d.MaDM = m.MaDM + 2 AND d.TenDM = m.TenDM)
    )
    BEGIN
        -- Chi chuyen dung 10 danh muc mau cu, khong co san pham tham chieu.
        SELECT @Khoa = COUNT_BIG(*) FROM dbo.SanPham WITH (TABLOCKX, HOLDLOCK);
        IF EXISTS (SELECT 1 FROM dbo.SanPham s JOIN dbo.DanhMuc d ON s.MaDM = d.MaDM)
            THROW 50005, N'Danh mục đã có sản phẩm. Không đổi mã.', 1;
        IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE referenced_object_id=OBJECT_ID(N'dbo.DanhMuc') AND parent_object_id<>OBJECT_ID(N'dbo.SanPham'))
            THROW 50006, N'Có bảng khác tham chiếu danh mục. Không đổi mã.', 1;

        -- Bao toan ten, mo ta va trang thai hien tai.
        INSERT INTO @Luu SELECT MaDM - 2, TenDM, MoTa, TT FROM dbo.DanhMuc;
    END
    ELSE
        THROW 50007, N'Dữ liệu không đúng bộ mẫu 3-12 hoặc 1-10. Không thay đổi.', 1;

    IF EXISTS (SELECT 1 FROM sys.triggers WHERE parent_id=OBJECT_ID(N'dbo.DanhMuc') AND is_disabled=0)
        THROW 50008, N'Bảng có trigger đang hoạt động. Dừng xử lý.', 1;

    IF @SoDong = 10
        DELETE FROM dbo.DanhMuc;

    SET IDENTITY_INSERT dbo.DanhMuc ON;
    SET @IdentityOn = 1;
    INSERT INTO dbo.DanhMuc (MaDM, TenDM, MoTa, TT)
    SELECT MaDM, TenDM, MoTa, TT FROM @Luu;
    SET IDENTITY_INSERT dbo.DanhMuc OFF;
    SET @IdentityOn = 0;

    IF (SELECT COUNT(*) FROM dbo.DanhMuc) <> 10 OR EXISTS (
        SELECT MaDM, TenDM, MoTa, TT FROM @Luu
        EXCEPT
        SELECT MaDM, TenDM, MoTa, TT FROM dbo.DanhMuc
    )
        THROW 50009, N'Dữ liệu không khớp. Hủy thay đổi.', 1;

    COMMIT TRANSACTION;
    PRINT N'Thành công: 10 danh mục có mã từ 1 đến 10.';
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    IF @IdentityOn = 1 SET IDENTITY_INSERT dbo.DanhMuc OFF;
    THROW;
END CATCH;

SELECT MaDM, TenDM, MoTa, TT FROM dbo.DanhMuc ORDER BY MaDM ASC;
