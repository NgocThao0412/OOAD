using System.Data;
using System.Globalization;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;
namespace OOAD.Bakery.Modules;

public sealed class CatalogPage : UserControl
{
    private readonly Account account;
    private readonly bool products;
    private readonly TextBox filter = Theme.TextInput(270);
    private readonly TextBox priceFilter = Theme.TextInput(190);
    private readonly DataGridView grid = Theme.Grid();
    private readonly Button create = Theme.Button("+ Thêm", true), edit = Theme.Button("Sửa"),
        details = Theme.Button("Xem chi tiết"), delete = Theme.Button("Xóa / Ẩn");
    public CatalogPage(Account a, bool isProducts)
    {
        account = a; products = isProducts; Dock = DockStyle.Fill; BackColor = Theme.Background;
        if (products) delete.Text = "Xóa / Ẩn";
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, Padding = new Padding(14), ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        layout.Controls.Add(FormsUi.Title(products ? "Quản lý sản phẩm bánh" : "Quản lý danh mục sản phẩm"), 0, 0);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
        filter.PlaceholderText = products ? "Tên, danh mục hoặc mã SP..." : "Tìm tên danh mục...";
        toolbar.Controls.Add(filter);
        if (products)
        {
            priceFilter.PlaceholderText = "Giá (20000 hoặc 20000-50000)";
            priceFilter.AccessibleDescription = "Nhập giá chính xác hoặc khoảng giá, ví dụ 20000-50000.";
            toolbar.Controls.Add(priceFilter);
        }
        var search = Theme.Button("Tìm kiếm");
        search.Click += (_, _) => Reload(notifyWhenNoProductsFound: true);
        toolbar.Controls.Add(search);
        var refresh = Theme.Button("Làm mới"); refresh.Click += (_, _) => { filter.Clear(); priceFilter.Clear(); Reload(); }; toolbar.Controls.Add(refresh);
        toolbar.Controls.Add(create); toolbar.Controls.Add(edit);
        if (products) toolbar.Controls.Add(details);
        toolbar.Controls.Add(delete);
        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(grid, 0, 2);
        bool canWrite = AuthService.CanManageCatalog(account);
        create.Enabled = edit.Enabled = delete.Enabled = details.Enabled = canWrite;
        create.Click += (_, _) => OpenEditor(null);
        edit.Click += (_, _) => { if (Selected() is DataRowView row) OpenEditor(row); };
        details.Click += (_, _) => OpenDetails();
        delete.Click += (_, _) => Delete();
        filter.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reload(notifyWhenNoProductsFound: true); } };
        priceFilter.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reload(notifyWhenNoProductsFound: true); } };
        grid.CellDoubleClick += (_, _) => { if (canWrite && Selected() is DataRowView row) OpenEditor(row); };
        Reload();
    }
    private DataRowView? Selected() => grid.CurrentRow?.DataBoundItem as DataRowView;
    private void Reload(bool notifyWhenNoProductsFound = false)
    {
        try
        {
            DataTable results;
            if (products)
            {
                var (minPrice, maxPrice) = ParsePriceFilter();
                results = CatalogService.Products(filter.Text, minPrice, maxPrice);
            }
            else
            {
                results = CatalogService.Categories(filter.Text);

                if (notifyWhenNoProductsFound && results.Rows.Count == 0)
                {
                    MessageBox.Show(
                        "Không tìm thấy danh mục phù hợp.",
                        "Kết quả tìm kiếm",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                }
            }
            grid.DataSource = results;
            if (products)
            {
                foreach (var hidden in new[] { "Mã DM", "Thành phần", "Mô tả", "Hình ảnh" })
                    if (grid.Columns.Contains(hidden)) grid.Columns[hidden]!.Visible = false;
                if (grid.Columns.Contains("Giá bán")) grid.Columns["Giá bán"]!.DefaultCellStyle.Format = "N0";
                if (notifyWhenNoProductsFound && results.Rows.Count == 0)
                {
                    MessageBox.Show("Không tìm thấy sản phẩm phù hợp với điều kiện tìm kiếm.", "Kết quả tìm kiếm",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    filter.Clear();
                    priceFilter.Clear();
                    Reload();
                }
            }
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private (decimal? Minimum, decimal? Maximum) ParsePriceFilter()
    {
        string value = priceFilter.Text.Trim();
        if (value.Length == 0) return (null, null);

        string[] parts = value.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length == 1 && decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.CurrentCulture, out decimal exactPrice)
            && exactPrice >= 0)
            return (exactPrice, exactPrice);

        if (parts.Length == 2
            && decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.CurrentCulture, out decimal minimum)
            && decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.CurrentCulture, out decimal maximum)
            && minimum >= 0 && maximum >= minimum)
            return (minimum, maximum);

        throw new ArgumentException("Nhập giá chính xác hoặc khoảng giá hợp lệ, ví dụ 20000-50000.");
    }
    private void OpenEditor(DataRowView? row)
    {
        try
        {
            using Form modal = products ? new ProductEditor(account, row) : new CategoryEditor(account, row);
            if (modal.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void OpenDetails()
    {
        var row = Selected();
        if (row is null) { MessageBox.Show("Chọn một sản phẩm trước."); return; }
        try
        {
            using var dialog = new ProductDetailsForm(CatalogService.GetProductDetails(account, Convert.ToInt32(row["Mã SP"])));
            dialog.ShowDialog(FindForm());
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
    private void Delete()
    {
        var row = Selected(); if (row is null) { MessageBox.Show("Chọn một dòng trước."); return; }
        string confirmation = products
            ? $"Xác nhận xóa hoặc ẩn sản phẩm \"{row["Tên sản phẩm"]}\"?"
            : "Xác nhận xóa/ẩn mục đang chọn?";
        if (MessageBox.Show(confirmation, "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            int id = Convert.ToInt32(row[products ? "Mã SP" : "Mã DM"]);
            string text = products ? CatalogService.DeleteProduct(account, id) : CatalogService.DeleteCategory(account, id);
            MessageBox.Show(text, "Kết quả"); Reload();
        }
        catch (Exception ex) { FormsUi.Error(ex); }
    }
}
public sealed class ProductDetailsForm : Form
{
    public ProductDetailsForm(CatalogService.ProductInfo product)
    {
        Text = "Chi tiết sản phẩm";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 800);
        MinimumSize = new Size(680, 600);
        AutoScaleMode = AutoScaleMode.Font;
        AutoScroll = true;
        BackColor = Theme.Background;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(22),
            ColumnCount = 2,
            RowCount = 14,
            AutoScroll = true
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(FormsUi.Title("Chi tiết sản phẩm"), 0, 0);
        layout.SetColumnSpan(layout.GetControlFromPosition(0, 0)!, 2);
        int nextRow = 1;
        AddValue("Mã sản phẩm", product.Id.ToString());
        AddValue("Tên sản phẩm", product.Name);
        AddValue("Danh mục", product.Category);
        AddValue("Hình ảnh", product.Image);
        AddValue("Thành phần", product.Ingredients, true);
        AddValue("Mô tả", product.Description, true);
        AddValue("Trọng lượng (g)", product.Weight?.ToString("N2") ?? "Chưa cập nhật");
        AddValue("Giá bán", product.Price.ToString("N0"));
        AddValue("HSD (ngày)", product.ShelfLife?.ToString() ?? "Chưa cập nhật");
        AddValue("Ngưỡng tồn", product.LowStock.ToString());
        AddValue("Tồn hiện tại", product.CurrentStock.ToString());
        AddValue("Trạng thái", product.Status);

        var close = Theme.Button("Đóng");
        close.AutoSize = true;
        close.MinimumSize = new Size(120, 42);
        close.Anchor = AnchorStyles.Right;
        close.Click += (_, _) => Close();

        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(close, 1, 13);
        CancelButton = close;

        void AddValue(string label, string value, bool multiline = false)
        {
            int row = nextRow++;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var name = Theme.Label(label, 10, true);
            name.AutoSize = true;
            name.Anchor = AnchorStyles.Left;
            name.Margin = new Padding(0, 10, 20, 10);

            var field = Theme.Label(
                string.IsNullOrWhiteSpace(value) ? "Chưa cập nhật" : value);

            field.AutoSize = true;
            field.MaximumSize = new Size(400, 0);
            field.Anchor = AnchorStyles.Left;
            field.Margin = new Padding(0, 10, 0, 10);

            layout.Controls.Add(name, 0, row);
            layout.Controls.Add(field, 1, row);
        }
    }
}
public sealed class CategoryEditor : Form
{
    public CategoryEditor(Account account, DataRowView? row)
    {
        int? id = row is null ? null : Convert.ToInt32(row["Mã DM"]);
        var ui = FormsUi.EditorLayout(this, id is null ? "Thêm danh mục" : "Sửa danh mục", 3);
        var name = FormsUi.Field(row is null ? "" : Convert.ToString(row["Tên danh mục"]) ?? "", 100);
        var desc = FormsUi.Field(row is null ? "" : Convert.ToString(row["Mô tả"]) ?? "", 255);
        var status = FormsUi.Combo(); status.Items.AddRange(new[] { "Đang dùng", "Ngừng dùng" });
        status.SelectedItem = row is null ? "Đang dùng" : Convert.ToString(row["Trạng thái"]);
        FormsUi.AddField(ui, 1, "Tên danh mục *", name);
        FormsUi.AddField(ui, 2, "Mô tả", desc);
        FormsUi.AddField(ui, 3, "Trạng thái", status);
        var b = FormsUi.SaveButton(ui, 4, () =>
        {
            try { CatalogService.SaveCategory(account, id, name.Text, desc.Text, status.Text); DialogResult = DialogResult.OK; Close(); }
            catch (Exception ex) { FormsUi.Error(ex); }
        });
        AcceptButton = b;
    }
}
public sealed class ProductEditor : Form
{
    public ProductEditor(Account account, DataRowView? row)
    {
        int? id = row is null ? null : Convert.ToInt32(row["Mã SP"]);
        var categories = CatalogService.CategoryOptions(id is null ? null : Convert.ToInt32(row!["Mã DM"]));
        if (categories.Rows.Count == 0) throw new InvalidOperationException("Hãy tạo danh mục đang dùng trước khi thêm sản phẩm.");
        var ui = FormsUi.EditorLayout(this, id is null ? "Thêm sản phẩm" : "Sửa sản phẩm", 10);
        AutoScaleMode = AutoScaleMode.Font;
        AutoScroll = true;
        MinimumSize = Size.Empty;

        ui.Dock = DockStyle.Top;
        ui.AutoSize = true;
        ui.AutoSizeMode = AutoSizeMode.GrowAndShrink;

        ui.ColumnStyles.Clear();
        ui.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ui.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var name = FormsUi.Field(Val("Tên sản phẩm"), 150);
        var cat = FormsUi.Combo(); cat.DataSource = categories; cat.DisplayMember = "TenDM"; cat.ValueMember = "MaDM";
        if (id is not null) cat.SelectedValue = Convert.ToInt32(row!["Mã DM"]);
        var image = FormsUi.Field(Val("Hình ảnh"), 255);
        string? selectedImageFile = null;
        image.TextChanged += (_, _) => selectedImageFile = null;
        var imageField = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        imageField.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        imageField.ColumnStyles.Add(
            new ColumnStyle(SizeType.AutoSize));
        imageField.Controls.Add(image, 0, 0);
        var selectImage = Theme.Button("Chọn ảnh");
        imageField.AutoSize = true;
        selectImage.AutoSize = true;
        selectImage.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        selectImage.MinimumSize = new Size(130, 40);
        selectImage.Dock = DockStyle.None;
        selectImage.Padding = new Padding(12, 4, 12, 4);
        selectImage.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Chọn ảnh sản phẩm",
                Filter = "Tệp hình ảnh (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                image.Text = Path.GetFileName(dialog.FileName);
                selectedImageFile = dialog.FileName;
            }
        };
        imageField.Controls.Add(selectImage, 1, 0);
        var ing = FormsUi.Field(Val("Thành phần"), 3000);
        var desc = FormsUi.Field(Val("Mô tả"), 3000);
        var weight = FormsUi.Field(Val("Trọng lượng (g)"));
        var price = FormsUi.Field(Val("Giá bán"));
        var hsd = FormsUi.Field(Val("HSD (ngày)"));
        var min = FormsUi.Field(id is null ? "0" : Val("Ngưỡng tồn"));
        min.ReadOnly = account.Role != "Admin";
        min.TabStop = account.Role == "Admin";
        var status = FormsUi.Combo(); status.Items.AddRange(new[] { "Đang bán", "Ẩn" });
        string currentStatus = Val("Trạng thái");
        status.SelectedItem = id is null ? "Đang bán" : currentStatus == "Đang bán" ? "Đang bán" : "Ẩn";
        var fields = new (string, Control)[]{("Tên sản phẩm *",name),("Danh mục *",cat),("Hình ảnh (link/tệp)",imageField),
            ("Thành phần",ing),("Mô tả",desc),("Trọng lượng (g)",weight),("Giá bán *",price),("HSD (ngày)",hsd),
            ("Ngưỡng tồn *",min),("Trạng thái",status)};
        for (int i = 0; i < fields.Length; i++) FormsUi.AddField(ui, i + 1, fields[i].Item1, fields[i].Item2);
        var b = FormsUi.SaveButton(ui, 11, () =>
        {
            string? copiedImageFile = null;
            try
            {
                if (cat.SelectedValue is null || !decimal.TryParse(price.Text, out decimal cost) ||
                    !int.TryParse(min.Text, out int low)) throw new ArgumentException("Danh mục, giá bán hoặc ngưỡng tồn không hợp lệ.");
                decimal? g = string.IsNullOrWhiteSpace(weight.Text) ? null :
                    decimal.TryParse(weight.Text, out decimal w) ? w : throw new ArgumentException("Trọng lượng phải là số.");
                int? days = string.IsNullOrWhiteSpace(hsd.Text) ? null :
                    int.TryParse(hsd.Text, out int d) ? d : throw new ArgumentException("HSD phải là số nguyên.");
                string imagePath = selectedImageFile is null ? image.Text : StoreProductImage(selectedImageFile);
                if (selectedImageFile is not null) copiedImageFile = Path.Combine(ProductImageDirectory(), Path.GetFileName(imagePath));
                CatalogService.SaveProduct(account, new CatalogService.ProductInput(id, name.Text, Convert.ToInt32(cat.SelectedValue),
                    imagePath, ing.Text, desc.Text, g, cost, days, low, status.Text));
                copiedImageFile = null;
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex)
            {
                if (copiedImageFile is not null)
                {
                    try { File.Delete(copiedImageFile); }
                    catch (Exception cleanupError)
                    {
                        FormsUi.Error(new AggregateException("Lưu sản phẩm thất bại và không thể dọn ảnh đã sao chép.", ex, cleanupError));
                        return;
                    }
                }
                FormsUi.Error(ex);
            }
        });
        AcceptButton = b;
        foreach (RowStyle rowStyle in ui.RowStyles)
            rowStyle.SizeType = SizeType.AutoSize;

        foreach (Control c in ui.Controls)
        {
            c.Margin = new Padding(0, 6, 12, 6);

            if (c is Label label)
            {
                label.AutoSize = true;
                label.AutoEllipsis = false;
                label.MaximumSize = Size.Empty;
                label.Dock = DockStyle.None;
                label.Anchor = AnchorStyles.Left;
                label.Padding = new Padding(0, 5, 0, 5);
            }
        }

        b.AutoSize = true;
        b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        b.MinimumSize = new Size(180, 42);
        b.Padding = new Padding(14, 5, 14, 5);
        b.Anchor = AnchorStyles.Right;

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        int width = Math.Min(820, area.Width - 80);

        ClientSize = new Size(width, 400);

        int height = ui.GetPreferredSize(new Size(width, 0)).Height + 25;

        ClientSize = new Size(width,
            Math.Min(Math.Max(400, height), area.Height - 100));
        string ProductImageDirectory()
        {
            DirectoryInfo? projectDirectory = new(AppContext.BaseDirectory);
            while (projectDirectory is not null && !File.Exists(Path.Combine(projectDirectory.FullName, "OOAD.Bakery.csproj")))
                projectDirectory = projectDirectory.Parent;
            return Path.Combine(projectDirectory?.FullName ?? AppContext.BaseDirectory, "Images", "Products");
        }
        string StoreProductImage(string sourcePath)
        {
            string relativePath = Path.Combine("Images", "Products", $"{Guid.NewGuid():N}{Path.GetExtension(sourcePath)}");
            string imageDirectory = ProductImageDirectory();
            string destinationPath = Path.Combine(imageDirectory, Path.GetFileName(relativePath));
            Directory.CreateDirectory(imageDirectory);
            File.Copy(sourcePath, destinationPath);
            return relativePath;
        }
        string Val(string key) => row is null || row[key] == DBNull.Value ? "" : Convert.ToString(row[key]) ?? "";
    }
}
