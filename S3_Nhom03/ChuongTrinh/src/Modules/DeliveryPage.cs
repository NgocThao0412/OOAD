using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;

namespace OOAD.Bakery.Modules;

// Quan ly giao nhan: tao phieu, cap nhat van chuyen, chuyen trang thai va xem lich su.
// Su dung cac bang GiaoNhan, DonHang, NhanVien, TaiKhoan, LichSuGiaoNhan hien co.
public sealed class DeliveryPage : UserControl
{
    private readonly Account user;
    private readonly DataGridView grid = Theme.Grid();

    public DeliveryPage(Account account)
    {
        user = account;
        BackColor = Theme.Background;
        Dock = DockStyle.Fill;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 1,
            RowCount = 3
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        // Mot dong nut gon gang; khi cua so hep se co thanh cuon ngang.
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(FormsUi.Title("Quản lý giao nhận"), 0, 0);

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(0, 5, 0, 0)
        };
        // Khong de WinForms cat ngan chu: chieu rong nut duoc tinh theo noi dung.
        var create = ToolbarButton("+ Tạo giao nhận", 175, true);
        create.Click += (_, _) => Create();
        var edit = ToolbarButton("Sửa vận chuyển", 175);
        edit.Click += (_, _) => EditShipping();
        var status = ToolbarButton("Cập nhật trạng thái", 210);
        status.Click += (_, _) => UpdateStatus();
        var history = ToolbarButton("Xem lịch sử", 145);
        history.Click += (_, _) => ViewHistory();
        var reload = ToolbarButton("Tải lại", 105);
        reload.Click += (_, _) => Reload();
        bar.Controls.AddRange(new Control[] { create, edit, status, history, reload });

