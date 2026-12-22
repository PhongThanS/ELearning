using ClosedXML.Excel;
using ELearning.Application.Accounting;
using ELearning.Domain.Enums;

namespace ELearning.Infrastructure.Excel;

/// <summary>Xuất kế toán tháng (D-76): sheet Học phí theo lớp, Học viên, Sổ thu – chi — cùng số liệu với trang Kế toán.</summary>
internal sealed class AccountingExporter : IAccountingExporter
{
    private const string MoneyFormat = "#,##0";
    private const int HeaderRow = 3;

    public byte[] Export(AccountingOverviewDto overview)
    {
        using var workbook = new XLWorkbook();
        WriteClasses(workbook.Worksheets.Add("Học phí theo lớp"), overview);
        WriteStudents(workbook.Worksheets.Add("Học viên"), overview);
        WriteLedger(workbook.Worksheets.Add("Sổ thu – chi"), overview);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteClasses(IXLWorksheet ws, AccountingOverviewDto o)
    {
        string[] headers = ["Lớp", "Tên lớp", "Sĩ số", "Đã đóng", "Phải thu", "Đã thu", "Còn lại", "Tỉ lệ thu"];
        WriteHeader(ws, $"HỌC PHÍ THEO LỚP THÁNG {o.Month:00}/{o.Year}", headers);
        var row = HeaderRow + 1;
        foreach (var c in o.Classes)
        {
            var rate = c.StudentCount == 0 ? 0m : (decimal)c.PaidCount / c.StudentCount;
            WriteRow(ws, row++, [c.Code, c.Name, c.StudentCount, c.PaidCount, c.Due, c.Collected, c.Due - c.Collected, rate]);
        }

        // Dòng tổng tính theo học viên (học nhiều lớp chỉ đóng một lần), giống dòng TỔNG trên màn hình
        WriteRow(ws, row, ["TỔNG", null, o.Summary.StudentCount, o.Students.Count(s => s.IsPaid), o.Summary.Due, o.Summary.Collected, o.Summary.Outstanding, null]);
        ws.Range(HeaderRow + 1, 8, row, 8).Style.NumberFormat.Format = "0%";
        Finish(ws, row, headers.Length, moneyFrom: 5, moneyTo: 7, totalRows: 1);
    }

    private static void WriteStudents(IXLWorksheet ws, AccountingOverviewDto o)
    {
        string[] headers = ["STT", "Học viên", "Tên đăng nhập", "Lớp", "CK", "Học phí", "Trạng thái", "Chưa đóng", "Ghi chú"];
        WriteHeader(ws, $"HỌC PHÍ HỌC VIÊN THÁNG {o.Month:00}/{o.Year}", headers);
        var row = HeaderRow + 1;
        foreach (var (s, i) in o.Students.Select((s, i) => (s, i)))
        {
            var status = s.DiscountLevel == 0 ? "Miễn phí" : s.IsPaid ? "Đã thu" : "Chưa thu";
            var owed = s.OwedMonths.Count == 0 ? null : $"Tháng {string.Join(", ", s.OwedMonths)}";
            WriteRow(ws, row++, [i + 1, s.FullName, s.UserName, string.Join(", ", s.ClassCodes), s.DiscountLevel, s.Fee, status, owed, s.Note]);
        }

        WriteRow(ws, row, [null, "TỔNG PHẢI THU", null, null, null, o.Summary.Due, null, null, null]);
        Finish(ws, row, headers.Length, moneyFrom: 6, moneyTo: 6, totalRows: 1);
    }

    private static void WriteLedger(IXLWorksheet ws, AccountingOverviewDto o)
    {
        string[] headers = ["Ngày", "Nội dung", "Loại", "Số tiền", "Người ghi"];
        WriteHeader(ws, $"SỔ THU – CHI THÁNG {o.Month:00}/{o.Year}", headers);
        var row = HeaderRow + 1;
        foreach (var e in o.Ledger)
        {
            var income = e.Kind == LedgerKind.Income;
            WriteRow(ws, row, [null, e.Content, income ? "Thu" : "Chi", income ? e.Amount : -e.Amount, e.CreatedByName]);
            ws.Cell(row, 1).Value = e.Date.ToDateTime(TimeOnly.MinValue);
            ws.Cell(row++, 1).Style.NumberFormat.Format = "dd/MM/yyyy";
        }

        WriteRow(ws, row++, ["Tổng thu", null, null, o.Summary.LedgerIncome, null]);
        WriteRow(ws, row++, ["Tổng chi", null, null, -o.Summary.Expense, null]);
        WriteRow(ws, row, ["CHÊNH LỆCH THU – CHI", null, null, o.Summary.LedgerIncome - o.Summary.Expense, null]);
        Finish(ws, row, headers.Length, moneyFrom: 4, moneyTo: 4, totalRows: 3);
    }

    private static void WriteHeader(IXLWorksheet ws, string title, string[] headers)
    {
        ws.Cell(1, 1).Value = title;
        ws.Range(1, 1, 1, headers.Length).Merge().Style.Font.SetBold().Font.SetFontSize(14);
        for (var c = 0; c < headers.Length; c++)
        {
            ws.Cell(HeaderRow, c + 1).Value = headers[c];
        }

        ws.Range(HeaderRow, 1, HeaderRow, headers.Length).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#E8EEF8"));
        ws.SheetView.FreezeRows(HeaderRow);
    }

    private static void WriteRow(IXLWorksheet ws, int row, object?[] values)
    {
        for (var c = 0; c < values.Length; c++)
        {
            ws.Cell(row, c + 1).Value = XLCellValue.FromObject(values[c]);
        }
    }

    private static void Finish(IXLWorksheet ws, int lastRow, int columns, int moneyFrom, int moneyTo, int totalRows)
    {
        ws.Range(HeaderRow + 1, moneyFrom, lastRow, moneyTo).Style.NumberFormat.Format = MoneyFormat;
        ws.Range(lastRow - totalRows + 1, 1, lastRow, columns).Style.Font.SetBold();
        ws.Range(HeaderRow, 1, lastRow, columns).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
        ws.Columns().AdjustToContents(HeaderRow, lastRow, 8, 60);
    }
}
