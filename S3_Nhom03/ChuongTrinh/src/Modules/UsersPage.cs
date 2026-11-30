using System.Data;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;
namespace OOAD.Bakery.Modules;

public sealed class UsersPage : UserControl
{
    private readonly Account account;
    private readonly bool isAdmin;
    private readonly DataGridView grid = Theme.Grid();
    private readonly TextBox find = Theme.TextInput(320);
    public UsersPage(Account a)
    {
        account = a; isAdmin = a.Role == "Admin"; BackColor = Theme.Background;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        layout.Controls.Add(FormsUi.Title(isAdmin ? "Quản lý tài khoản nhân viên" : "Tài khoản cá nhân"), 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
        find.PlaceholderText = "Mã NV / tên TK / họ tên / SĐT / email";
        find.Enabled = isAdmin;
        bar.Controls.Add(find);
        var search = Theme.Button("Tìm kiếm"); search.Enabled = isAdmin;
        search.Click += (_, _) => Reload(notifyWhenNoResults: true); bar.Controls.Add(search);
        find.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reload(notifyWhenNoResults: true); } };
        var add = Theme.Button("+ Tạo tài khoản", true); add.Width = 175; add.Enabled = isAdmin;
        add.Click += (_, _) => CreateUser(); bar.Controls.Add(add);
        var lockAccount = Theme.Button("Khóa / Mở khóa"); lockAccount.Width = 165; lockAccount.Enabled = isAdmin;
        lockAccount.Click += (_, _) => Toggle(); bar.Controls.Add(lockAccount);
        var details = Theme.Button("Xem chi tiết");
        details.Enabled = isAdmin;
        details.Click += (_, _) => OpenDetails(); bar.Controls.Add(details);
        var reload = Theme.Button("Làm mới"); reload.Click += (_, _) => { find.Clear(); Reload(); }; bar.Controls.Add(reload);
        var viewProfile = Theme.Button("Thông tin cá nhân");
        viewProfile.Click += (_, _) => OpenProfile(); bar.Controls.Add(viewProfile);
        var editProfile = Theme.Button("Cập nhật hồ sơ", true);
        editProfile.Click += (_, _) => EditProfile(); bar.Controls.Add(editProfile);
        var changePassword = Theme.Button("Đổi mật khẩu");
        changePassword.Click += (_, _) => ChangePassword(); bar.Controls.Add(changePassword);
        foreach (Control control in bar.Controls)
        {
            if (control is Button button)
            {
                button.AutoSize = true;
                button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                button.MinimumSize = new Size(116, 38);
                button.Padding = new Padding(12, 0, 12, 0);
                button.Margin = new Padding(0, 0, 4, 0);
            }
        }
        layout.Controls.Add(bar, 0, 1); layout.Controls.Add(grid, 0, 2); Reload();
    }
    private static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "Chưa cập nhật" : value;
    private void Reload(bool notifyWhenNoResults = false)
    {
        try
        {
            string term = isAdmin ? find.Text.Trim() : "";
            var results = Db.Table(@"SELECT t.MaTK,t.TenTK,t.VaiTro,t.TT,t.NgayTao,n.HoTen,n.MaNV
                FROM TaiKhoan t JOIN NhanVien n ON t.MaNV=n.MaNV
                WHERE (@isAdmin=0 AND t.MaTK=@accountId)
                    OR (@isAdmin=1 AND (@term=N'' OR n.MaNV=TRY_CONVERT(INT,@term) OR t.TenTK LIKE @pattern
                        OR n.HoTen LIKE @pattern OR COALESCE(n.SDT,'') LIKE @pattern OR COALESCE(n.Email,'') LIKE @pattern))
                ORDER BY n.MaNV ASC",
                Db.P("@isAdmin", isAdmin), Db.P("@accountId", account.Id),
                Db.P("@term", term), Db.P("@pattern", "%" + term + "%"));
            grid.DataSource = results;
            if (notifyWhenNoResults && results.Rows.Count == 0)
                MessageBox.Show("Không tìm thấy nhân viên phù hợp.", "Kết quả tìm kiếm",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void OpenProfile()
    {
        try
        {
            AccountProfile profile = AuthService.GetProfile(account);
            MessageBox.Show(FindForm(),
                $"Họ tên: {profile.FullName}\r\nTên đăng nhập: {profile.UserName}\r\nVai trò: {profile.Role}\r\n" +
                $"Trạng thái: {profile.Status}\r\nNgày tạo: {profile.CreatedAt:dd/MM/yyyy HH:mm}\r\n" +
                $"Số điện thoại: {Display(profile.Phone)}\r\nEmail: {Display(profile.Email)}\r\nĐịa chỉ: {Display(profile.Address)}",
                "Thông tin cá nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void EditProfile()
    {
        try
        {
            AccountProfile profile = AuthService.GetProfile(account);
            using var dialog = new Form();
            var ui = FormsUi.EditorLayout(dialog, "Sửa thông tin cá nhân", 4);
            var fullName = FormsUi.Field(profile.FullName, 100);
            var phone = FormsUi.Field(profile.Phone ?? "", 15);
            var email = FormsUi.Field(profile.Email ?? "", 120);
            var address = FormsUi.Field(profile.Address ?? "", 255);
            FormsUi.AddField(ui, 1, "Họ tên *", fullName);
            FormsUi.AddField(ui, 2, "Số điện thoại", phone);
            FormsUi.AddField(ui, 3, "Email", email);
            FormsUi.AddField(ui, 4, "Địa chỉ", address);
            var save = FormsUi.SaveButton(ui, 5, () =>
            {
                try
                {
                    AuthService.UpdateProfile(account, fullName.Text, phone.Text, email.Text, address.Text);
                    MessageBox.Show(dialog, "Thông tin cá nhân đã được cập nhật.", "Thành công",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    dialog.DialogResult = DialogResult.OK;
                    dialog.Close();
                }
                catch (Exception ex) { FormsUi.Error(ex); }
            });
            dialog.AcceptButton = save;
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void ChangePassword()
    {
        using var dialog = new Form();
        var ui = FormsUi.EditorLayout(dialog, "Thay đổi mật khẩu cá nhân", 3);
        var current = FormsUi.Field(); current.UseSystemPasswordChar = true;
        var updated = FormsUi.Field(); updated.UseSystemPasswordChar = true;
        var confirmation = FormsUi.Field(); confirmation.UseSystemPasswordChar = true;
        FormsUi.AddField(ui, 1, "Mật khẩu hiện tại *", current);
        FormsUi.AddField(ui, 2, "Mật khẩu mới *", updated);
        FormsUi.AddField(ui, 3, "Xác nhận mật khẩu *", confirmation);
        var save = FormsUi.SaveButton(ui, 4, () =>
        {
            try
            {
                AuthService.ChangePassword(account, current.Text, updated.Text, confirmation.Text);
                MessageBox.Show(dialog, "Mật khẩu đã được cập nhật.", "Thành công",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            }
            catch (Exception ex) { FormsUi.Error(ex); }
        });
        dialog.AcceptButton = save;
        dialog.ShowDialog(FindForm());
    }
    private void OpenDetails()
    {
        if (grid.CurrentRow?.DataBoundItem is not DataRowView selected)
        {
            MessageBox.Show("Chọn một tài khoản trước.");
            return;
        }

        try
        {
            int id = Convert.ToInt32(selected["MaTK"]);
            var data = Db.Table(@"SELECT t.MaTK,t.TenTK,t.VaiTro,t.TT,t.NgayTao,
                    n.MaNV,n.HoTen,n.SDT,n.Email,n.DiaChi
                FROM TaiKhoan t JOIN NhanVien n ON n.MaNV=t.MaNV
                WHERE t.MaTK=@id", Db.P("@id", id));
            if (data.Rows.Count == 0) throw new InvalidOperationException("Tài khoản không còn tồn tại.");
            var row = data.Rows[0];

            using var dialog = new Form
            {
                Text = "Chi tiết tài khoản",
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(700, 650),
                MinimumSize = new Size(620, 560),
                BackColor = Theme.Background,
                AutoScroll = true
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(22),
                ColumnCount = 2,
                RowCount = 12
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            dialog.Controls.Add(layout);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.Controls.Add(FormsUi.Title("Chi tiết tài khoản"), 0, 0);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 0)!, 2);

            int nextRow = 1;
            AddValue("Mã tài khoản", Convert.ToString(row["MaTK"]) ?? "");
            AddValue("Tên đăng nhập", Convert.ToString(row["TenTK"]) ?? "");
            AddValue("Vai trò", Convert.ToString(row["VaiTro"]) ?? "");
            AddValue("Trạng thái", Convert.ToString(row["TT"]) ?? "");
            AddValue("Ngày tạo", Convert.ToDateTime(row["NgayTao"]).ToString("dd/MM/yyyy HH:mm"));
            AddValue("Mã nhân viên", Convert.ToString(row["MaNV"]) ?? "");
            AddValue("Họ tên", Convert.ToString(row["HoTen"]) ?? "");
            AddValue("Số điện thoại", DisplayValue("SDT"));
            AddValue("Email", DisplayValue("Email"));
            AddValue("Địa chỉ", DisplayValue("DiaChi"), true);

            var close = Theme.Button("Đóng");
            close.Click += (_, _) => dialog.Close();
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.Controls.Add(close, 1, nextRow);
            dialog.CancelButton = close;
            dialog.ShowDialog(FindForm());

            void AddValue(string label, string value, bool multiline = false)
            {
                int currentRow = nextRow++;
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, multiline ? 72 : 42));
                layout.Controls.Add(Theme.Label(label), 0, currentRow);
                layout.Controls.Add(new TextBox
                {
                    Text = value,
                    ReadOnly = true,
                    Multiline = multiline,
                    Dock = DockStyle.Fill,
                    ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 10),
                    BackColor = Color.White,
                    ForeColor = Theme.Text
                }, 1, currentRow);
            }

            string DisplayValue(string column) =>
                row[column] == DBNull.Value || string.IsNullOrWhiteSpace(Convert.ToString(row[column]))
                    ? "Chưa cập nhật"
                    : Convert.ToString(row[column])!;
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void Toggle()
    {
        if (grid.CurrentRow?.DataBoundItem is not DataRowView row)
        {
            MessageBox.Show("Chọn một tài khoản trước.");
            return;
        }
        int id = Convert.ToInt32(row["MaTK"]);
        if (id == account.Id) { MessageBox.Show("Không thể tự khóa tài khoản đang đăng nhập."); return; }
        try
        {
            if (account.Role != "Admin") throw new UnauthorizedAccessException("Chỉ Admin có quyền khóa hoặc mở khóa tài khoản.");
            string currentStatus = Convert.ToString(Db.Scalar("SELECT TT FROM TaiKhoan WHERE MaTK=@id", Db.P("@id", id))) ?? "";
            if (currentStatus is not ("Hoạt động" or "Đã khóa"))
                throw new InvalidOperationException("Tài khoản không tồn tại hoặc có trạng thái không hợp lệ.");

            string nextStatus = currentStatus == "Hoạt động" ? "Đã khóa" : "Hoạt động";
            string action = nextStatus == "Đã khóa" ? "khóa" : "mở khóa";
            using var dialog = new Form();
            var ui = FormsUi.EditorLayout(dialog, $"Xác nhận {action} tài khoản", 1);
            dialog.Size = new Size(590, 270);
            dialog.MinimumSize = new Size(520, 260);

            var reason = FormsUi.Field("", 255);
            reason.Multiline = true;
            reason.ScrollBars = ScrollBars.Vertical;
            FormsUi.AddField(ui, 1, "Lý do *", reason);
            ui.RowStyles[1].Height = 80;

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Margin = Padding.Empty
            };
            var confirm = Theme.Button($"Xác nhận {action}", true);
            confirm.Width = 170;
            var cancel = Theme.Button("Hủy");
            cancel.Width = 100;
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(confirm);
            buttons.Controls.Add(cancel);
            ui.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            ui.Controls.Add(buttons, 1, 2);
            dialog.AcceptButton = confirm;
            dialog.CancelButton = cancel;

            confirm.Click += (_, _) =>
            {
                string reasonText = reason.Text.Trim();
                if (reasonText.Length == 0)
                {
                    FormsUi.Error(new ArgumentException("Vui lòng nhập lý do khóa/mở khóa."));
                    reason.Focus();
                    return;
                }

                try
                {
                    if (account.Role != "Admin") throw new UnauthorizedAccessException("Chỉ Admin có quyền khóa hoặc mở khóa tài khoản.");
                    int updated = Db.Run(
                        "UPDATE TaiKhoan SET TT=@next WHERE MaTK=@id AND TT=@current",
                        Db.P("@next", nextStatus), Db.P("@id", id), Db.P("@current", currentStatus));
                    if (updated != 1)
                        throw new InvalidOperationException("Trạng thái tài khoản đã thay đổi. Hãy làm mới danh sách rồi thử lại.");

                    MessageBox.Show(dialog, $"Đã {action} tài khoản thành công.",
                        "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    dialog.DialogResult = DialogResult.OK;
                    dialog.Close();
                }
                catch (Exception ex) { FormsUi.Error(ex); }
            };

            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void CreateUser()
    {
        using var form = new Form(); var ui = FormsUi.EditorLayout(form, "Tạo tài khoản nhân viên", 8);
        var fullname = FormsUi.Field("", 100); var username = FormsUi.Field("", 60);
        var pw = FormsUi.Field(); pw.UseSystemPasswordChar = true;
        var role = FormsUi.Combo(); role.Items.AddRange(new[] { "Admin", "Nhân viên" }); role.SelectedIndex = 1;
        var phone = FormsUi.Field("", 15); var email = FormsUi.Field("", 120);
        var address = FormsUi.Field("", 255);
        var employeeCode = Theme.Label("Hệ thống tự tạo khi lưu");
        employeeCode.Dock = DockStyle.Fill;
        FormsUi.AddField(ui, 1, "Mã nhân viên", employeeCode);
        FormsUi.AddField(ui, 2, "Tên đăng nhập *", username);
        FormsUi.AddField(ui, 3, "Mật khẩu *", pw);
        FormsUi.AddField(ui, 4, "Họ tên *", fullname);
        FormsUi.AddField(ui, 5, "Số điện thoại", phone);
        FormsUi.AddField(ui, 6, "Email", email);
        FormsUi.AddField(ui, 7, "Vai trò", role);
        FormsUi.AddField(ui, 8, "Địa chỉ", address);
        var save = FormsUi.SaveButton(ui, 9, () =>
        {
            try
            {
                int employeeId = AuthService.CreateEmployeeAccount(
                 account, fullname.Text, username.Text, pw.Text, role.Text,
                phone.Text, email.Text, address.Text);
                MessageBox.Show(form, $"Tạo tài khoản thành công.\r\nMã nhân viên: {employeeId}",
                    "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
                form.DialogResult = DialogResult.OK; form.Close();
            }
            catch (Exception ex) { FormsUi.Error(ex); }
        });
        form.AcceptButton = save;
        if (form.ShowDialog(FindForm()) == DialogResult.OK)
        {
            find.Clear();
            Reload();
        }
    }
}
