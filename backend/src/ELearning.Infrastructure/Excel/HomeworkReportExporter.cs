using ClosedXML.Excel;
using ELearning.Application.Attendance;

namespace ELearning.Infrastructure.Excel;

/// <summary>
/// Xuất báo cáo BTVN tháng của lớp ra .xlsx: sheet "Chi tiết" (mỗi học sinh một khối: thông tin, bảng ngày / nội dung / điểm BTVN,
/// dòng ĐTB BTVN, điểm cuối tháng, tổng kết) và sheet "Tổng kết" (mỗi học sinh một dòng, tổng kết cao → thấp).
/// </summary>
internal sealed class HomeworkReportExporter : IHomeworkReportExporter
{
    private const string Teal = "#0F766E";
    private const string TealSoft = "#F0FDFA";
    private const string Border = "#EAECF0";
    private const string ScoreFormat = "0.00";

    public byte[] Export(HomeworkReportDto report)
    {
        using var workbook = new XLWorkbook();
        WriteDetail(workbook.Worksheets.Add("Chi tiết"), report);
        WriteSummary(workbook.Worksheets.Add("Tổng kết"), report);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteTitle(IXLWorksheet sheet, HomeworkReportDto report, int lastColumn)
    {
        var title = sheet.Range(1, 1, 1, lastColumn).Merge();
        title.Value = $"BÁO CÁO BÀI TẬP VỀ NHÀ LỚP {report.ClassroomCode} — {report.ClassroomName}".ToUpperInvariant();
        title.Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(XLColor.FromHtml(Teal));
        var month = sheet.Range(2, 1, 2, lastColumn).Merge();
        month.Value = $"Tháng {report.Month:00}/{report.Year} — Tổng kết = (ĐTB BTVN + điểm cuối tháng) ÷ 2"
            + (report.ClassAverage is { } avg ? $" — Tổng kết TB cả lớp: {avg:0.00}" : string.Empty);
        month.Style.Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#475467"));
    }

    private static void StyleHeader(IXLRange range) =>
        range.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Teal))
            .Fill.SetBackgroundColor(XLColor.FromHtml(TealSoft))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

    private static void StyleBox(IXLRange range) =>
        range.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin)
            .Border.SetOutsideBorderColor(XLColor.FromHtml(Border)).Border.SetInsideBorderColor(XLColor.FromHtml(Border));

    private static void SetScore(IXLCell cell, decimal? value)
    {
        if (value is { } v)
        {
            cell.Value = v;
            cell.Style.NumberFormat.Format = ScoreFormat;
        }
        else
        {
            cell.Value = "—";
        }

        cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
    }

    private static void WriteSummaryLine(IXLWorksheet sheet, int row, string label, decimal? value, bool strong)
    {
        sheet.Cell(row, 3).Value = label;
        sheet.Cell(row, 3).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
        SetScore(sheet.Cell(row, 4), value);
        var range = sheet.Range(row, 1, row, 4);
        range.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml(TealSoft));
        if (strong)
        {
            sheet.Cell(row, 4).Style.Font.SetFontColor(XLColor.FromHtml(Teal));
        }
    }

    private static void WriteDetail(IXLWorksheet sheet, HomeworkReportDto report)
    {
        WriteTitle(sheet, report, 4);
        var row = 4;
        for (var i = 0; i < report.Students.Count; i++)
        {
            var s = report.Students[i];
            var info = sheet.Range(row, 1, row, 4).Merge();
            info.Value = $"{i + 1}. {s.FullName} ({s.UserName})";
            info.Style.Font.SetBold().Font.SetFontSize(12).Fill.SetBackgroundColor(XLColor.FromHtml("#F9FAFB"));
            row++;

            sheet.Cell(row, 1).Value = "STT";
            sheet.Cell(row, 2).Value = "Ngày";
            sheet.Cell(row, 3).Value = "Nội dung buổi học";
            sheet.Cell(row, 4).Value = "Điểm BTVN";
            StyleHeader(sheet.Range(row, 1, row, 4));
            var tableTop = row;
            row++;
            if (s.Items.Count == 0)
            {
                var empty = sheet.Range(row, 1, row, 4).Merge();
                empty.Value = "Chưa có điểm BTVN trong tháng";
                empty.Style.Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#98A2B3"));
                row++;
            }

            for (var j = 0; j < s.Items.Count; j++)
            {
                var item = s.Items[j];
                sheet.Cell(row, 1).Value = j + 1;
                sheet.Cell(row, 1).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                sheet.Cell(row, 2).Value = item.SessionDate.ToDateTime(TimeOnly.MinValue);
                sheet.Cell(row, 2).Style.DateFormat.Format = "dd/MM/yyyy";
                sheet.Cell(row, 3).Value = item.Topic ?? string.Empty;
                SetScore(sheet.Cell(row, 4), item.Score);
                row++;
            }

            WriteSummaryLine(sheet, row++, $"ĐTB BTVN: {s.TotalHomework:0.00} / {s.Items.Count} buổi", s.HomeworkAverage, false);
            WriteSummaryLine(sheet, row++, "Điểm cuối tháng (giáo viên nhập)", s.FinalScore, false);
            WriteSummaryLine(sheet, row, "Tổng kết = (ĐTB BTVN + điểm cuối tháng) ÷ 2", s.Total, true);
            StyleBox(sheet.Range(tableTop, 1, row, 4));
            row += 2;
        }

        sheet.Column(1).Width = 7;
        sheet.Column(2).Width = 14;
        sheet.Column(3).Width = 55;
        sheet.Column(4).Width = 14;
    }

    private static void WriteSummary(IXLWorksheet sheet, HomeworkReportDto report)
    {
        WriteTitle(sheet, report, 7);
        const int header = 4;
        string[] headers = ["Hạng", "Họ và tên", "Tên đăng nhập", "Số buổi có điểm", "ĐTB BTVN", "Điểm cuối tháng", "Tổng kết"];
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Cell(header, c + 1).Value = headers[c];
        }

        StyleHeader(sheet.Range(header, 1, header, headers.Length));
        for (var i = 0; i < report.Students.Count; i++)
        {
            var s = report.Students[i];
            var row = header + 1 + i;
            sheet.Cell(row, 1).Value = i + 1;
            sheet.Cell(row, 1).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            sheet.Cell(row, 2).Value = s.FullName;
            sheet.Cell(row, 3).Value = s.UserName;
            sheet.Cell(row, 4).Value = s.Items.Count;
            sheet.Cell(row, 4).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            SetScore(sheet.Cell(row, 5), s.HomeworkAverage);
            SetScore(sheet.Cell(row, 6), s.FinalScore);
            SetScore(sheet.Cell(row, 7), s.Total);
            sheet.Cell(row, 7).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Teal));
        }

        StyleBox(sheet.Range(header, 1, header + Math.Max(report.Students.Count, 1), headers.Length));
        sheet.Columns(1, headers.Length).AdjustToContents(header, header + Math.Min(report.Students.Count, 200));
        sheet.SheetView.FreezeRows(header);
    }
}
