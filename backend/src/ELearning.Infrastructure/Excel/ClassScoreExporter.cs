using ClosedXML.Excel;
using ELearning.Application.Classes;

namespace ELearning.Infrastructure.Excel;

/// <summary>
/// Xuất báo cáo điểm trung bình tháng của lớp ra .xlsx: sheet "Chi tiết" (mỗi học sinh một khối: thông tin, bảng ngày / đề / điểm,
/// dòng tổng kết) và sheet "Xếp hạng" (mỗi học sinh một dòng, ĐTB cao → thấp).
/// </summary>
internal sealed class ClassScoreExporter : IClassScoreExporter
{
    private const string Teal = "#0F766E";
    private const string TealSoft = "#F0FDFA";
    private const string Border = "#EAECF0";
    private const string ScoreFormat = "0.00";

    public byte[] Export(ClassScoreReportDto report)
    {
        using var workbook = new XLWorkbook();
        WriteDetail(workbook.Worksheets.Add("Chi tiết"), report);
        WriteRanking(workbook.Worksheets.Add("Xếp hạng"), report);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteTitle(IXLWorksheet sheet, ClassScoreReportDto report, int lastColumn)
    {
        var title = sheet.Range(1, 1, 1, lastColumn).Merge();
        title.Value = $"BÁO CÁO ĐIỂM TRUNG BÌNH LỚP {report.ClassroomCode} — {report.ClassroomName}".ToUpperInvariant();
        title.Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(XLColor.FromHtml(Teal));
        var month = sheet.Range(2, 1, 2, lastColumn).Merge();
        month.Value = $"Tháng {report.Month:00}/{report.Year}"
            + (report.ClassAverage10 is { } avg ? $" — ĐTB cả lớp: {avg:0.00} (thang 10)" : string.Empty);
        month.Style.Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#475467"));
    }

    private static void StyleHeader(IXLRange range)
    {
        range.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Teal))
            .Fill.SetBackgroundColor(XLColor.FromHtml(TealSoft))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
    }

    private static void StyleBox(IXLRange range)
    {
        range.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin)
            .Border.SetOutsideBorderColor(XLColor.FromHtml(Border)).Border.SetInsideBorderColor(XLColor.FromHtml(Border));
    }

    private static void WriteDetail(IXLWorksheet sheet, ClassScoreReportDto report)
    {
        WriteTitle(sheet, report, 4);
        var row = 4;
        for (var i = 0; i < report.Students.Count; i++)
        {
            var s = report.Students[i];

            // Thông tin học sinh
            var info = sheet.Range(row, 1, row, 4).Merge();
            info.Value = $"{i + 1}. {s.FullName} ({s.UserName})";
            info.Style.Font.SetBold().Font.SetFontSize(12).Fill.SetBackgroundColor(XLColor.FromHtml("#F9FAFB"));
            row++;

            // Bảng ngày / đề thi / điểm
            sheet.Cell(row, 1).Value = "STT";
            sheet.Cell(row, 2).Value = "Ngày làm";
            sheet.Cell(row, 3).Value = "Đề thi đã làm";
            sheet.Cell(row, 4).Value = "Điểm (thang 10)";
            StyleHeader(sheet.Range(row, 1, row, 4));
            var tableTop = row;
            row++;
            if (s.Items.Count == 0)
            {
                var empty = sheet.Range(row, 1, row, 4).Merge();
                empty.Value = "Chưa làm đề nào trong tháng";
                empty.Style.Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#98A2B3"));
                row++;
            }

            for (var j = 0; j < s.Items.Count; j++)
            {
                var item = s.Items[j];
                sheet.Cell(row, 1).Value = j + 1;
                sheet.Cell(row, 2).Value = item.SubmittedDate.ToDateTime(TimeOnly.MinValue);
                sheet.Cell(row, 2).Style.DateFormat.Format = "dd/MM/yyyy";
                sheet.Cell(row, 3).Value = $"{item.ExamName} ({item.ExamCode})";
                if (item.PendingManual)
                {
                    sheet.Cell(row, 4).Value = "Chờ chấm";
                    sheet.Cell(row, 4).Style.Font.SetFontColor(XLColor.FromHtml("#B45309"));
                }
                else
                {
                    sheet.Cell(row, 4).Value = item.Score10;
                    sheet.Cell(row, 4).Style.NumberFormat.Format = ScoreFormat;
                }

                sheet.Cell(row, 1).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                sheet.Cell(row, 4).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                row++;
            }

            // Tổng kết: tổng điểm / số bài = điểm trung bình
            sheet.Cell(row, 3).Value = $"Tổng kết: {s.TotalScore10:0.00} / {s.CountedExams} bài";
            sheet.Cell(row, 3).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
            sheet.Cell(row, 4).Value = s.Average10 is { } avg ? avg : "—";
            if (s.Average10 is not null)
            {
                sheet.Cell(row, 4).Style.NumberFormat.Format = ScoreFormat;
            }

            var summary = sheet.Range(row, 1, row, 4);
            summary.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml(TealSoft));
            sheet.Cell(row, 4).Style.Font.SetFontColor(XLColor.FromHtml(Teal)).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            StyleBox(sheet.Range(tableTop, 1, row, 4));
            row += 2;
        }

        sheet.Column(1).Width = 7;
        sheet.Column(2).Width = 14;
        sheet.Column(3).Width = 55;
        sheet.Column(4).Width = 18;
    }

    private static void WriteRanking(IXLWorksheet sheet, ClassScoreReportDto report)
    {
        WriteTitle(sheet, report, 6);
        const int header = 4;
        string[] headers = ["Hạng", "Họ và tên", "Tên đăng nhập", "Số bài tính điểm", "Tổng điểm", "Điểm trung bình"];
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
            sheet.Cell(row, 2).Value = s.FullName;
            sheet.Cell(row, 3).Value = s.UserName;
            sheet.Cell(row, 4).Value = s.CountedExams;
            sheet.Cell(row, 5).Value = s.TotalScore10;
            sheet.Cell(row, 5).Style.NumberFormat.Format = ScoreFormat;
            sheet.Cell(row, 6).Value = s.Average10 is { } avg ? avg : "—";
            sheet.Cell(row, 6).Style.NumberFormat.Format = ScoreFormat;
            sheet.Cell(row, 6).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Teal));
            foreach (var c in new[] { 1, 4, 5, 6 })
            {
                sheet.Cell(row, c).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }
        }

        StyleBox(sheet.Range(header, 1, header + Math.Max(report.Students.Count, 1), headers.Length));
        sheet.Columns(1, headers.Length).AdjustToContents(header, header + Math.Min(report.Students.Count, 200));
        sheet.SheetView.FreezeRows(header);
    }
}
