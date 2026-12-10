using ClosedXML.Excel;
using ELearning.Application.Payroll;
using ELearning.Domain.Enums;

namespace ELearning.Infrastructure.Excel;

/// <summary>Xuất bảng lương giáo viên tháng (D-57): sheet Tổng hợp + ba sheet chấm công THCS / THPT / Tăng cường.</summary>
internal sealed class PayrollExporter : IPayrollExporter
{
    private const string MoneyFormat = "#,##0";

    public byte[] Export(PayrollSummaryDto summary, TimesheetMonthDto month)
    {
        using var workbook = new XLWorkbook();
        WriteSummary(workbook.Worksheets.Add("Tổng hợp"), summary);
        WriteSheet(workbook.Worksheets.Add("Chấm công THCS"), month, TimesheetSheet.Thcs);
        WriteSheet(workbook.Worksheets.Add("Chấm công THPT"), month, TimesheetSheet.Thpt);
        WriteSheet(workbook.Worksheets.Add("Tăng cường"), month, TimesheetSheet.Tc);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteSummary(IXLWorksheet ws, PayrollSummaryDto s)
    {
        ws.Cell(1, 1).Value = $"BẢNG TỔNG HỢP CHẤM CÔNG & LƯƠNG GIÁO VIÊN THÁNG {s.Month:00}/{s.Year}";
        ws.Range(1, 1, 1, 16).Merge().Style.Font.SetBold().Font.SetFontSize(14);
        string[] headers =
        [
            "STT", "Họ và tên", "Tên đăng nhập", "Chức danh", "Ca THCS", "Ca THPT", "Dạy thay", "Ca tăng cường", "Ngày nghỉ",
            "Đơn giá ca chính", "Đơn giá ca TC", "Lương cứng", "Lương THCS", "Lương THPT (+ dạy thay)", "Lương TC", "Thưởng", "Thực lĩnh", "Ghi chú",
        ];
        const int totalColumn = 17;
        for (var c = 0; c < headers.Length; c++)
        {
            ws.Cell(3, c + 1).Value = headers[c];
        }

        var header = ws.Range(3, 1, 3, headers.Length);
        header.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#E8EEF8")).Alignment.SetWrapText();
        var row = 4;
        foreach (var (r, i) in s.Rows.Select((r, i) => (r, i)))
        {
            object?[] values =
            [
                i + 1, r.FullName, r.UserName, r.Title, r.ThcsShifts, r.ThptShifts, r.SubstituteShifts, r.TcShifts, r.LeaveDays,
                r.MainRate, r.TcRate, r.BaseSalary, r.ThcsAmount, r.ThptAmount, r.TcAmount, r.Bonus, r.Total, r.Note,
            ];
            for (var c = 0; c < values.Length; c++)
            {
                ws.Cell(row, c + 1).Value = XLCellValue.FromObject(values[c]);
            }

            row++;
        }

        ws.Cell(row, 2).Value = "TỔNG CỘNG";
        ws.Cell(row, totalColumn).Value = s.TotalPayroll;
        ws.Range(row, 1, row, headers.Length).Style.Font.SetBold();
        ws.Range(4, 10, row, totalColumn).Style.NumberFormat.Format = MoneyFormat;
        ws.Range(3, 1, row, headers.Length).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
        ws.Columns().AdjustToContents(3, row);
        ws.Column(2).Width = 28;
        ws.SheetView.FreezeRows(3);
    }

    private static void WriteSheet(IXLWorksheet ws, TimesheetMonthDto m, TimesheetSheet sheet)
    {
        ws.Cell(1, 1).Value = "STT";
        ws.Cell(1, 2).Value = "Họ và tên";
        for (var d = 0; d < m.Days.Count; d++)
        {
            ws.Cell(1, d + 3).Value = m.Days[d].Day;
        }

        ws.Cell(1, m.Days.Count + 3).Value = "Tổng ca";
        ws.Row(1).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#E8EEF8"));
        var cells = m.Cells.Where(c => c.Sheet == sheet).ToLookup(c => c.TeacherId);
        var row = 2;
        foreach (var (t, i) in m.Teachers.Select((t, i) => (t, i)))
        {
            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = t.FullName;
            var byDay = cells[t.Id].ToDictionary(c => c.Date, c => c.Value);
            decimal total = 0;
            for (var d = 0; d < m.Days.Count; d++)
            {
                if (byDay.TryGetValue(m.Days[d], out var value))
                {
                    ws.Cell(row, d + 3).Value = decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var n)
                        ? n
                        : value;
                    total += n;
                }
            }

            ws.Cell(row, m.Days.Count + 3).Value = total;
            row++;
        }

        ws.Range(1, 1, Math.Max(1, row - 1), m.Days.Count + 3).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);
        ws.Range(1, 3, Math.Max(1, row - 1), m.Days.Count + 3).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        ws.Column(2).Width = 28;
        for (var d = 0; d < m.Days.Count; d++)
        {
            ws.Column(d + 3).Width = 5;
        }

        ws.SheetView.FreezeRows(1);
        ws.SheetView.FreezeColumns(2);
    }
}
