USE OOAD_Bakery;
GO

IF OBJECT_ID(N'dbo.SanPham', N'U') IS NULL
    THROW 51000, N'Table dbo.SanPham was not found.', 1;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.key_constraints
    WHERE name = N'UQ_SP_Ten'
      AND parent_object_id = OBJECT_ID(N'dbo.SanPham')
)
BEGIN
    IF EXISTS (
        SELECT TenSP
        FROM dbo.SanPham
        GROUP BY TenSP
        HAVING COUNT(*) > 1
    )
        THROW 51001, N'Cannot add unique constraint: duplicate product names exist. Resolve them and run this script again.', 1;

    ALTER TABLE dbo.SanPham
        ADD CONSTRAINT UQ_SP_Ten UNIQUE (TenSP);
END;
GO
