using System.Security.Cryptography;
using System.Net.Mail;
using Microsoft.Data.SqlClient;

namespace OOAD.Bakery.Services;
public sealed record Account(int Id, int EmployeeId, string UserName, string Role);
public sealed record AccountProfile(
    string UserName,
    string Role,
    string Status,
    DateTime CreatedAt,
    string FullName,
    string? Phone,
    string? Email,
    string? Address);
public static class AuthService
{
    public static bool HasAccounts() => Convert.ToInt32(Db.Scalar("SELECT COUNT(*) FROM TaiKhoan")) > 0;
    private const int Iterations = 210000;
    public static string Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"PBKDF2${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }
    private static bool Check(string password, string encoded)
    {
        var parts = encoded.Split('$');
        if (parts.Length != 4 || parts[0] != "PBKDF2" || !int.TryParse(parts[1], out int iterations) || iterations < 100000) return false;
        try
        {
            byte[] target = Convert.FromBase64String(parts[3]);
            byte[] computed = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(parts[2]), iterations, HashAlgorithmName.SHA256, target.Length);
            return CryptographicOperations.FixedTimeEquals(computed, target);
        }
        catch (FormatException) { return false; }
    }
    public static void CreateFirstAdmin(string fullName, string username, string password)
    {
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(username) || password.Length < 8)
            throw new ArgumentException("Nhập họ tên, tên đăng nhập và mật khẩu tối thiểu 8 ký tự.");
        Db.Transaction<object?>((conn, tx) =>
        {
            if (Convert.ToInt32(Db.CommandScalar(conn,tx,"SELECT COUNT(*) FROM TaiKhoan")) != 0)
                throw new InvalidOperationException("Hệ thống đã có tài khoản; không thể khởi tạo thêm Admin.");
            int employeeId = Convert.ToInt32(Db.CommandScalar(conn,tx,
                "INSERT INTO NhanVien(HoTen) OUTPUT INSERTED.MaNV VALUES (@name)",Db.P("@name",fullName.Trim())));
            Db.CommandRun(conn,tx,
                "INSERT INTO TaiKhoan(TenTK,MatKhau,VaiTro,TT,MaNV) VALUES (@u,@p,N'Admin',N'Hoạt động',@id)",
                Db.P("@u",username.Trim()),Db.P("@p",Hash(password)),Db.P("@id",employeeId));
            return null;
        });
    }
    public static Account? Login(string username, string password)
    {
        var rows = Db.Table("SELECT MaTK,MaNV,TenTK,MatKhau,VaiTro,TT FROM TaiKhoan WHERE TenTK=@u",
            Db.P("@u",username.Trim()));
        if (rows.Rows.Count != 1) return null;
        var row = rows.Rows[0];
        if (!string.Equals(Convert.ToString(row["TT"]),"Hoạt động",StringComparison.OrdinalIgnoreCase)) return null;
        if (!Check(password,Convert.ToString(row["MatKhau"]) ?? "")) return null;
        return new Account(Convert.ToInt32(row["MaTK"]),Convert.ToInt32(row["MaNV"]),
            Convert.ToString(row["TenTK"])!,Convert.ToString(row["VaiTro"])!);
    }
    public static AccountProfile GetProfile(Account account)
    {
        var rows=Db.Table(@"SELECT t.TenTK,t.VaiTro,t.TT,t.NgayTao,
                    n.HoTen,n.SDT,n.Email,n.DiaChi
                FROM TaiKhoan t JOIN NhanVien n ON n.MaNV=t.MaNV
                WHERE t.MaTK=@accountId AND t.MaNV=@employeeId",
            Db.P("@accountId",account.Id),Db.P("@employeeId",account.EmployeeId));
        if(rows.Rows.Count!=1)throw new InvalidOperationException("Không tìm thấy tài khoản cá nhân.");
        var row=rows.Rows[0];
        return new AccountProfile(
            Convert.ToString(row["TenTK"])!,
            Convert.ToString(row["VaiTro"])!,
            Convert.ToString(row["TT"])!,
            Convert.ToDateTime(row["NgayTao"]),
            Convert.ToString(row["HoTen"])!,
            OptionalValue(row["SDT"]),
            OptionalValue(row["Email"]),
            OptionalValue(row["DiaChi"]));
    }
    public static void UpdateProfile(Account account,string fullName,string? phone,string? email,string? address)
    {
        fullName=fullName.Trim();
        phone=OptionalValue(phone);
        email=OptionalValue(email);
        address=OptionalValue(address);

        if(fullName.Length==0 || fullName.Length>100)
            throw new ArgumentException("Họ tên là bắt buộc và không được vượt quá 100 ký tự.");
        if(phone is not null && (phone.Length>15 || !System.Text.RegularExpressions.Regex.IsMatch(phone,@"^\+?[0-9]{9,15}$")))
            throw new ArgumentException("Số điện thoại phải gồm 9-15 chữ số, có thể bắt đầu bằng dấu +.");
        if(email is not null)
        {
            if(email.Length>120)throw new ArgumentException("Email không được vượt quá 120 ký tự.");
            try
            {
                if(!string.Equals(new MailAddress(email).Address,email,StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Email không hợp lệ.");
            }
            catch(FormatException)
            {
                throw new ArgumentException("Email không hợp lệ.");
            }
        }
        if(address is not null && address.Length>255)
            throw new ArgumentException("Địa chỉ không được vượt quá 255 ký tự.");

        Db.Transaction<object?>((conn,tx)=>
        {
            EnsureActiveAccount(conn,tx,account);
            if(phone is not null && Convert.ToInt32(Db.CommandScalar(conn,tx,
                @"SELECT COUNT(*) FROM NhanVien n WITH (UPDLOCK,HOLDLOCK)
                  JOIN TaiKhoan t ON t.MaNV=n.MaNV
                  WHERE n.MaNV<>@employeeId AND n.SDT=@phone",
                Db.P("@employeeId",account.EmployeeId),Db.P("@phone",phone)))>0)
                throw new InvalidOperationException("Số điện thoại đã được tài khoản khác sử dụng. Vui lòng nhập lại.");
            if(email is not null && Convert.ToInt32(Db.CommandScalar(conn,tx,
                @"SELECT COUNT(*) FROM NhanVien n WITH (UPDLOCK,HOLDLOCK)
                  JOIN TaiKhoan t ON t.MaNV=n.MaNV
                  WHERE n.MaNV<>@employeeId AND n.Email=@email",
                Db.P("@employeeId",account.EmployeeId),Db.P("@email",email)))>0)
                throw new InvalidOperationException("Email đã được tài khoản khác sử dụng. Vui lòng nhập lại.");

            int updated=Db.CommandRun(conn,tx,
                @"UPDATE NhanVien SET HoTen=@name,SDT=@phone,Email=@email,DiaChi=@address
                  WHERE MaNV=@employeeId AND EXISTS(
                      SELECT 1 FROM TaiKhoan
                      WHERE MaTK=@accountId AND MaNV=@employeeId AND TT=N'Hoạt động')",
                Db.P("@name",fullName),Db.P("@phone",phone),Db.P("@email",email),
                Db.P("@address",address),Db.P("@employeeId",account.EmployeeId),Db.P("@accountId",account.Id));
            if(updated!=1)throw new InvalidOperationException("Tài khoản không còn hoạt động. Vui lòng đăng nhập lại.");
            return null;
        });
    }
    public static void ChangePassword(Account account,string currentPassword,string newPassword,string confirmation)
    {
        if(string.IsNullOrEmpty(currentPassword))
            throw new ArgumentException("Vui lòng nhập mật khẩu hiện tại.");
        if(string.IsNullOrEmpty(newPassword) || newPassword.Length<8)
            throw new ArgumentException("Mật khẩu mới phải có ít nhất 8 ký tự.");
        if(!string.Equals(newPassword,confirmation,StringComparison.Ordinal))
            throw new ArgumentException("Mật khẩu xác nhận không khớp.");

        Db.Transaction<object?>((conn,tx)=>
        {
            string? oldHash=Convert.ToString(Db.CommandScalar(conn,tx,
                @"SELECT MatKhau FROM TaiKhoan WITH (UPDLOCK,HOLDLOCK)
                  WHERE MaTK=@accountId AND MaNV=@employeeId AND TT=N'Hoạt động'",
                Db.P("@accountId",account.Id),Db.P("@employeeId",account.EmployeeId)));
            if(oldHash is null)throw new InvalidOperationException("Tài khoản không còn hoạt động. Vui lòng đăng nhập lại.");
            if(!Check(currentPassword,oldHash))
                throw new InvalidOperationException("Mật khẩu hiện tại không chính xác. Vui lòng nhập lại.");

            int updated=Db.CommandRun(conn,tx,
                @"UPDATE TaiKhoan SET MatKhau=@newHash
                  WHERE MaTK=@accountId AND MaNV=@employeeId AND MatKhau=@oldHash AND TT=N'Hoạt động'",
                Db.P("@newHash",Hash(newPassword)),Db.P("@accountId",account.Id),
                Db.P("@employeeId",account.EmployeeId),Db.P("@oldHash",oldHash));
            if(updated!=1)throw new InvalidOperationException("Tài khoản đã thay đổi. Vui lòng đăng nhập lại.");
            return null;
        });
    }
    private static void EnsureActiveAccount(SqlConnection conn,SqlTransaction tx,Account account)
    {
        if(Convert.ToInt32(Db.CommandScalar(conn,tx,
            "SELECT COUNT(*) FROM TaiKhoan WITH (UPDLOCK,HOLDLOCK) WHERE MaTK=@accountId AND MaNV=@employeeId AND TT=N'Hoạt động'",
            Db.P("@accountId",account.Id),Db.P("@employeeId",account.EmployeeId)))!=1)
            throw new InvalidOperationException("Tài khoản không còn hoạt động. Vui lòng đăng nhập lại.");
    }
    private static string? OptionalValue(object? value)
    {
        string? text=value is DBNull?null:Convert.ToString(value);
        return string.IsNullOrWhiteSpace(text)?null:text.Trim();
    }
    public static bool CanManageCatalog(Account user) => user.Role is "Admin" or "Quản lý";
}
