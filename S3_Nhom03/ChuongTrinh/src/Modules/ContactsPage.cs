using System.Data;
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;
namespace OOAD.Bakery.Modules;

public sealed class ContactsPage:UserControl
{
    private readonly Account current;
    private readonly string table,pk,nameField;
    private readonly bool customers;
    private readonly DataGridView grid=Theme.Grid();
    private readonly TextBox find=Theme.TextInput(260);
    public ContactsPage(Account current,string kind)
    {
        this.current=current;
        customers=kind=="Khách hàng";
        (table,pk,nameField)=kind switch
        {
            "Khách hàng" => ("KhachHang","MaKH","HoTen"),
            "Nhà cung cấp" => ("NhaCungCap","MaNCC","TenNCC"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        BackColor=Theme.Background;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),RowCount=3};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,58));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        Controls.Add(layout);
        layout.Controls.Add(FormsUi.Title("Quản lý "+kind.ToLowerInvariant()),0,0);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Fill};bar.Controls.Add(find);
        find.PlaceholderText=customers?"Mã KH, họ tên, SĐT hoặc email":"Tìm theo tên nhà cung cấp";
        var search=Theme.Button("Tìm kiếm");search.Click+=(_,_)=>Reload(notifyWhenNoResults:true);bar.Controls.Add(search);
        find.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Reload(notifyWhenNoResults:true);}};
        if(customers)
        {
            var history=Theme.Button("Thông tin / lịch sử");history.Width=175;
            history.Click+=(_,_)=>OpenCustomerHistory();bar.Controls.Add(history);
        }
        var create=Theme.Button("+ Thêm",true);bar.Controls.Add(create);
        var update=Theme.Button("Sửa");bar.Controls.Add(update);
        Button? delete=null;
        if(!customers)
        {
            delete=Theme.Button("Xóa");
            bar.Controls.Add(delete);
        }
        layout.Controls.Add(bar,0,1);layout.Controls.Add(grid,0,2);
        create.Enabled=update.Enabled=CanManageCurrentRecords();
        if(delete is not null)delete.Enabled=CanManageCurrentRecords();
        create.Click+=(_,_)=>Edit(null);
        update.Click+=(_,_)=>{if(grid.CurrentRow?.DataBoundItem is DataRowView row)Edit(row);};
        if(delete is not null)delete.Click+=(_,_)=>Delete();
        Reload();
    }
    private bool CanManageCurrentRecords()=>
        customers?AuthService.CanManageCustomers(current):AuthService.CanManageCatalog(current);

    private void Reload(bool notifyWhenNoResults=false)
    {
        try
        {
            string term=find.Text.Trim();
            if(customers)
            {
                var results=Db.Table(@"SELECT MaKH,HoTen,SDT,Email,DiaChi
                    FROM KhachHang
                    WHERE (@term=N'' OR MaKH=TRY_CONVERT(INT,@term) OR HoTen LIKE @pattern
                        OR COALESCE(SDT,'') LIKE @pattern OR COALESCE(Email,'') LIKE @pattern)
                    ORDER BY MaKH ASC",
                    Db.P("@term",term),Db.P("@pattern","%"+term+"%"));
                grid.DataSource=results;
                if(notifyWhenNoResults && results.Rows.Count==0)
                    MessageBox.Show("Không tìm thấy khách hàng phù hợp.","Kết quả tra cứu",
                        MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }

            grid.DataSource=Db.Table(
                $"SELECT {pk},{nameField},SDT,Email,DiaChi FROM {table} WHERE {nameField} LIKE @q ORDER BY {pk} ASC",
                Db.P("@q","%"+term+"%"));
        }
        catch(Exception ex){FormsUi.Error(ex);}
    }
    private void OpenCustomerHistory()
    {
        if(!customers)return;
        if(grid.CurrentRow?.DataBoundItem is not DataRowView selected)
        {
            MessageBox.Show("Chọn một khách hàng trước.");
            return;
        }

        try
        {
            int id=Convert.ToInt32(selected["MaKH"]);
            var customerData=Db.Table(
                "SELECT MaKH,HoTen,SDT,Email,DiaChi FROM KhachHang WHERE MaKH=@id",
                Db.P("@id",id));
            if(customerData.Rows.Count==0)throw new InvalidOperationException("Khách hàng không còn tồn tại.");
            var customer=customerData.Rows[0];
            var orders=Db.Table(@"SELECT MaDH AS [Mã đơn hàng],NgayDat AS [Ngày đặt],TongTien AS [Tổng tiền],
                    PTTT AS [Phương thức thanh toán],TTThanhToan AS [Trạng thái thanh toán],TTDon AS [Trạng thái đơn]
                FROM DonHang
                WHERE MaKH=@id
                ORDER BY MaDH ASC",Db.P("@id",id));

            using var dialog=new Form
            {
                Text="Thông tin và lịch sử mua hàng",
                StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(1000,760),
                MinimumSize=new Size(800,620),
                BackColor=Theme.Background
            };
            var layout=new TableLayoutPanel
            {
                Dock=DockStyle.Fill,
                Padding=new Padding(16),
                ColumnCount=1,
                RowCount=7
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,120));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,52));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
            dialog.Controls.Add(layout);
            layout.Controls.Add(FormsUi.Title("Thông tin khách hàng và lịch sử mua hàng"),0,0);

            string Display(string column)=>
                customer[column]==DBNull.Value || string.IsNullOrWhiteSpace(Convert.ToString(customer[column]))
                    ?"Chưa cập nhật"
                    :Convert.ToString(customer[column])!;
            var info=Theme.Label(
                $"Mã KH: {customer["MaKH"]}\r\nHọ tên: {Display("HoTen")}\r\nSố điện thoại: {Display("SDT")}\r\nEmail: {Display("Email")}\r\nĐịa chỉ: {Display("DiaChi")}");
            info.AutoSize=false;
            info.Dock=DockStyle.Fill;
            info.TextAlign=ContentAlignment.MiddleLeft;
            info.Padding=new Padding(8);
            layout.Controls.Add(info,0,1);

            layout.Controls.Add(Theme.Label("Danh sách đơn hàng",11,true,Theme.AccentDark),0,2);
            layout.Controls.Add(Theme.Label("Sản phẩm trong đơn hàng",11,true,Theme.AccentDark),0,4);
            if(orders.Rows.Count==0)
            {
                var empty=Theme.Label("Khách hàng chưa có lịch sử mua hàng.");
                empty.Dock=DockStyle.Fill;
                empty.TextAlign=ContentAlignment.MiddleCenter;
                layout.Controls.Add(empty,0,3);
                var noItems=Theme.Label("Chưa có đơn hàng để xem sản phẩm.");
                noItems.Dock=DockStyle.Fill;
                noItems.TextAlign=ContentAlignment.MiddleCenter;
                layout.Controls.Add(noItems,0,5);
            }
            else
            {
                var historyGrid=Theme.Grid();
                historyGrid.DataSource=orders;
                if(historyGrid.Columns.Contains("Ngày đặt"))
                    historyGrid.Columns["Ngày đặt"]!.DefaultCellStyle.Format="dd/MM/yyyy HH:mm";
                if(historyGrid.Columns.Contains("Tổng tiền"))
                    historyGrid.Columns["Tổng tiền"]!.DefaultCellStyle.Format="N0";
                layout.Controls.Add(historyGrid,0,3);

                var itemsGrid=Theme.Grid();
                layout.Controls.Add(itemsGrid,0,5);
                historyGrid.SelectionChanged+=(_,_)=>LoadSelectedOrderItems();
                LoadSelectedOrderItems();

                void LoadSelectedOrderItems()
                {
                    if(historyGrid.CurrentRow?.DataBoundItem is not DataRowView selectedOrder)
                    {
                        itemsGrid.DataSource=null;
                        return;
                    }

                    try
                    {
                        int orderId=Convert.ToInt32(selectedOrder["Mã đơn hàng"]);
                        var items=Db.Table(@"SELECT s.TenSP AS [Sản phẩm],ct.SL AS [Số lượng],
                                ct.DonGia AS [Đơn giá],ct.ThanhTien AS [Thành tiền]
                            FROM ChiTietDonHang ct
                            JOIN SanPham s ON s.MaSP=ct.MaSP
                            WHERE ct.MaDH=@id
                            ORDER BY ct.MaCTDH ASC",Db.P("@id",orderId));
                        itemsGrid.DataSource=items;
                        if(itemsGrid.Columns.Contains("Đơn giá"))
                            itemsGrid.Columns["Đơn giá"]!.DefaultCellStyle.Format="N0";
                        if(itemsGrid.Columns.Contains("Thành tiền"))
                            itemsGrid.Columns["Thành tiền"]!.DefaultCellStyle.Format="N0";
                    }
                    catch(Exception ex){FormsUi.Error(ex);}
                }
            }

            var close=Theme.Button("Đóng");
            close.Anchor=AnchorStyles.Right;
            close.Click+=(_,_)=>dialog.Close();
            layout.Controls.Add(close,0,6);
            dialog.CancelButton=close;
            dialog.ShowDialog(FindForm());
        }
        catch(Exception ex){FormsUi.Error(ex);}
    }
    private void Edit(DataRowView? row)
    {
        int? id=row is null?null:Convert.ToInt32(row[pk]);
        using var form=new Form();
        string entity=customers?"khách hàng":"nhà cung cấp";
        string action=id is null?"Thêm":"Sửa";
        var ui=FormsUi.EditorLayout(form,$"{action} {entity}",4);
        var name=FormsUi.Field(row is null?"":Convert.ToString(row[nameField])??"",table=="NhaCungCap"?150:100);
        var phone=FormsUi.Field(row is null?"":Convert.ToString(row["SDT"])??"",15);
        var email=FormsUi.Field(row is null?"":Convert.ToString(row["Email"])??"",120);
        var address=FormsUi.Field(row is null?"":Convert.ToString(row["DiaChi"])??"",255);
        FormsUi.AddField(ui,1,customers?"Họ tên *":"Tên NCC *",name);
        FormsUi.AddField(ui,2,"Số điện thoại",phone);
        FormsUi.AddField(ui,3,"Email",email);
        FormsUi.AddField(ui,4,"Địa chỉ",address);
        var save=FormsUi.SaveButton(ui,5,()=>
        {
            try
            {
                if(!CanManageCurrentRecords())throw new UnauthorizedAccessException("Không có quyền chỉnh sửa.");
                if(string.IsNullOrWhiteSpace(name.Text))throw new ArgumentException("Tên không được để trống.");
                if(phone.Text.Length>15 || email.Text.Length>120 || address.Text.Length>255)throw new ArgumentException("Dữ liệu vượt độ dài cho phép.");
                string? phoneValue=string.IsNullOrWhiteSpace(phone.Text)?null:phone.Text.Trim();
                string? emailValue=string.IsNullOrWhiteSpace(email.Text)?null:email.Text.Trim();
                var args=new[]{Db.P("@name",name.Text.Trim()),Db.P("@phone",phoneValue),Db.P("@email",emailValue),Db.P("@address",Null(address.Text)),Db.P("@id",id)};
                string sql=id is null?$"INSERT INTO {table}({nameField},SDT,Email,DiaChi) VALUES(@name,@phone,@email,@address)":
                    $"UPDATE {table} SET {nameField}=@name,SDT=@phone,Email=@email,DiaChi=@address WHERE {pk}=@id";
                if(customers)
                {
                    Db.Transaction<object?>((conn,tx)=>
                    {
                        AuthService.EnsureUniqueContactInfo(conn,tx,phoneValue,emailValue,customerId:id);
                        Db.CommandRun(conn,tx,sql,args);
                        return null;
                    });
                }
                else Db.Run(sql,args);
                form.DialogResult=DialogResult.OK;form.Close();
            }
            catch(Exception ex){FormsUi.Error(ex);}
        });
        save.Text=id is null?(customers?"Thêm khách hàng":"Thêm nhà cung cấp"):"Lưu thay đổi";
        form.AcceptButton=save;
        if(form.ShowDialog(FindForm())==DialogResult.OK)Reload();
    }
    private static object? Null(string text)=>string.IsNullOrWhiteSpace(text)?null:text.Trim();
    private void Delete()
    {
        if(grid.CurrentRow?.DataBoundItem is not DataRowView row)return;
        string entity=customers?"khách hàng":"nhà cung cấp";
        if(MessageBox.Show($"Xóa {entity}? Dữ liệu đã phát sinh giao dịch sẽ không thể xóa.",
            "Xác nhận",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        try
        {
            if(!CanManageCurrentRecords())throw new UnauthorizedAccessException("Không có quyền xóa.");
            Db.Run($"DELETE FROM {table} WHERE {pk}=@id",Db.P("@id",row[pk]));Reload();
        }
        catch(Exception ex){FormsUi.Error(ex);}
    }
}
