using System.Globalization;
using ClosedXML.Excel;
using ELearning.Application.Attendance;

namespace ELearning.Infrastructure.Excel;

/// <summary>
/// Xuất bảng tổng hợp điểm tháng của lớp ra .xlsx, cùng bố cục với giao diện: Hạng | Học sinh | điểm BTVN từng buổi (B1, B2, …;
/// KP = không nộp) | TB BTVN (1) | KT tháng (2) | TB tháng ((1)+(2))/2 | Xếp loại.
/// </summary>
internal sealed class HomeworkReportExporter : IHomeworkReportExporter
{
    private const string Navy = "#1E2A78";
    private const string NavyDark = "#151E5C";
    private const string Border = "#E4E7EC";
    private const string ScoreFormat = "0.00";

    public byte[] Export(HomeworkReportDto report)
    {
        using var workbook = new XLWorkbook();
        Write(workbook.Worksheets.Add("Tổng hợp"), report);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static string GradeLabel(string grade) => grade switch
    {
        HomeworkGrades.Excellent => "Xuất sắc",
        HomeworkGrades.Good => "Khá",
        HomeworkGrades.Pass => "Đạt",
        HomeworkGrades.Weak => "Cần cố gắng",
        _ => "Chờ KT",
    };

    private static string GradeColor(string grade) => grade switch
    {
        HomeworkGrades.Excellent => "#047857",
        HomeworkGrades.Good => "#3730A3",
        HomeworkGrades.Pass => "#B45309",
        HomeworkGrades.Weak => "#B42318",
        _ => "#667085",
    };

    /// <summary>Nền ô điểm buổi: ≥ 8,5 xanh lá, ≥ 7 xanh dương, còn lại vàng; KP hồng.</summary>
    private static (string Bg, string Fg) ScoreTone(decimal? score) => score switch
    {
        null => ("#FEE4E2", "#B42318"),
        >= 8.5m => ("#DCFCE7", "#047857"),
        >= 7m => ("#E0E7FF", "#3730A3"),
        _ => ("#FEF3C7", "#92400E"),
    };

    private static void Write(IXLWorksheet sheet, HomeworkReportDto report)
    {
        var n = report.Sessions.Count;
        var colTb = 3 + n;
        var lastCol = colTb + 3;

        var title = sheet.Range(1, 1, 1, lastCol).Merge();
        title.Value = $"BÁO CÁO TỔNG HỢP ĐIỂM LỚP {report.ClassroomName}".ToUpperInvariant();
        title.Style.Font.SetBold().Font.SetFontSize(16).Font.SetFontColor(XLColor.FromHtml("#101828"));
        var done = report.Students.Count(s => s.FinalScore is not null);
        var teacher = report.TeacherName is null ? string.Empty
            : $" • GV: {report.TeacherName}" + (report.TeacherUserName is null ? string.Empty : $" ({report.TeacherUserName})");
        var sub = sheet.Range(2, 1, 2, lastCol).Merge();
        sub.Value = $"Tháng {report.Month:00}/{report.Year}{teacher} • Hoàn thành KT: {done}/{report.Students.Count} HS";
        sub.Style.Font.SetFontColor(XLColor.FromHtml("#475467"));
        var counts = new[] { HomeworkGrades.Excellent, HomeworkGrades.Good, HomeworkGrades.Pass, HomeworkGrades.Weak, HomeworkGrades.Pending }
            .Select(g => $"{GradeLabel(g)}: {report.Students.Count(s => s.Grade == g)}");
        var summary = sheet.Range(3, 1, 3, lastCol).Merge();
        summary.Value = string.Join("   •   ", counts);
        summary.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#344054"));

        // Tiêu đề 2 tầng
        const int h1 = 5;
        const int h2 = 6;
        sheet.Range(h1, 1, h2, 1).Merge().Value = "HẠNG";
        sheet.Range(h1, 2, h2, 2).Merge().Value = "HỌC SINH";
        if (n > 0)
        {
            sheet.Range(h1, 3, h1, 2 + n).Merge().Value = "ĐIỂM BTVN TỪNG BUỔI (BÁO CÁO NGÀY)";
        }

        sheet.Range(h1, colTb, h1, lastCol).Merge().Value = "TỔNG HỢP CUỐI THÁNG";
        for (var i = 0; i < n; i++)
        {
            sheet.Cell(h2, 3 + i).Value = $"B{i + 1}\n{report.Sessions[i].SessionDate.ToString("dd/MM", CultureInfo.InvariantCulture)}";
        }

        sheet.Cell(h2, colTb).Value = "TB BTVN\n(1)";
        sheet.Cell(h2, colTb + 1).Value = "KT Tháng\n(2)";
        sheet.Cell(h2, colTb + 2).Value = "TB Tháng\n((1)+(2))/2";
        sheet.Cell(h2, colTb + 3).Value = "Xếp loại";
        var header = sheet.Range(h1, 1, h2, lastCol);
        header.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml(Navy))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center)
            .Alignment.SetWrapText();
        sheet.Range(h1, colTb, h2, lastCol).Style.Fill.SetBackgroundColor(XLColor.FromHtml(NavyDark));
        sheet.Row(h2).Height = 32;

