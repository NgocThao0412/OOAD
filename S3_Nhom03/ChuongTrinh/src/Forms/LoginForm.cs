
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;

namespace OOAD.Bakery.Forms;

public sealed class LoginForm : Form
{
    private readonly TextBox user = Theme.TextInput();
    private readonly TextBox pass = Theme.TextInput();

    public LoginForm()
    {
        Text = "SILENCIO | Đăng nhập";
        Size = new Size(920, 550);
        MinimumSize = new Size(800, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;

        var main = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(40),
            BackColor = Theme.Background
        };

        main.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 46));

        main.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 54));

        Controls.Add(main);

        // =========================
        // BEN TRAI - THUONG HIEU
        // =========================
        var left = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Lavender
        };

        main.Controls.Add(left, 0, 0);

        var brandLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(15)
        };

        brandLayout.RowStyles.Add(
            new RowStyle(SizeType.Percent, 35));

        brandLayout.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 85));

        brandLayout.RowStyles.Add(
            new RowStyle(SizeType.Percent, 65));

        left.Controls.Add(brandLayout);

        var logo = new Label
        {
            Text = "✿",
            Dock = DockStyle.Fill,
            Font = new Font(
                "Segoe UI Symbol",
                48,
                FontStyle.Regular
            ),
            ForeColor = Theme.AccentDark,
            TextAlign = ContentAlignment.BottomCenter
        };

        brandLayout.Controls.Add(logo, 0, 0);

        var brand = new Label
        {
            Text = "SILENCIO",
            Dock = DockStyle.Fill,
            Font = new Font(
                "Segoe UI",
                29,
                FontStyle.Bold
            ),
            ForeColor = Theme.AccentDark,
            TextAlign = ContentAlignment.MiddleCenter
        };

        brandLayout.Controls.Add(brand, 0, 1);

        var slogan = new Label
        {
            Text = "HỆ THỐNG QUẢN LÝ\nBÁN BÁNH NGỌT",
            Dock = DockStyle.Fill,
            Font = new Font(
                "Segoe UI",
                15,
                FontStyle.Bold
            ),
            ForeColor = Theme.AccentDark,
            TextAlign = ContentAlignment.TopCenter,
            Padding = new Padding(0, 12, 0, 0)
        };

        brandLayout.Controls.Add(slogan, 0, 2);

        // =========================
        // BEN PHAI - DANG NHAP
        // =========================
        var right = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Paper,
            Padding = new Padding(35)
        };

        main.Controls.Add(right, 1, 0);

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            BackColor = Theme.Paper
        };

        form.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100));

        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 75));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        form.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));

        right.Controls.Add(form);

        // Tieu de dang nhap
        var title = new Label
        {
            Text = "Đăng nhập",
            Dock = DockStyle.Fill,
            Font = new Font(
                "Segoe UI",
                25,
                FontStyle.Bold
            ),
            ForeColor = Theme.AccentDark,
            TextAlign = ContentAlignment.MiddleLeft
        };

        form.Controls.Add(title, 0, 0);

        // Ten dang nhap
        var userLabel = Theme.Label(
            "Tên đăng nhập",
            10,
            true,
            Theme.Text
        );

        userLabel.Dock = DockStyle.Fill;
        userLabel.TextAlign = ContentAlignment.BottomLeft;
        form.Controls.Add(userLabel, 0, 1);

        user.Dock = DockStyle.Fill;
        user.Font = new Font("Segoe UI", 11);
        user.Margin = new Padding(0, 5, 0, 5);
        form.Controls.Add(user, 0, 2);

        // Mat khau
        var passLabel = Theme.Label(
            "Mật khẩu",
            10,
            true,
            Theme.Text
        );

        passLabel.Dock = DockStyle.Fill;
        passLabel.TextAlign = ContentAlignment.BottomLeft;
        form.Controls.Add(passLabel, 0, 3);

        pass.Dock = DockStyle.Fill;
        pass.Font = new Font("Segoe UI", 11);
        pass.Margin = new Padding(0, 5, 0, 5);
        pass.UseSystemPasswordChar = true;

        form.Controls.Add(pass, 0, 4);

        // Hien / an mat khau
        var showPassword = new CheckBox
        {
            Text = "Hiện mật khẩu",
            AutoSize = true,
            Font = new Font("Segoe UI", 9),
            ForeColor = Theme.Muted,
            Margin = new Padding(0, 10, 0, 0)
        };

        showPassword.CheckedChanged += (_, _) =>
        {
            pass.UseSystemPasswordChar = !showPassword.Checked;
        };

        form.Controls.Add(showPassword, 0, 5);

        // Nut dang nhap
        var loginButton = Theme.Button("Đăng nhập", true);

        loginButton.Dock = DockStyle.Fill;
        loginButton.Height = 44;
        loginButton.Font = new Font(
            "Segoe UI",
            11,
            FontStyle.Bold
        );
        loginButton.Margin = new Padding(0, 3, 0, 3);

        loginButton.Click += (_, _) => SignIn();

        form.Controls.Add(loginButton, 0, 6);

        AcceptButton = loginButton;
    }

    // =========================
    // XU LY DANG NHAP THAT
    // =========================
    private void SignIn()
    {
        if (string.IsNullOrWhiteSpace(user.Text) ||
            string.IsNullOrWhiteSpace(pass.Text))
        {
            MessageBox.Show(
                "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.",
                "Thông báo",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );

            return;
        }

        try
        {
            var account = AuthService.Login(
                user.Text.Trim(),
                pass.Text
            );

            if (account is null)
            {
                MessageBox.Show(
                    "Tên đăng nhập, mật khẩu hoặc trạng thái tài khoản không hợp lệ.",
                    "Đăng nhập thất bại",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );

                return;
            }

            Hide();

            using (var main = new MainForm(account))
            {
                main.ShowDialog(this);
            }

            Show();
            pass.Clear();
            pass.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Không thể đăng nhập: " + ex.Message,
                "Lỗi hệ thống",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error
            );
        }
    }
}