        layout.Controls.Add(bar, 0, 1);
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        layout.Controls.Add(grid, 0, 2);
        Controls.Add(layout);
        Reload();
    }

    // Dung kich thuoc van ban thuc te va them khoang dem de nut khong bi cat chu.
    private static Button ToolbarButton(string label, int minWidth, bool primary = false)
    {
        var button = Theme.Button(label, primary);
        var textSize = TextRenderer.MeasureText(label, button.Font, new Size(2000, 80),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowOnly;
        button.Padding = new Padding(14, 0, 14, 0);
        button.MinimumSize = new Size(Math.Max(minWidth, textSize.Width + 44), 42);
        button.Width = button.MinimumSize.Width;
        button.Height = 42;
        button.Margin = new Padding(0, 0, 10, 5);
        button.TextAlign = ContentAlignment.MiddleCenter;
        return button;
    }

    private DataRowView? Selected() => grid.CurrentRow?.DataBoundItem as DataRowView;

    private void RequireWritePermission()
    {
        if (user.Role is not ("Admin" or "Quản lý" or "Nhân viên"))
            throw new UnauthorizedAccessException("Tài khoản không có quyền cập nhật giao nhận.");
    }

    private void Reload()
    {
        try
        {
            grid.DataSource = Db.Table(@"
                SELECT g.MaGN, g.MaDH, g.NguoiNhan, g.SDTNhan, g.DiaChiNhan,
                       g.DonViVC, g.NguoiGiao, g.TienCOD, g.TTGiao, g.LyDoThatBai,
                       d.TTDon
                FROM GiaoNhan g
                JOIN DonHang d ON d.MaDH = g.MaDH
                ORDER BY g.MaGN DESC");
            if (grid.Columns.Contains("TienCOD"))
                grid.Columns["TienCOD"]!.DefaultCellStyle.Format = "N0";
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }

    // Danh sach nhan vien dang hoat dong. Co them tuy chon chua phan cong.
    // Bang GiaoNhan hien tai chi luu ten NguoiGiao, khong co MaNV giao hang.
    private static ComboBox StaffCombo(string? existingName = null)
    {
        var source = Db.Table(@"
            SELECT nv.MaNV, nv.HoTen
            FROM NhanVien nv
            JOIN TaiKhoan tk ON tk.MaNV = nv.MaNV
            WHERE tk.TT = N'Hoạt động'
            ORDER BY nv.HoTen");
        var options = new DataTable();
        options.Columns.Add("MaNV", typeof(int));
        options.Columns.Add("HoTen", typeof(string));
        options.Rows.Add(0, "-- Chưa phân công --");

        foreach (DataRow row in source.Rows)
            options.Rows.Add(Convert.ToInt32(row["MaNV"]), Convert.ToString(row["HoTen"]) ?? "");

        int selectedId = 0;
        if (!string.IsNullOrWhiteSpace(existingName))
        {
            var match = options.Rows.Cast<DataRow>().FirstOrDefault(r =>
                string.Equals(Convert.ToString(r["HoTen"]), existingName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                selectedId = -1;
                options.Rows.Add(-1, existingName.Trim());
            }
            else selectedId = Convert.ToInt32(match["MaNV"]);
        }

        var combo = FormsUi.Combo();
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.DisplayMember = "HoTen";
        combo.ValueMember = "MaNV";
        combo.DataSource = options;
        combo.SelectedValue = selectedId;
        return combo;
    }

    private static string? CourierName(ComboBox combo)
    {
        if (combo.SelectedItem is not DataRowView row) return null;
        return Convert.ToInt32(row["MaNV"]) == 0 ? null : Convert.ToString(row["HoTen"])?.Trim();
    }

    private static void ValidateShipping(string recipient, string phone, string address, string carrier)
    {
        if (string.IsNullOrWhiteSpace(recipient) || string.IsNullOrWhiteSpace(address) ||
            string.IsNullOrWhiteSpace(carrier))
            throw new ArgumentException("Cần nhập tên người nhận, địa chỉ giao và đơn vị vận chuyển.");
        if (recipient.Trim().Length > 100 || address.Trim().Length > 255 || carrier.Trim().Length > 100)
            throw new ArgumentException("Thông tin người nhận, địa chỉ hoặc đơn vị vận chuyển quá dài.");
        if (phone.Length > 0 && (phone.Length < 9 || phone.Length > 15 || phone.Any(c => !char.IsDigit(c))))
            throw new ArgumentException("Số điện thoại phải gồm 9 đến 15 chữ số, hoặc để trống.");
    }

    private void Create()
    {
        try
        {
            RequireWritePermission();
            var orders = Db.Table(@"
                SELECT d.MaDH, k.HoTen
                FROM DonHang d
                JOIN KhachHang k ON k.MaKH = d.MaKH
                WHERE d.TTDon = N'Đã xử lý'
                  AND NOT EXISTS (SELECT 1 FROM GiaoNhan g WHERE g.MaDH = d.MaDH)
                ORDER BY d.MaDH DESC");
            if (orders.Rows.Count == 0)
            {
                MessageBox.Show("Không có đơn hàng đã xử lý nào đang chờ tạo giao nhận.", "Thông báo");
                return;
            }

            using var modal = new Form();
            var ui = FormsUi.EditorLayout(modal, "Thêm giao nhận", 6);
            var order = FormsUi.Combo();
            order.DisplayMember = "MaDH";
            order.ValueMember = "MaDH";
            order.DataSource = orders;
            var recipient = FormsUi.Field("", 100);
            var phone = FormsUi.Field("", 15);
            var address = FormsUi.Field("", 255);
            var carrier = FormsUi.Field("", 100);
            var courier = StaffCombo();
            FormsUi.AddField(ui, 1, "Mã đơn hàng", order);
            FormsUi.AddField(ui, 2, "Tên người nhận *", recipient);
            FormsUi.AddField(ui, 3, "SĐT nhận", phone);
            FormsUi.AddField(ui, 4, "Địa chỉ giao *", address);
            FormsUi.AddField(ui, 5, "Đơn vị vận chuyển *", carrier);
            FormsUi.AddField(ui, 6, "Phân công người giao", courier);
            FormsUi.SaveButton(ui, 7, () =>
            {
                try
                {
                    if (order.SelectedValue is null)
                        throw new ArgumentException("Cần chọn đơn hàng hợp lệ.");
                    ValidateShipping(recipient.Text, phone.Text.Trim(), address.Text, carrier.Text);
                    int orderId = Convert.ToInt32(order.SelectedValue);
                    string? assigned = CourierName(courier);

                    Db.Transaction<object?>((conn, tx) =>
                    {
                        int eligible = Convert.ToInt32(Db.CommandScalar(conn, tx, @"
                            SELECT COUNT(*) FROM DonHang WITH (UPDLOCK, HOLDLOCK)
                            WHERE MaDH = @id AND TTDon = N'Đã xử lý'", Db.P("@id", orderId)));
                        if (eligible != 1) throw new InvalidOperationException("Đơn hàng chưa được xử lý hoặc không còn đủ điều kiện giao.");

                        int already = Convert.ToInt32(Db.CommandScalar(conn, tx,
                            "SELECT COUNT(*) FROM GiaoNhan WHERE MaDH=@id", Db.P("@id", orderId)));
                        if (already > 0) throw new InvalidOperationException("Đơn hàng đã có phiếu giao nhận.");

                        int deliveryId = Convert.ToInt32(Db.CommandScalar(conn, tx, @"
                            INSERT INTO GiaoNhan (MaDH, NguoiNhan, SDTNhan, DiaChiNhan, DonViVC, NguoiGiao)
                            OUTPUT INSERTED.MaGN
                            VALUES (@dh, @name, @phone, @address, @carrier, @courier)",
                            Db.P("@dh", orderId), Db.P("@name", recipient.Text.Trim()),
                            Db.P("@phone", phone.Text.Trim()), Db.P("@address", address.Text.Trim()),
                            Db.P("@carrier", carrier.Text.Trim()), Db.P("@courier", assigned)));
                        Db.CommandRun(conn, tx, @"
                            INSERT INTO LichSuGiaoNhan (MaGN, TTTruoc, TTSau, MaNV, GhiChu)
                            VALUES (@id, NULL, N'Chờ giao', @staff, N'Tạo giao nhận')",
                            Db.P("@id", deliveryId), Db.P("@staff", user.EmployeeId));
                        return null;
                    });
                    modal.DialogResult = DialogResult.OK;
                    modal.Close();
                }
                catch (Exception ex) { FormsUi.Error(ex); }
            });
            if (modal.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }

    private void EditShipping()
    {
        var selected = Selected();
        if (selected is null) { MessageBox.Show("Hãy chọn phiếu giao nhận cần chỉnh sửa."); return; }

        try
        {
            RequireWritePermission();
            int deliveryId = Convert.ToInt32(selected["MaGN"]);
            string status = Convert.ToString(selected["TTGiao"]) ?? "";
            if (status is "Giao thành công" or "Giao thất bại")
            {
                MessageBox.Show("Phiếu giao nhận đã kết thúc, không thể sửa thông tin vận chuyển.");
                return;
            }
            using var modal = new Form();
            var ui = FormsUi.EditorLayout(modal, "Sửa thông tin vận chuyển", 5);
            var recipient = FormsUi.Field(Convert.ToString(selected["NguoiNhan"]) ?? "", 100);
            var phone = FormsUi.Field(Convert.ToString(selected["SDTNhan"]) ?? "", 15);
            var address = FormsUi.Field(Convert.ToString(selected["DiaChiNhan"]) ?? "", 255);
            var carrier = FormsUi.Field(Convert.ToString(selected["DonViVC"]) ?? "", 100);
            var courier = StaffCombo(Convert.ToString(selected["NguoiGiao"]));
            FormsUi.AddField(ui, 1, "Tên người nhận *", recipient);
            FormsUi.AddField(ui, 2, "SĐT nhận", phone);
            FormsUi.AddField(ui, 3, "Địa chỉ giao *", address);
            FormsUi.AddField(ui, 4, "Đơn vị vận chuyển *", carrier);
            FormsUi.AddField(ui, 5, "Phân công người giao", courier);
            FormsUi.SaveButton(ui, 6, () =>
            {
                try
                {
                    ValidateShipping(recipient.Text, phone.Text.Trim(), address.Text, carrier.Text);
                    string? assigned = CourierName(courier);
                    Db.Transaction<object?>((conn, tx) =>
                    {
                        string oldStatus = Convert.ToString(Db.CommandScalar(conn, tx,
                            "SELECT TTGiao FROM GiaoNhan WITH (UPDLOCK, HOLDLOCK) WHERE MaGN=@id",
                            Db.P("@id", deliveryId))) ??
                            throw new InvalidOperationException("Phiếu giao nhận không tồn tại.");
                        if (oldStatus is "Giao thành công" or "Giao thất bại")
                            throw new InvalidOperationException("Phiếu giao nhận đã kết thúc, không thể sửa.");
                        if (oldStatus == "Đang giao" && string.IsNullOrWhiteSpace(assigned))
                            throw new InvalidOperationException("Phiếu đang giao phải có người giao hàng.");
                        int cancelledOrder = Convert.ToInt32(Db.CommandScalar(conn, tx, @"
                            SELECT COUNT(*) FROM DonHang WHERE TTDon NOT IN (N'Đã xử lý', N'Đang giao', N'Đã phân công vận chuyển')
                              AND MaDH=(SELECT MaDH FROM GiaoNhan WHERE MaGN=@id)", Db.P("@id", deliveryId)));
                        if (cancelledOrder != 0)
                            throw new InvalidOperationException("Đơn hàng không ở trạng thái Đã xử lý, không thể sửa vận chuyển.");

                        Db.CommandRun(conn, tx, @"
                            UPDATE GiaoNhan SET NguoiNhan=@name, SDTNhan=@phone, DiaChiNhan=@address,
                                DonViVC=@carrier, NguoiGiao=@courier WHERE MaGN=@id",
                            Db.P("@name", recipient.Text.Trim()), Db.P("@phone", phone.Text.Trim()),
                            Db.P("@address", address.Text.Trim()), Db.P("@carrier", carrier.Text.Trim()),
                            Db.P("@courier", assigned), Db.P("@id", deliveryId));
                        Db.CommandRun(conn, tx, @"
                            INSERT INTO LichSuGiaoNhan (MaGN, TTTruoc, TTSau, MaNV, GhiChu)
                            VALUES (@id, @state, @state, @staff, N'Cập nhật thông tin vận chuyển')",
                            Db.P("@id", deliveryId), Db.P("@state", oldStatus),
                            Db.P("@staff", user.EmployeeId));
                        return null;
                    });
                    modal.DialogResult = DialogResult.OK;
                    modal.Close();
                }
                catch (Exception ex) { FormsUi.Error(ex); }
            });
            if (modal.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }

    private void UpdateStatus()
    {
        var selected = Selected();
        if (selected is null) { MessageBox.Show("Hãy chọn phiếu giao nhận cần cập nhật."); return; }
        try
        {
            RequireWritePermission();
            int deliveryId = Convert.ToInt32(selected["MaGN"]);
            string current = Convert.ToString(selected["TTGiao"]) ?? "";
            if (current is "Giao thành công" or "Giao thất bại")
            {
                MessageBox.Show("Trạng thái kết thúc không được thay đổi.");
                return;
            }
            var assigned = Convert.ToString(selected["NguoiGiao"]);
            if (string.IsNullOrWhiteSpace(assigned))
            {
                MessageBox.Show("Cần phân công người giao trong mục 'Sửa vận chuyển' trước.");
                return;
            }

            using var modal = new Form();
            var ui = FormsUi.EditorLayout(modal, "Cập nhật trạng thái giao nhận", 3);
            var next = FormsUi.Combo();
            if (current == "Chờ giao") next.Items.Add("Đang giao");
            else if (current == "Đang giao") next.Items.AddRange(new[] { "Giao thành công", "Giao thất bại" });
            else throw new InvalidOperationException("Trạng thái hiện tại không được hỗ trợ: " + current);
            next.SelectedIndex = 0;
            object? expectedCodValue = Db.Scalar(@"
                SELECT CASE WHEN d.PTTT=N'COD' AND d.TTThanhToan=N'Chưa thanh toán'
                            THEN d.TongTien ELSE 0 END
                FROM DonHang d JOIN GiaoNhan g ON d.MaDH=g.MaDH WHERE g.MaGN=@id",
                Db.P("@id", deliveryId));
            var cod = FormsUi.Field(Convert.ToDecimal(expectedCodValue ?? 0m).ToString("0.##"));
            var reason = FormsUi.Field("", 255);
            FormsUi.AddField(ui, 1, "Trạng thái mới *", next);
            FormsUi.AddField(ui, 2, "COD thực thu (nếu thành công)", cod);
            FormsUi.AddField(ui, 3, "Lý do giao thất bại", reason);

            void ToggleFields()
            {
                cod.Enabled = next.Text == "Giao thành công";
                reason.Enabled = next.Text == "Giao thất bại";
            }
            next.SelectedIndexChanged += (_, _) => ToggleFields();
            ToggleFields();
            FormsUi.SaveButton(ui, 4, () =>
            {
                try
                {
                    string newStatus = next.Text;
                    decimal collected = 0;
                    if (newStatus == "Giao thành công" &&
                        (!decimal.TryParse(cod.Text, out collected) || collected < 0))
                        throw new ArgumentException("Số tiền COD thực thu phải là số không âm.");
                    string failReason = reason.Text.Trim();
                    if (newStatus == "Giao thất bại" && string.IsNullOrWhiteSpace(failReason))
                        throw new ArgumentException("Cần nhập lý do giao thất bại.");

                    Db.Transaction<object?>((conn, tx) =>
                    {
                        string previous = Convert.ToString(Db.CommandScalar(conn, tx,
                            "SELECT TTGiao FROM GiaoNhan WITH (UPDLOCK, HOLDLOCK) WHERE MaGN=@id",
                            Db.P("@id", deliveryId))) ??
                            throw new InvalidOperationException("Phiếu giao nhận không còn tồn tại.");
                        bool valid = (previous == "Chờ giao" && newStatus == "Đang giao") ||
                                     (previous == "Đang giao" && (newStatus == "Giao thành công" || newStatus == "Giao thất bại"));
                        if (!valid) throw new InvalidOperationException($"Không được chuyển từ '{previous}' sang '{newStatus}'.");

                        string? storedCourier = Convert.ToString(Db.CommandScalar(conn, tx,
                            "SELECT NguoiGiao FROM GiaoNhan WHERE MaGN=@id", Db.P("@id", deliveryId)));
                        if (string.IsNullOrWhiteSpace(storedCourier))
                            throw new InvalidOperationException("Phiếu giao nhận chưa được phân công người giao.");
                        int cancelled = Convert.ToInt32(Db.CommandScalar(conn, tx, @"
                            SELECT COUNT(*) FROM DonHang WHERE TTDon NOT IN (N'Đã xử lý', N'Đang giao', N'Đã phân công vận chuyển')
                              AND MaDH=(SELECT MaDH FROM GiaoNhan WHERE MaGN=@id)", Db.P("@id", deliveryId)));
                        if (cancelled > 0) throw new InvalidOperationException("Đơn hàng không ở trạng thái Đã xử lý, không thể cập nhật giao nhận.");
                        if (newStatus == "Giao thành công")
                        {
                            decimal expectedCod = Convert.ToDecimal(Db.CommandScalar(conn, tx, @"
                                SELECT CASE WHEN d.PTTT=N'COD' AND d.TTThanhToan=N'Chưa thanh toán'
                                            THEN d.TongTien ELSE 0 END
                                FROM DonHang d JOIN GiaoNhan g ON d.MaDH=g.MaDH WHERE g.MaGN=@id",
                                Db.P("@id", deliveryId)) ?? 0m);
                            if (collected != expectedCod)
                                throw new ArgumentException($"COD thực thu phải bằng {expectedCod:N0} đồng theo đơn hàng.");
                        }

                        Db.CommandRun(conn, tx, @"
                            UPDATE GiaoNhan
                            SET TTGiao=@new, TienCOD=@cod, LyDoThatBai=@reason
                            WHERE MaGN=@id",
                            Db.P("@new", newStatus), Db.P("@cod", collected),
                            Db.P("@reason", newStatus == "Giao thất bại" ? failReason : null),
                            Db.P("@id", deliveryId));

                        // UC7.2: status of DonHang follows each shipping milestone.
                        // Keep the delivery history in LichSuGiaoNhan (below) in this transaction.
                        int changedOrder = Db.CommandRun(conn, tx, @"
                            UPDATE dbo.DonHang SET
                                TTDon=@orderStatus,
                                NgayGiao=CASE WHEN @newStatus=N'Giao thành công'
                                             THEN SYSDATETIME() ELSE NgayGiao END,
                                TTThanhToan=CASE WHEN @newStatus=N'Giao thành công'
                                                      AND PTTT=N'COD'
                                                      AND TTThanhToan=N'Chưa thanh toán'
                                                      AND TongTien=@cod THEN N'Đã thanh toán'
                                                 ELSE TTThanhToan END
                            WHERE MaDH=(SELECT MaDH FROM dbo.GiaoNhan WHERE MaGN=@id)
                              AND TTDon IN (N'Đã xử lý', N'Đang giao', N'Đã phân công vận chuyển')",
                            Db.P("@orderStatus", newStatus), Db.P("@newStatus", newStatus),
                            Db.P("@id", deliveryId), Db.P("@cod", collected));
                        if (changedOrder != 1)
                            throw new InvalidOperationException("Đơn hàng không còn đủ điều kiện cập nhật giao nhận.");

                        string note = newStatus == "Giao thành công"
                            ? $"Giao thành công; COD thực thu: {collected:N0} đ"
                            : newStatus == "Giao thất bại"
                                ? "Lý do thất bại: " + failReason
                                : "Bắt đầu giao hàng";
                        Db.CommandRun(conn, tx, @"
                            INSERT INTO LichSuGiaoNhan (MaGN, TTTruoc, TTSau, MaNV, GhiChu)
                            VALUES (@id, @before, @after, @staff, @note)",
                            Db.P("@id", deliveryId), Db.P("@before", previous),
                            Db.P("@after", newStatus), Db.P("@staff", user.EmployeeId),
                            Db.P("@note", note.Length > 255 ? note[..255] : note));
                        return null;
                    });
                    modal.DialogResult = DialogResult.OK;
                    modal.Close();
                }
                catch (Exception ex) { FormsUi.Error(ex); }
            });
            if (modal.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }

    // Neu chua chon phieu: xem toan bo lich su.
    // Neu da chon phieu: mac dinh xem lich su phieu do, co the bo loc de xem tat ca.
    private void ViewHistory()
    {
        try
        {
            var selected = Selected();
            int? selectedDeliveryId = selected is null ? null : Convert.ToInt32(selected["MaGN"]);
            int? selectedOrderId = selected is null ? null : Convert.ToInt32(selected["MaDH"]);

            using var modal = new Form
            {
                Text = "Lịch sử giao nhận",
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(1020, 600),
                MinimumSize = new Size(760, 450),
                BackColor = Theme.Background
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 1,
                RowCount = 4
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.Controls.Add(FormsUi.Title("Lịch sử giao nhận"), 0, 0);

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            var onlySelected = new CheckBox
            {
                Text = selectedOrderId.HasValue
                    ? $"Chỉ xem đơn #{selectedOrderId.Value} (phiếu #{selectedDeliveryId.Value})"
                    : "Chỉ xem phiếu đang chọn",
                Checked = selectedDeliveryId.HasValue,
                Enabled = selectedDeliveryId.HasValue,
                AutoSize = true,
                Padding = new Padding(4, 8, 8, 0)
            };
            var showAll = ToolbarButton("Xem tất cả", 135);
            var refresh = ToolbarButton("Tải lại", 105);
            toolbar.Controls.Add(onlySelected);
            toolbar.Controls.Add(showAll);
            toolbar.Controls.Add(refresh);
            layout.Controls.Add(toolbar, 0, 1);

            var historyGrid = Theme.Grid();
            historyGrid.Dock = DockStyle.Fill;
            historyGrid.ReadOnly = true;
            historyGrid.MultiSelect = false;
            historyGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            layout.Controls.Add(historyGrid, 0, 2);

            var statusLabel = Theme.Label("", 10, false, Theme.Muted);
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(statusLabel, 0, 3);
            modal.Controls.Add(layout);

            void LoadHistory()
            {
                try
                {
                    int? filterId = onlySelected.Checked ? selectedDeliveryId : null;
                    var records = Db.Table(@"
                        SELECT g.MaDH AS [Mã đơn hàng],
                               g.MaGN AS [Mã giao nhận],
                               ls.ThoiGian AS [Thời gian],
                               ls.TTTruoc AS [Trạng thái trước],
                               ls.TTSau AS [Trạng thái sau],
                               nv.HoTen AS [Người thực hiện],
                               ls.GhiChu AS [Ghi chú]
                        FROM LichSuGiaoNhan ls
                        JOIN GiaoNhan g ON g.MaGN = ls.MaGN
                        JOIN NhanVien nv ON nv.MaNV = ls.MaNV
                        WHERE (@id IS NULL OR g.MaGN = @id)
                        ORDER BY ls.ThoiGian DESC, ls.MaLS DESC",
                        Db.P("@id", filterId));
                    historyGrid.DataSource = records;
                    if (historyGrid.Columns.Contains("Thời gian"))
                        historyGrid.Columns["Thời gian"]!.DefaultCellStyle.Format = "dd/MM/yyyy HH:mm:ss";

                    statusLabel.Text = records.Rows.Count == 0
                        ? "Chưa có lịch sử giao nhận. Hãy tạo giao nhận và cập nhật trạng thái để phát sinh lịch sử."
                        : $"Đang hiển thị {records.Rows.Count} bản ghi lịch sử giao nhận.";
                }
                catch (Exception ex)
                {
                    FormsUi.Error(ex);
                    statusLabel.Text = "Không thể tải lịch sử giao nhận.";
                }
            }

            onlySelected.CheckedChanged += (_, _) => LoadHistory();
            showAll.Click += (_, _) =>
            {
                if (onlySelected.Checked) onlySelected.Checked = false;
                else LoadHistory();
            };
            refresh.Click += (_, _) => LoadHistory();
            LoadHistory();
            modal.ShowDialog(FindForm());
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }

}
