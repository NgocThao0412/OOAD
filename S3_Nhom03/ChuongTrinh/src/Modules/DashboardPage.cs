
using OOAD.Bakery.Controls;
using OOAD.Bakery.Services;

namespace OOAD.Bakery.Modules;

public sealed class DashboardPage : UserControl
{
    public DashboardPage(Action products, Action categories, string adminName)
    {
        BackColor = Theme.Background;
        Dock = DockStyle.Fill;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Theme.Background
        };

        layout.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100));

        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 195));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 115));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Controls.Add(layout);

        // 1. TIEU DE
        var title = new Label
        {
            Text = $"TRANG CHỦ     |     Xin chào, {adminName}",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 20, FontStyle.Bold),
            ForeColor = Theme.AccentDark,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(title, 0, 0);

        // 2. BANNER
        var banner = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Lavender,
            Margin = new Padding(4, 2, 4, 8)
        };

        var welcome = new Label
        {
            Text = "SILENCIO\nHỆ THỐNG QUẢN LÝ BÁN BÁNH NGỌT",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            ForeColor = Theme.AccentDark,
            TextAlign = ContentAlignment.MiddleCenter
        };

        banner.Controls.Add(welcome);
        layout.Controls.Add(banner, 0, 1);

        // 3. GIOI THIEU CAC CHUC NANG
        var features = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            BackColor = Theme.Background
        };

        for (int i = 0; i < 3; i++)
            features.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 33.333f));

        features.Controls.Add(
            FeatureCard(
                "01",
                "QUẢN LÝ SẢN PHẨM",
                "Quản lý danh mục và thông tin bánh.\n"
                + "Theo dõi giá bán, hạn sử dụng\n"
                + "và trạng thái kinh doanh."),
            0, 0);

        features.Controls.Add(
            FeatureCard(
                "02",
                "QUẢN LÝ BÁN HÀNG",
                "Quản lý đơn hàng và khách hàng.\n"
                + "Theo dõi thanh toán, giao nhận\n"
                + "và quá trình xử lý đơn."),
            1, 0);

        features.Controls.Add(
            FeatureCard(
                "03",
                "QUẢN LÝ KHO",
                "Theo dõi nhập hàng và tồn kho.\n"
                + "Quản lý lô hàng, xuất kho FIFO\n"
                + "và cảnh báo tồn kho thấp."),
            2, 0);

        layout.Controls.Add(features, 0, 2);

        // 4. THONG KE TU SQL SERVER
        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            BackColor = Theme.Background
        };

        for (int i = 0; i < 4; i++)
            stats.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 25));

        var metrics = new (string title, string sql)[]
        {
            (
                "TỔNG SẢN PHẨM",
                "SELECT COUNT(*) FROM SanPham WHERE TT=N'Đang bán'"
            ),
            (
                "ĐƠN HÀNG HÔM NAY",
                "SELECT COUNT(*) FROM DonHang " +
                "WHERE CAST(NgayDat AS date)=CAST(GETDATE() AS date)"
            ),
            (
                "DOANH THU HÔM NAY",
                "SELECT COALESCE(SUM(TongTien),0) FROM DonHang " +
                "WHERE TTThanhToan=N'Đã thanh toán' " +
                "AND CAST(NgayDat AS date)=CAST(GETDATE() AS date) " +
                "AND TTDon<>N'Đã hủy'"
            ),
            (
                "CẢNH BÁO TỒN KHO",
                @"SELECT COUNT(*) FROM SanPham s
                  WHERE s.TT=N'Đang bán'
                  AND (
                      SELECT COALESCE(SUM(l.SLCon),0)
                      FROM LoHang l
                      WHERE l.MaSP=s.MaSP AND (l.NgayHetHan IS NULL OR l.NgayHetHan >= CONVERT(date,GETDATE()))
                  ) <= s.NguongTon"
            )
        };

        for (int i = 0; i < metrics.Length; i++)
        {
            object value = Db.Scalar(metrics[i].sql) ?? 0;

            string display = i == 2
                ? $"{Convert.ToDecimal(value):N0} đ"
                : Convert.ToString(value) ?? "0";

            stats.Controls.Add(
                MetricCard(metrics[i].title, display),
                i, 0);
        }

        layout.Controls.Add(stats, 0, 3);


        // 5. BIEU DO DOANH THU 7 NGAY GAN NHAT
        var salesChart = BuildSalesChart();
        layout.Controls.Add(salesChart, 0, 4);
        layout.SetRowSpan(salesChart, 2);

    }


    private static Panel BuildSalesChart()
    {
        var table = Db.Table(@"
        SELECT
            CAST(NgayDat AS date) AS Ngay,
            SUM(TongTien) AS DoanhThu
        FROM DonHang
        WHERE NgayDat >= DATEADD(
            DAY, -6, CAST(GETDATE() AS date))
          AND NgayDat < DATEADD(
            DAY, 1, CAST(GETDATE() AS date))
          AND TTThanhToan = N'Đã thanh toán'
          AND TTDon <> N'Đã hủy'
        GROUP BY CAST(NgayDat AS date)
        ORDER BY Ngay
    ");

        var dates = Enumerable.Range(0, 7)
            .Select(i => DateTime.Today.AddDays(i - 6))
            .ToArray();

        var revenues = new decimal[7];

        foreach (System.Data.DataRow row in table.Rows)
        {
            DateTime day = Convert.ToDateTime(row["Ngay"]);
            int index = Array.FindIndex(
                dates, d => d.Date == day.Date);

            if (index >= 0)
                revenues[index] = Convert.ToDecimal(row["DoanhThu"]);
        }

        var chart = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Paper,
            Margin = new Padding(5)
        };

        chart.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode =
                System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            int w = chart.ClientSize.Width;
            int h = chart.ClientSize.Height;

            if (w < 300 || h < 180)
                return;

            using var titleFont = new Font(
                "Segoe UI", 14, FontStyle.Bold);

            using var labelFont = new Font(
                "Segoe UI", 9);

            using var valueFont = new Font(
                "Segoe UI", 9, FontStyle.Bold);

            using var titleBrush =
                new SolidBrush(Theme.AccentDark);

            using var mutedBrush =
                new SolidBrush(Theme.Muted);

            using var barBrush =
                new SolidBrush(Theme.Accent);

            using var linePen =
                new Pen(Theme.Border, 1);

            g.DrawString(
                "DOANH THU BÁN HÀNG 7 NGÀY GẦN NHẤT",
                titleFont, titleBrush, 25, 18);

            int left = 75;
            int right = w - 28;
            int top = 90;
            int bottom = h - 55;

            int chartHeight = bottom - top;
            int chartWidth = right - left;

            decimal maxRevenue = Math.Max(
                1m, revenues.Max());

            // Ve cac duong ngang
            for (int i = 0; i <= 4; i++)
            {
                int y = bottom -
                    (int)(chartHeight * i / 4f);

                g.DrawLine(linePen, left, y, right, y);

                decimal value = maxRevenue * i / 4m;

                string axisLabel = FormatMoney(value);

                var labelSize = g.MeasureString(
                    axisLabel, labelFont);

                g.DrawString(
                    axisLabel,
                    labelFont,
                    mutedBrush,
                    left - labelSize.Width - 10,
                    y - labelSize.Height / 2);
            }

            float slotWidth = chartWidth / 7f;
            float barWidth = Math.Min(58, slotWidth * 0.55f);

            using var centerFormat = new StringFormat
            {
                Alignment = StringAlignment.Center
            };

            // Ve 7 cot doanh thu
            for (int i = 0; i < 7; i++)
            {
                float centerX = left +
                    slotWidth * (i + 0.5f);

                float barHeight =
                    (float)(revenues[i] / maxRevenue)
                    * chartHeight;

                float barX = centerX - barWidth / 2;
                float barY = bottom - barHeight;

                if (revenues[i] > 0)
                {
                    g.FillRectangle(
                        barBrush,
                        barX,
                        barY,
                        barWidth,
                        barHeight);

                    g.DrawString(
                        FormatMoney(revenues[i]),
                        valueFont,
                        titleBrush,
                        new RectangleF(
                            centerX - slotWidth / 2,
                            Math.Max(top - 22, barY - 23),
                            slotWidth,
                            22),
                        centerFormat);
                }

                g.DrawString(
                    dates[i].ToString("dd/MM"),
                    labelFont,
                    mutedBrush,
                    new RectangleF(
                        centerX - slotWidth / 2,
                        bottom + 12,
                        slotWidth,
                        24),
                    centerFormat);
            }

            if (revenues.All(v => v == 0))
            {
                using var emptyFont = new Font(
                    "Segoe UI", 12);

                g.DrawString(
                    "Chưa có doanh thu trong 7 ngày gần nhất",
                    emptyFont,
                    mutedBrush,
                    new RectangleF(
                        left, top + 45,
                        chartWidth, 40),
                    centerFormat);
            }
        };

        chart.Resize += (_, _) => chart.Invalidate();

        return chart;
    }

    private static string FormatMoney(decimal value)
    {
        if (value >= 1000000m)
            return $"{value / 1000000m:0.#} tr";

        if (value >= 1000m)
            return $"{value / 1000m:0.#} k";

        return $"{value:0} đ";
    }

    private static Panel FeatureCard(
        string number, string title, string description)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Paper,
            Margin = new Padding(5),
            Padding = new Padding(18)
        };

        var label = new Label
        {
            Text = $"{number}\n{title}",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 15, FontStyle.Bold),
            ForeColor = Theme.AccentDark,
            TextAlign = ContentAlignment.MiddleCenter
        };

        panel.Controls.Add(label);
        return panel;
    }

    private static Panel MetricCard(
        string title, string value)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.PinkSoft,
            Margin = new Padding(5),
            Padding = new Padding(10)
        };

        var label = new Label
        {
            Text = $"{title}\n\n{value}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            ForeColor = Theme.AccentDark
        };

        panel.Controls.Add(label);
        return panel;
    }
}