        for (var r = 0; r < report.Students.Count; r++)
        {
            var s = report.Students[r];
            var row = h2 + 1 + r;
            sheet.Cell(row, 1).Value = s.Rank;
            var contact = string.Join(" - ", new[] { s.ParentName, s.ParentPhone }.Where(x => !string.IsNullOrWhiteSpace(x)));
            sheet.Cell(row, 2).Value = $"{s.FullName}\nNộp {s.SubmittedCount}/{n} buổi" + (contact.Length > 0 ? $" • {contact}" : string.Empty);
            sheet.Cell(row, 2).Style.Alignment.SetWrapText();
            for (var i = 0; i < n; i++)
            {
                var cell = sheet.Cell(row, 3 + i);
                var score = s.Scores[i];
                if (score is { } v)
                {
                    cell.Value = v;
                    cell.Style.NumberFormat.Format = "0.##";
                }
                else
                {
                    cell.Value = "KP";
                }

                var (bg, fg) = ScoreTone(score);
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml(bg)).Font.SetFontColor(XLColor.FromHtml(fg)).Font.SetBold();
            }

            SetScore(sheet.Cell(row, colTb), s.HomeworkAverage);
            SetScore(sheet.Cell(row, colTb + 1), s.FinalScore);
            SetScore(sheet.Cell(row, colTb + 2), s.Total);
            sheet.Cell(row, colTb + 2).Style.Font.SetFontSize(12);
            sheet.Cell(row, colTb + 3).Value = GradeLabel(s.Grade);
            var color = XLColor.FromHtml(GradeColor(s.Grade));
            sheet.Cell(row, colTb + 2).Style.Font.SetFontColor(color);
            sheet.Cell(row, colTb + 3).Style.Font.SetBold().Font.SetFontColor(color);
            if (s.Rank <= 3 && s.Total is not null)
            {
                sheet.Range(row, 1, row, 2).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FEFCE8"));
            }
        }

        var body = sheet.Range(h2 + 1, 1, h2 + Math.Max(report.Students.Count, 1), lastCol);
        body.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        sheet.Range(h2 + 1, 1, h2 + Math.Max(report.Students.Count, 1), 1).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        sheet.Range(h2 + 1, 3, h2 + Math.Max(report.Students.Count, 1), lastCol).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        var all = sheet.Range(h1, 1, h2 + Math.Max(report.Students.Count, 1), lastCol);
        all.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin)
            .Border.SetOutsideBorderColor(XLColor.FromHtml(Border)).Border.SetInsideBorderColor(XLColor.FromHtml(Border));

        sheet.Column(1).Width = 7;
        sheet.Column(2).Width = 42;
        for (var i = 0; i < n; i++)
        {
            sheet.Column(3 + i).Width = 8;
        }

        sheet.Column(colTb).Width = 11;
        sheet.Column(colTb + 1).Width = 11;
        sheet.Column(colTb + 2).Width = 13;
        sheet.Column(colTb + 3).Width = 14;
        sheet.SheetView.Freeze(h2, 2);
    }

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

        cell.Style.Font.SetBold();
    }
}
