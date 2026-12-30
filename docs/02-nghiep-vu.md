# 02 — Nghiệp vụ

## 1. Loại câu hỏi

Có 5 loại: 4 loại của MVP và `ESSAY` (tự luận, chấm tay — mục 2.3) thêm sau. Mọi loại dùng chung một bảng; không tạo bảng riêng cho từng loại.

| `QuestionType` | Mô tả | Lưu đáp án đúng |
|---|---|---|
| `SINGLE_CHOICE` | Chọn 1 | `IsCorrect` trên option |
| `MULTIPLE_CHOICE` | Chọn nhiều | `IsCorrect` trên option |
| `TRUE_FALSE` | Đúng / Sai | `IsCorrect` trên option |
| `FILL_IN` | Điền đáp án | `AcceptedAnswers` (TEXT) hoặc `CorrectAnswerNumber` (NUMBER) |
| `ESSAY` | Tự luận | Không có đáp án; `Explanation` là đáp án mẫu / hướng dẫn chấm |

Với `FILL_IN`, trường `AnswerDataType` nhận `TEXT` hoặc `NUMBER`.

### 1.1 Quy tắc hợp lệ

| Loại | Quy tắc |
|---|---|
| `SINGLE_CHOICE` | 2–10 option (khuyến nghị 4); đúng **1** option đúng |
| `MULTIPLE_CHOICE` | 2–10 option; **≥ 1** option đúng |
| `TRUE_FALSE` | **Nhiều mệnh đề:** 1–6 mệnh đề mã `A`…`F`, mỗi mệnh đề có `IsCorrect` (Đúng / Sai). **Kiểu cũ:** đúng 2 option mã `TRUE` và `FALSE`, đúng 1 option đúng |
| `FILL_IN` + `TEXT` | Không có option; **≥ 1** đáp án chấp nhận; tối đa 20 |
| `FILL_IN` + `NUMBER` | Không có option; bắt buộc `CorrectAnswerNumber`; `NumericTolerance ≥ 0` |

**Quy tắc chung:**
- `OptionCode` là chữ cái in hoa `A`–`J` (hoặc `TRUE` / `FALSE`), duy nhất trong một câu.
- Nội dung câu hỏi: 1–10.000 ký tự. Nội dung option: 1–2.000 ký tự.
- Câu trong ngân hàng **không có điểm**; điểm là của câu trong đề (D-82, mục 4.4).
- `Code` của câu hỏi là duy nhất trong các câu đang tồn tại, kể cả câu đã tắt; mã của câu đã xóa cứng dùng lại được (mục 10). Nếu để trống, hệ thống tự sinh `Q000123`.

### 1.2 Nội dung câu hỏi (D-17)

- **Gợi ý (`TheoryBasis`, D-48; trước D-62 giao diện gọi là "Cơ sở lý thuyết"):** lý thuyết / định lý / công thức áp dụng cho câu, không bắt buộc, cùng định dạng và giới hạn độ dài với `Explanation`, dùng được ảnh (mục 1.4). Học viên **chỉ thấy ở đề luyện** (`PRACTICE`, D-58), trong khung nổi bật: lúc đang làm bài thì bấm mở từng câu (D-63), khi xem lại bài thì theo cùng chính sách với `Explanation` (mục `ReviewPolicy`); đề tính điểm (`GRADED`) không trả về kể cả khi được xem lại. Màn hình quản trị luôn thấy.

- `ContentFormat`: `PLAIN` hoặc `MARKDOWN`.
- Markdown được hỗ trợ: đoạn văn, xuống dòng, **đậm**, *nghiêng*, `inline code`, code block có ngôn ngữ, danh sách, bảng.
- **HTML thô bị vô hiệu hóa** khi render (không bật `rehype-raw`). Liên kết chỉ nhận `http`/`https`. Ảnh chỉ nhận ảnh đã tải lên hệ thống, cú pháp `![mô tả](media:<id>)` (mục 1.4); ảnh ngoài (`http…`) không hiển thị.
- Lý do: đề demo là "C# Basic", cần hiển thị code nhiều dòng; plain text không đủ.

### 1.3 Import câu hỏi từ Excel (sau MVP, đã làm)

- File `.xlsx` tối đa 5 MB, tối đa 1.000 câu mỗi lần. Đọc sheet `CauHoi` (không có thì sheet đầu tiên). Cột được nhận theo **tiêu đề**, không theo vị trí.
- File mẫu (`GET /api/questions/import/template`) có sẵn sheet hướng dẫn và danh sách mã danh mục đang hoạt động.
- Cột: `Mã`, `Danh mục` (mã), `Loại`, `Định dạng`, `Nội dung`, `Lựa chọn A` … `Lựa chọn J`, `Đáp án đúng`, `Kiểu đáp án`, `Đáp án chấp nhận` (cách nhau bởi `|` hoặc xuống dòng), `Đáp án số`, `Sai số`, `Phân biệt hoa thường`, `Bỏ qua dấu`, `Giải thích`, `Gợi ý` (không bắt buộc, D-48; file cũ ghi cột `Cơ sở lý thuyết` vẫn nhận, D-62), `Độ khó`, `Tag`, `Chấm từng phần`.
- Không có cột điểm (D-82). File theo mẫu cũ còn cột `Điểm` vẫn nhập được, giá trị cột đó bị bỏ qua.
- `Loại` nhận mã enum hoặc tên tiếng Việt. Đúng / Sai nhận `Đúng` / `Sai` / `TRUE` / `FALSE`. Số nhận dấu phẩy hoặc dấu chấm thập phân. Định dạng mặc định là `MARKDOWN`.
- Mỗi dòng đi qua **đúng validator và domain của chức năng tạo câu hỏi**. Không có quy tắc hợp lệ riêng cho import.
- Kiểm tra thêm: danh mục phải tồn tại và đang hoạt động; mã câu không trùng câu đã có và không trùng nhau trong file; lựa chọn phải liên tục từ A.
- **Tất cả hoặc không:** có một dòng lỗi thì không câu nào được tạo, kết quả trả lỗi theo từng dòng (số dòng Excel + tên cột). `dryRun=true` chỉ kiểm tra.
- Import thành công ghi một audit `QUESTIONS_IMPORTED` (số câu và danh sách mã).
- Bản kiểm tra báo thêm dòng giống câu đã có trong kho hoặc giống dòng đứng trước trong file (mục 1.7). Đây là cảnh báo, không phải lỗi: vẫn nhập được.


### 1.4 Ảnh trong câu hỏi (sau MVP, đã làm, D-27)

- Dùng được ở **đề bài, nội dung lựa chọn và giải thích** (đề bài phải là Markdown; chèn ảnh vào đề PLAIN thì trình soạn tự bật Markdown).
- Admin bấm "Chèn ảnh" → chọn PNG / JPEG / GIF / WebP tối đa 2 MB (kiểm tra ngay trên trình duyệt) → ảnh **được tải lên server ngay** (lưu thành file trong thư mục ảnh `Media:RootPath`, theo SHA-256) và nội dung được chèn `![tên file](media:<id>)`. Riêng trang nhập đề từ file giữ ảnh trên máy với mã tạm `media:pending-…`, chỉ tải lên khi bấm nhập (mục 1.5). Sửa phần mô tả trong ngoặc vuông để có văn bản thay thế cho trình đọc màn hình.
- **Ảnh bất biến:** không sửa, không xóa (D-16). Thay ảnh = tải ảnh mới và sửa nội dung. Nhờ vậy version đã publish (snapshot giữ chuỗi `media:<id>`) luôn hiển thị đúng ảnh lúc publish (D-01). Cùng một file tải lên nhiều lần chỉ lưu một bản.
- Lưu hoặc import câu hỏi có `media:<id>` không tồn tại → lỗi `MEDIA_NOT_FOUND`.
- **Ảnh không làm lộ đáp án:** học viên chỉ nhận URL của ảnh nằm trong các trường được trả về. Khi đang thi chỉ có ảnh của đề và lựa chọn; ảnh của giải thích chỉ có khi `ReviewPolicy` cho xem lại.

### 1.5 Nhập đề từ file Markdown (sau MVP, đã làm, D-29)

- **Luồng:** đề Word / PDF / ảnh chụp → người dùng nhờ AI bất kỳ (Claude, ChatGPT, Gemini…) chuyển sang file `.md` theo
  prompt `frontend/elearning-web/public/huong-dan/prompt-chuyen-de-thi.md` (tải ở màn hình nhập) → **Ngân hàng câu hỏi →
  Nhập đề từ file** → hệ thống đọc, kiểm tra, hiển thị xem trước đúng như học viên thấy → bấm nhập.
  Hệ thống **không** gọi AI: chỉ đọc định dạng chặt chẽ bằng quy tắc cố định, cùng file luôn ra cùng kết quả.
- **Định dạng `elearning-exam/1`** (đặc tả đầy đủ trong prompt; đề mẫu: `public/huong-dan/de-goc-mau.docx` (đề Word thật: lời giải dưới từng câu, `[MĐ1]`–`[MĐ4]`, Đúng/Sai dạng bảng, MathType, 20 hình) và `mau-de-thi.md` chuyển đủ 22 câu từ đề đó; nút "Tải đề mẫu" ở trang Nhập đề tải `de-thi-mau.zip` gồm cả hai để thử nhập 2 bước — test đơn vị bắt file nén khớp hai file và mọi hình trong `.md` lấy được từ file Word):
  - Mỗi trường là một dòng `@tên: giá trị` sát lề trái; các dòng tiếp theo nối vào trường đang mở (nội dung nhiều dòng,
    Markdown, LaTeX, bảng, ảnh không cần escape). Dòng nội dung bắt đầu bằng `@` viết `@@`.
  - Đầu file: `@format: elearning-exam/1` (bắt buộc), `@title`, `@code`, `@duration` (phút), `@category` (mã danh mục),
    `@instructions`, `@description`.
  - `@part` mở một phần, có thể khai mặc định `@type` / `@score` / `@difficulty` / `@tags` / `@topic` cho các câu trong phần.
  - Mỗi câu: `@question`, `@type` (`SINGLE_CHOICE`, `MULTIPLE_CHOICE`, `TRUE_FALSE`, `NUMBER`, `TEXT`, `ESSAY`), `@score`,
    `@content`, `@option A..J` / `@statement a..f`, `@answer` (`B`; `A, C`; `a=Đ, b=S…`; số; `chữ | chữ`), `@tolerance`,
    `@ignore_accent`, `@case_sensitive`, `@partial`, `@explanation`, `@theory` (gợi ý, D-48), `@difficulty`, `@tags`, `@topic` (mã chuyên đề của câu, D-69), `@code`.
  - `@score` là điểm của câu **trong đề**, không ghi vào ngân hàng (D-82): từ 0,01 đến 100, tối đa 2 chữ số thập phân, dấu phẩy hoặc dấu chấm. Không ghi hoặc để trống thì câu vào đề ở trạng thái chưa có điểm (mục 4.4). Ghi sai → `SCORE_INVALID` kèm số dòng.
  - `@topic` chỉ đọc, không kiểm tra ở backend: kết quả xem trước trả `topicCode` cho từng câu; ở kiểu **Import đề thi** giao diện tự chọn sẵn chuyên đề có mã đó (không phân biệt hoa thường, chỉ chuyên đề lá) một lần cho mỗi file, người dùng vẫn đổi được. Mã không khớp → cảnh báo, câu để "Chưa phân loại". Prompt AI (mục B5c) ghi `@topic` / `@difficulty` từ bảng phân dạng người dùng gửi.
  - `NUMBER` / `TEXT` tạo câu `FILL_IN` kiểu số / chữ. Mọi câu nhập có `ContentFormat = MARKDOWN`.
- **Không đoán:** trường lạ, thiếu trường, lựa chọn không liên tục, đáp án không khớp lựa chọn / thiếu ý, `@answer: ?`,
  chữ nằm ngoài trường… đều là lỗi kèm **số dòng**. Rào ```markdown … ``` bao cả file (chép từ khung chat AI) được bỏ qua.
- **Chặn lỗi hay gặp khi AI chuyển đề** (file đúng cú pháp nhưng nội dung chưa dùng được):
  - `CONTENT_UNREADABLE`: còn `[?]` (prompt yêu cầu AI ghi ở chỗ không đọc được) hoặc ghi chú kiểu
    "[… không trích xuất được]" trong nội dung / lựa chọn / ý / đáp án / lời giải.
  - `FIGURE_MISSING`: nội dung câu nói "như hình", "hình vẽ", "hình bên"… mà câu không có dòng ảnh.
  - `AI_NOTES_INCLUDED`: mục "Ghi chú", dòng `eof` của AI bị chép vào file (nếu không chặn sẽ nối vào lời giải câu cuối);
    `AI_RESPONSE_INCOMPLETE`: còn dòng "TIẾP TỤC Ở PHẦN SAU" (đề chưa chuyển hết).
- **Mỗi lần nhập thật tạo một ngân hàng nhỏ** gồm các câu của file (mục 1.6).
- **Kiểm tra giống import Excel (mục 1.3):** mỗi câu qua đúng validator và domain của chức năng tạo câu hỏi; **tất cả hoặc không**; audit `QUESTIONS_IMPORTED` (`Source = MARKDOWN`). Tối đa 500 câu, khoảng 2 MB văn bản.
- **Sửa lúc xem trước:** mỗi câu có ô **mức độ** (Mức 1 / 2 / 3 / 4 / chưa đặt; ghi vào file là `@difficulty: 1` … `4`) và nút **sửa** mở đúng đoạn văn bản
  của câu trong file `.md`; có thêm "đặt độ khó cho tất cả câu". Mọi thay đổi sửa thẳng vào nội dung file (dòng
  `@difficulty` riêng của câu, hoặc thay cả khối câu) rồi server kiểm tra lại cả file như lúc mới chọn — không có
  đường nhập nào bỏ qua kiểm tra. Bỏ độ khó riêng thì câu theo mặc định của `@part` (nếu có). Tải được file `.md` đã sửa.
- **Kiểu import (D-56, thay phần chọn chuyên đề trong hộp thoại của D-53):** trước khi nhập chọn **Import chuyên đề** (cả file một chuyên đề, bắt buộc chọn trên trang) hoặc **Import đề thi** (giữa kỳ, cuối kỳ…: mỗi câu chọn chuyên đề riêng ở phần xem trước, có ô đặt chung cho tất cả câu; câu không chọn vào "Chưa phân loại").
- **Hộp thoại Import có ba lựa chọn (D-81, thay ô "Tạo đề thi" của D-53 / D-56):** *Chỉ nhập vào kho* (mặc định của Import chuyên đề), *Tạo đề gồm tất cả câu* (mặc định của Import đề thi), *Tạo đề bốc ngẫu nhiên từ file này* (mục 1.6).
- **Câu chưa phân loại (D-53):** API nhập thật không bắt buộc chuyên đề. Câu không có chuyên đề vào mục **"Chưa phân loại"** của ngân hàng câu hỏi (`CategoryId` trống, mã tự sinh `Q000123`; độ khó chưa đặt vẫn nhập được), lọc bằng `uncategorized=true` để phân loại sau. Có chuyên đề thì mã sinh theo chuyên đề và kiểm tra `CATEGORY_HAS_CHILDREN`. Bản kiểm tra (dryRun) dùng `@category` nếu có.
- **Mã câu hỏi sinh theo chuyên đề:** `<mã chuyên đề>-<mức độ 2 số>-<số thứ tự 6 số>`, ví dụ chuyên đề `12.HS` →
  `12.HS-01-000001`. Mức độ trống → `00`. Số thứ tự **đếm chung cả chuyên đề**, nối tiếp số lớn nhất đã có (không trùng;
  khóa `pg_advisory_xact_lock` theo chuyên đề khi nhập song song). Ký tự ngoài `A-Z a-z 0-9 . _ -` trong mã chuyên đề (`#`, `+`)
  đổi thành `_`. `@code` của từng câu trong file bị bỏ qua.
- **Ảnh:** đề ghi `![mô tả](ten-file.png)`; người dùng chọn các file ảnh cùng tên ở màn hình nhập. Ảnh chỉ được tải lên
  (D-27) khi bấm nhập, rồi tên file được thay bằng `media:<id>`. Thiếu ảnh hoặc ảnh từ trang ngoài (`http…`) thì không nhập được.
- **Cắt hình từ đề PDF (D-50):** ở bước chọn hình, chọn file PDF (tối đa 50 MB) → hộp thoại hiện từng trang và danh sách hình file `.md` cần (kèm số câu, đã có / còn thiếu). Chọn hình, kéo chuột hoặc ngón tay khoanh vùng, lưu: ảnh PNG rộng tối đa 1.200 px (quá 2 MB thì JPEG) mang đúng tên trong `.md`, tự chuyển sang hình thiếu kế tiếp; khoanh lại thì thay ảnh cũ. File PDF chỉ đọc trên máy, không tải lên server.
- **Lấy hình từ file Word gốc (không AI):** người dùng chọn file `.docx` gốc ở bước chọn ảnh; server đọc file (không lưu),
  lấy các hình vẽ (ảnh DrawingML / VML, **bỏ** ảnh xem trước của công thức MathType) theo thứ tự trong đề và đặt tên theo
  vị trí: phần từ dòng "PHẦN I/II/…" (I → 1; chưa có dòng phần → 1), câu từ dòng "Câu 3." / "Bài 3:" hoặc từ số Word
  **tự đánh** có mẫu "Câu %1:" (đếm như Word in ra: đánh tiếp qua các phần, theo `startOverride` nếu có) →
  `hinh-p<phần>-c<câu>.png`, hình thứ hai trở đi của câu thêm `-2`, `-3` — kể cả hình trong "Lời giải" ngay dưới câu,
  đếm tiếp theo thứ tự xuất hiện; hình trước câu đầu của phần → `hinh-p<phần>-chung.png`. Dừng ở tiêu đề viết hoa
  "BẢNG ĐÁP ÁN" / "LỜI GIẢI" / "HƯỚNG DẪN GIẢI" (phần lời giải gom cuối đề, đánh số lại từ câu 1) để hình không bị đặt
  nhầm tên; cùng một hình xuất hiện lại chỉ lấy một lần. Prompt yêu cầu AI đặt tên ảnh đúng quy ước này nên hai bên
  khớp nhau. Ảnh ghép theo tên **bỏ đuôi** (`.md` ghi `hinh-p1-c3.png`, hình trong Word là `.jpg` vẫn khớp). AI hay
  lệch số câu (đánh lại từ 1 mỗi phần: `hinh-p2-c2` trong khi Word in "Câu 14", hoặc ngược lại) hay lệch số thứ tự hình
  (`-2`), nên dòng ảnh không khớp tên được ghép tiếp theo **vị trí câu** trong file (thứ tự câu trong phần / trong cả
  file) rồi theo ảnh chưa dùng **của đúng câu đó**; không bao giờ lấy ảnh của câu khác. Còn dòng ảnh thiếu (AI gán
  hình cho nhầm câu) thì mục "Thiếu ảnh" ghi câu / dòng của từng dòng ảnh và hiện các hình **chưa dùng** để người dùng
  bấm chọn; chọn xong sửa thẳng tên ảnh trong file `.md` (tải được "file đã sửa") rồi kiểm tra lại — hệ thống không tự
  đoán hình của câu khác. **Đối chiếu công thức với file Word:** khi đã chọn file Word ở bước 2, SClass đọc công thức
  của file Word (MathType và công thức Word, như `docx-for-ai`) và so từng công thức trong phần đề (nội dung, phương án,
  ý; bỏ `@answer`, lời giải chỉ tham khảo) của file `.md` sau khi chuẩn hóa cách viết (`\vec` ↔ `\overrightarrow`,
  `\dfrac` ↔ `\frac`, `\triangle` ↔ `\Delta`, dấu cách, `array` ↔ `cases`…; bỏ công thức chỉ là tên điểm như `$ABC$`).
  Câu có công thức không có trong Word (AI tự bịa, thường do gửi thẳng `.docx` có MathType) được **đánh dấu đỏ ngay tại
  câu**, kèm các công thức lệch, **đề gốc của câu đó lấy từ Word** và nút "Sửa câu này theo đề gốc" (sửa thẳng trên
  trang xem trước, lưu là kiểm tra lại). Đầu trang có nhãn "N câu có công thức khác file Word" / "Công thức khớp file
  Word"; không chặn nhập. Đề gốc từng câu cắt theo dòng "Câu N:" của Word, ghép theo thứ tự câu. Đo trên đề mẫu: file
  AI chép đúng khớp 96–100% công thức phần đề, file AI bịa chỉ 37–45%. Hình WMF /
  EMF (trình duyệt không hiển thị) hoặc lớn hơn `Media:MaxBytes` được liệt kê để cắt tay. Giao diện cảnh báo hình có
  trong Word mà file `.md` không dùng (câu có thể thiếu hình). Ảnh người dùng tự chọn cùng tên được ưu tiên hơn ảnh
  lấy từ Word.
- **Chuyển đề Word cho AI** (nút trên trang Nhập đề; `POST …/docx-for-ai`): AI không đọc được công thức MathType
  trong `.docx` và hay tự bịa công thức khớp đáp án, nên SClass tự đổi file Word thành `<tên>-cho-AI.md` — chữ theo đúng
  thứ tự, số câu / nhãn Word tự đánh được in ra, công thức MathType (giải MTEF trong đối tượng OLE) và công thức Word
  (OMML) thành LaTeX, công thức không giải được ghi `[?]`, bảng thành dòng `| … |`, hình thành dòng ảnh đặt tên **giống
  hệt** lúc lấy hình ở bước 2. Giáo viên gửi file này (hoặc PDF) cho AI kèm prompt, không gửi thẳng `.docx`. Không lưu
  gì trên server.
- **File prompt** (`public/huong-dan/prompt-chuyen-de-thi.md`, nút "Tải prompt & hướng dẫn chi tiết") gồm **phần A** hướng dẫn giáo viên (gửi gì cho AI theo loại file, cách gửi cho mọi AI bằng đính kèm file, đề dài, lưu `.md`, bảng lỗi thường gặp → cách sửa) và **phần B** prompt cho AI (đọc đầu vào theo loại file, dừng khi không đọc được MathType, định dạng, LaTeX chỉ dùng `$` / `$$`, tự kiểm tra, cách trả lời / đề dài).
- **Quyết định (2026-12-10): bảng biểu trong đề nhập là ảnh.** Prompt yêu cầu AI thay mọi bảng biểu (biến thiên, xét dấu, số liệu, tần số…) bằng dòng ảnh, không gõ lại thành bảng Markdown (trừ bảng ý Đúng/Sai, bảng phương án, bảng đáp án, bảng dàn trang). Giới hạn: "Chuyển đề Word cho AI" vẫn ghi bảng thành dòng `| … |` để AI đọc nội dung, và bước lấy hình từ `.docx` không dựng được bảng Table / Shape thành ảnh → giáo viên cắt từ PDF (D-50). Bảng Markdown vẫn hiển thị được ở câu hỏi soạn tay.
- **Tự sửa lệch nhỏ của AI khi đọc file** (chắc chắn đúng, không đoán nội dung): `\( … \)` / `\[ … \]` → `$` / `$$`; dòng trường bị thụt lề; "Câu 1." sót đầu `@content`; nhãn `[MĐ2]`, `(NB)`… sót đầu `@content` → bỏ và dùng làm độ khó khi câu chưa có `@difficulty`; "A." / "a)" chép lại đầu `@option` / `@statement`; đáp án "Chọn C", "(C)", "Đáp án: 2,1" (tiền tố có dấu hai chấm để không cắt nhầm đáp án chữ như "Chọn lọc tự nhiên").
- **Cách trình bày đề hay gặp** (prompt mục B5): nhãn mức độ `[MĐ1]`–`[MĐ4]` / NB / TH / VD / VDC → `@difficulty`
  (MĐ1 → 1, MĐ2 → 2, MĐ3 → 3, MĐ4 → 4; parser cũng nhận thẳng các nhãn này, NB / TH / VD / VDC, và giá trị cũ EASY / MEDIUM / HARD = 1 / 2 / 3); "Lời giải … Chọn C" dưới từng câu →
  `@answer` + `@explanation`; câu Đúng/Sai dạng bảng "Mệnh đề | Đúng | Sai" và bảng đáp án "a) Đúng b) Sai…" (parser
  nhận cả `@answer: a) Đúng b) Sai …` chép nguyên từ đề); "Trả lời: 2,1" → câu `NUMBER`.
- **Tạo đề gồm tất cả câu:** sau khi nhập câu hỏi, giao diện tạo đề theo mặc định D-71 (mọi học viên, 1 lượt, đạt 70%, hiện điểm và
  xem đáp án ngay sau khi nộp), thời lượng theo `@duration` (không có thì 50 phút), thêm các câu theo đúng thứ tự trong file với điểm `@score`; admin kiểm tra rồi publish như thường. Mã đề lấy `@code` của file; file không có `@code` (nhập đề nhanh) hoặc mã sai định dạng thì tự đặt `DE-yyyyMMdd-HHmm`, mã đã trùng đề khác thì thêm hậu tố `-2`, `-3`… (thử tối đa 5 lần) — trước đây trường hợp này báo `CODE_REQUIRED` và chỉ nhập câu hỏi mà không tạo đề.
- **Công thức toán:** nội dung Markdown hiển thị LaTeX trong `$...$` / `$$...$$` bằng KaTeX (mọi nơi dùng `MarkdownView`);
  LaTeX sai cú pháp hiện chữ đỏ, không làm hỏng trang. KaTeX tự sinh phần tử, vẫn không nhận HTML thô (D-17).
- **Đề Word có công thức MathType:** AI không đọc được công thức MathType trong `.docx` (bỏ trống hoặc tự bịa) → lưu đề
  sang PDF (hoặc chụp ảnh) rồi gửi PDF cho AI; file `.docx` gốc chỉ dùng để lấy hình ở bước nhập.

### 1.6 Ngân hàng nhỏ và đề bốc từ file (D-81)

- Mỗi lần nhập thật một file `.md` tạo một **ngân hàng nhỏ** (`QuestionSets`), kể cả khi chỉ nhập vào kho. Nhập Excel thì không. Kiểm tra thử (`dryRun`) không tạo.
- Tên lấy từ `@title`; không có thì tên file bỏ đuôi; không có nữa thì `File nhập dd/MM/yyyy HH:mm` (giờ Việt Nam). Dài hơn 300 ký tự thì cắt.
- Câu vẫn nằm trong ngân hàng chung. Mỗi câu thuộc tối đa một ngân hàng nhỏ; sửa câu hay đổi chuyên đề không đổi ngân hàng nhỏ; bản nhân bản không thuộc ngân hàng nhỏ nào.
- Danh sách chỉ hiện ngân hàng nhỏ còn ít nhất một câu đang bật. Chưa có đổi tên hay xóa. Nhập cùng một file hai lần tạo hai ngân hàng nhỏ.
- Quy tắc pool lọc được theo ngân hàng nhỏ (mục 4.8). *Tạo đề bốc ngẫu nhiên từ file này* tạo đề nháp chỉ có các quy tắc như vậy: một quy tắc cho cả file, hoặc mỗi loại câu / mỗi mức độ một quy tắc.
- Câu nhập trước D-81 không thuộc ngân hàng nhỏ nào.
- Xem ngân hàng nhỏ cần `Question.View`. JSON trả cho học viên không có thông tin ngân hàng nhỏ.

### 1.7 Cảnh báo câu trùng (D-104)

**Chỉ cảnh báo, không bao giờ chặn lưu hoặc chặn nhập.** Kiểm tra khi lưu câu soạn tay (thêm, sửa) và ở bản kiểm tra (`dryRun`) của nhập Markdown, nhập Excel. Lần nhập thật không kiểm tra lại. Nhân bản không cảnh báo; lưu bản sao mà nội dung vẫn giống thì báo câu gốc.

| Loại | Khi nào |
|---|---|
| `EXACT` trùng hoàn toàn | Cùng loại câu; đề, phương án, hình và đáp án giống nhau |
| `ANSWER_CONFLICT` khác đáp án | Như trên nhưng đáp án khác: nhiều khả năng một câu sai đáp án |
| `CASE_ONLY` chỉ khác hoa thường | Cùng loại câu, cùng hình; đề và phương án chỉ giống hệt khi bỏ qua hoa thường ngoài công thức. Không xét đáp án. Có thể là một câu gõ hai lần, có thể là hai câu khác nhau (kiểu gen AA và Aa) |
| `SAME_FORM` cùng dạng, khác số liệu | Cùng loại câu; đề khác nhau nhưng giống hệt sau khi thay mọi số bằng `#` và thay `+`, `-` trong công thức bằng `±`. Không xét phương án |

**Chuẩn hóa đề và phương án** (`QuestionTextNormalizer`), theo thứ tự:

| Mã | Quy tắc |
|---|---|
| N1 | Unicode NFC, xuống dòng về `\n`, bỏ ký tự ẩn |
| N2 | Tách ảnh khỏi chữ: bỏ mô tả và vị trí ảnh, giữ danh sách mã ảnh. Ảnh trong phương án thuộc phương án đó |
| N3 | Chia thành đoạn chữ, công thức (`$…$`, `$$…$$`, `\(…\)`, `\[…\]`) và mã nguồn |
| N4 | Chữ: giữ hoa thường (bản chữ thường chỉ dùng để nhận `CASE_ONLY` và `SAME_FORM`), gộp khoảng trắng, một kiểu gạch ngang và nháy, bỏ `**`, bỏ khoảng trắng trước dấu câu |
| N5 | Bỏ nhãn "Câu 12:", "Bài 3." ở đầu đề (cả "CÂU 12:"); bỏ `. , ; : ?` ở cuối. Không bỏ `!` (giai thừa) |
| N6 | Công thức: giữ hoa thường, bỏ khoảng trắng giữa các lệnh (`\sin x` khác `\sinx`) |
| N7 | Công thức viết tương đương: `\dfrac` = `\frac`, `\leq` = `\le`, `{,}` = `,`, `x^{2}` = `x^2`, bỏ `\left`, `\right` và lệnh khoảng cách |
| N8 | Công thức chỉ có một số coi như chữ: "có $5$ học sinh" = "có 5 học sinh" |
| N9 | Mã nguồn: giữ hoa thường và thụt lề, chỉ bỏ khoảng trắng cuối dòng |

Phải coi là khác: `$A$` và `$a$`; `$x+1$` và `$x-1$`; `$(1;2)$` và `$[1;2]$`; `$x^{12}$` và `$x^12$`; `5!` và `5`; `(3,5)` và `(3.5)`; `bò` và `bỏ`.

**Phương án và đáp án:**
- Không xét thứ tự và chữ cái của phương án; đáp án so theo **nội dung** phương án đúng, phân biệt hoa thường. Đúng / Sai so từng mệnh đề.
- Có phương án nhắc tới phương án khác ("Cả A và B", "Các phương án trên") thì phải giống cả thứ tự.
- Điền số so giá trị và sai số (`3,50` = `3.5`). Điền chữ so tập đáp án đã chuẩn hóa (mục 3) và hai cờ. Tự luận không có đáp án để so.
- Chuyên đề, độ khó, tag, lời giải và gợi ý không tính.

**Hình** (`imageCheck`): so theo mã ảnh; cùng một file tải lên nhiều lần có cùng mã (mục 1.4). Khác hình thì không báo trùng. Ảnh cắt lại hoặc nén lại là ảnh khác, máy không nhận ra. Ở trang nhập Markdown ảnh chưa tải lên, nên trình duyệt gửi SHA-256 của ảnh để server tra; không có mã băm thì vẫn báo, kèm `UNKNOWN` ("chưa so được hình").

**Kết quả:** tối đa 5 câu kèm tổng số, xếp theo loại (khác đáp án, trùng hoàn toàn, chỉ khác hoa thường, cùng dạng), rồi câu đang bật, câu trong file, câu đang tắt. Trong một file, câu sau báo giống câu trước. Câu còn lỗi thì chưa so. `ready = false` khi còn câu trong kho chưa tính xong dữ liệu so trùng: kết quả có thể thiếu. Khi sửa câu, không báo câu đã đánh dấu "không trùng" (còn hiệu lực) và câu cùng nhóm biến thể (mục 1.8, 1.9).

### 1.8 Màn "Rà câu trùng" (D-105)

Job nền dò cặp cho câu mới và câu vừa sửa; sửa một câu thì cặp hiện trong vòng 2 phút sau khi lưu. Nhập nhiều câu một lúc thì lâu hơn. Đang có nhiều người thi thì mỗi phút chỉ dò một câu, câu vừa sửa gần nhất trước (`09` mục 5.11). Mỗi cặp một dòng, thuộc loại đầu tiên khớp trong bảng:

| Thứ tự | Loại | Thêm so với mục 1.7 |
|---|---|---|
| 1 | `ANSWER_CONFLICT` | |
| 2 | `EXACT` | |
| 3 | `CASE_ONLY` | |
| 4 | `SAME_FORM` | Chỉ ở màn rà, thêm hai cách nhận: cùng lời văn (từ 10 từ trở lên) mà khác công thức; đề và phương án giống hệt mà khác hình |
| 5 | `SIMILAR` gần giống | Độ giống `pg_trgm` của đề kèm phương án từ 70%. Màn rà mặc định hiện từ 80% |

- **Phần trăm:** `EXACT` và `ANSWER_CONFLICT` là 100; các loại khác tối đa 99. Phép toán được đổi thành từ trước khi đo, vì `pg_trgm` bỏ qua ký hiệu và sẽ coi `x+1`, `x-1` là một. Ngưỡng phần trăm chỉ lọc loại `SIMILAR`.
- Đề chỉ có hình, không có chữ (kể cả khi phương án có chữ): chỉ nhận `EXACT` và `ANSWER_CONFLICT`.
- **Mỗi lần dò một câu ghi tối đa 20 cặp chưa xử lý giống nhất của câu đó**, loại cần xem trước được giữ. Các câu khác khi được dò vẫn ghi thêm cặp với câu này, nên một câu có thể hiện ở hơn 20 cặp. Xử lý bớt thì job dò lại để đưa các cặp còn thiếu lên.
- **Chưa xử lý** nghĩa là: cả hai câu đang bật, không cùng nhóm biến thể, không có quyết định "không trùng" còn hiệu lực. Màn rà mặc định chỉ hiện các cặp này.
- Lọc theo câu (chuyên đề gồm chuyên đề con, loại câu, ngân hàng nhỏ, mã hoặc nội dung): cặp hiện khi có **một** câu khớp mọi tiêu chí.

**Ba thao tác** (quyền `Question.Update`; xem cần `Question.View`):

| Thao tác | Quy tắc |
|---|---|
| Tắt một câu | Khóa cả hai câu; câu kia đã tắt thì từ chối (409 `PAIR_ALREADY_RESOLVED`), nên hai người không thể tắt mỗi người một câu. Không đổi bản nháp và đề đã phát hành. Bật lại thì cặp hiện lại |
| Cùng nhóm biến thể | Mục 1.9 |
| Không trùng | Lưu dấu nội dung (đề, hình, phương án, đáp án, phân biệt hoa thường) của hai câu. Dấu đổi thì xét lại; sửa về như cũ thì quyết định có hiệu lực trở lại. Đổi tag, chuyên đề, độ khó, lời giải không ảnh hưởng. Bỏ được quyết định |

- **Hai người cùng xử lý một cặp:** người trước đã tắt câu, gắn nhóm hoặc đánh dấu "không trùng" thì người sau bấm "Tắt câu này" hay "Không trùng" nhận 409 `PAIR_ALREADY_RESOLVED`. Muốn quyết định khác thì bỏ quyết định cũ trước.
- Câu vừa sửa nội dung thì các cặp của nó rời danh sách ngay, chờ job dò lại. Mở cặp cũ → 404 `SIMILAR_PAIR_NOT_FOUND`.
- Quy tắc chuẩn hóa đổi phiên bản thì quyết định "không trùng" được chuyển theo, vì nội dung câu không đổi.

### 1.9 Nhóm biến thể (D-105)

Các câu chỉ khác số liệu, dùng thay cho nhau. Đề bốc ngẫu nhiên lấy tối đa một câu mỗi nhóm (mục 4.8). Khác với "Luyện 5 câu cùng dạng" của học viên, vốn dựa vào tag (D-64).

- Mỗi câu thuộc tối đa một nhóm, mỗi nhóm tối đa 100 câu. Hai câu chưa có nhóm thì tạo nhóm; một câu có nhóm thì câu kia vào nhóm đó; hai nhóm khác nhau thì phải xác nhận gộp.
- Bỏ câu ra hoặc xóa câu mà nhóm còn một câu thì nhóm tự giải tán. Câu đang tắt vẫn ở trong nhóm. Câu nhân bản không thuộc nhóm của câu gốc. Sửa nội dung không làm câu rời nhóm.
- Gắn, gộp, bỏ nhóm **không đổi `RowVersion`** của câu, nên bản nháp không báo "Câu hỏi gốc đã thay đổi" và người đang sửa câu không bị 409.

## 2. Chấm điểm

Mặc định mỗi câu chỉ có hai kết quả: đúng (điểm tối đa) hoặc sai (0 điểm). Ngoại lệ (sau MVP, đã làm): câu chọn nhiều bật **chấm từng phần** (mục 2.2) và câu **tự luận** chấm tay (mục 2.3).

| Loại | Đúng khi |
|---|---|
| `SINGLE_CHOICE`, `TRUE_FALSE` kiểu cũ (`TRUE`/`FALSE`) | Chọn đúng 1 option và đó là option đúng. Gửi cả `TRUE` lẫn `FALSE`, hoặc gửi chữ → lỗi `INVALID_ANSWER_SHAPE` khi lưu |
| `TRUE_FALSE` nhiều mệnh đề | Câu trả lời là `answerText` JSON `{"A": true, "B": false}` (khóa là mã mệnh đề, giá trị true/false; server lưu dạng chuẩn). Mỗi mệnh đề **trả lời đúng** được `Score / số mệnh đề` (làm tròn 2 chữ số); mệnh đề **bỏ trống không có điểm** (không suy "không chọn" thành "Sai"); đúng hết mới `IsCorrect`. Khóa lạ, giá trị không phải true/false → `INVALID_ANSWER_SHAPE`. Không có JSON thì chỉ các mã trong `selectedOptions` được coi là chọn "Đúng" |
| `MULTIPLE_CHOICE` | Tập option đã chọn **bằng đúng** tập option đúng (không phân biệt thứ tự) |
| `FILL_IN` + `TEXT` | `Normalize(bài làm)` trùng `Normalize(một trong các đáp án chấp nhận)` |
| `FILL_IN` + `NUMBER` | Parse được và `|bài làm − đáp án| ≤ NumericTolerance` |
| `ESSAY` | Không chấm tự động. Phiên bản `MANUAL`: điểm do giáo viên nhập, "đúng" khi bằng điểm tối đa. Phiên bản `NONE`: không tính điểm (mục 2.3) |

**Ví dụ `MULTIPLE_CHOICE`** với đáp án đúng `{A, C, D}`:
- `{A, C, D}` → đúng.
- `{C, A, D}` → đúng (không phụ thuộc thứ tự).
- `{A, C}` → sai.
- `{A, B, C, D}` → sai.
- `{}` → sai.

**Các trường hợp khác:**
- Không trả lời → sai, 0 điểm, `IsAnswered = false`.
- Mã option không thuộc câu hỏi → bị từ chối ngay lúc lưu (422), không đi tới bước chấm.
- Câu bị hủy (`IsVoided = true`, D-11) → mọi thí sinh được điểm tối đa, kể cả khi không trả lời.

**Tổng kết (dùng `decimal`, không dùng float):**
```text
MaxScore    = Σ ExamQuestion.Score
TotalScore  = Σ AttemptAnswer.Score
Percentage  = round(TotalScore / MaxScore × 100, 2, MidpointRounding.AwayFromZero)
Passed      = PassPercentage is null ? null : Percentage >= PassPercentage
CorrectCount = số câu có IsCorrect = true (câu bị hủy tính là đúng)
```
Publish không cho phép `MaxScore = 0`, nên phép chia luôn hợp lệ.

### 2.2 Chấm từng phần câu chọn nhiều (sau MVP, đã làm)

- Bật theo từng câu (`PartialScoring`, chỉ `MULTIPLE_CHOICE`), được snapshot vào `ExamQuestions` như mọi dữ liệu chấm (D-01).
- Chọn khớp hoàn toàn → điểm tối đa, `IsCorrect = true`. Còn lại:
  ```text
  Score = round(Điểm câu × max(0, số lựa chọn đúng đã chọn − số lựa chọn sai đã chọn) / số đáp án đúng, 2, AwayFromZero)
  ```
  `IsCorrect = false` (`CorrectCount` chỉ đếm câu đúng hoàn toàn).
- Ví dụ đáp án `{A, C}`, điểm 2: `{A, C, D}` → 1 điểm; `{A}` → 1 điểm; `{A, B, D}` → 0 điểm.

### 2.3 Câu tự luận (D-70, D-80, D-89, D-90, D-92, D-93, D-94)

`ExamVersions.EssayGradingMode` quyết định câu tự luận có điểm hay không:

| | `MANUAL` (giáo viên chấm) | `NONE` (không tính điểm, D-70) |
|---|---|---|
| Dùng cho | Đề tạo mới, cả đề tính điểm và đề luyện (mặc định, D-93); đề luyện cũ đã chuyển đổi (D-94) | Đề tắt công tắc "Giáo viên chấm tự luận"; đề luyện cá nhân (luôn luôn, mục 5.5, 5.6); phiên bản có trước D-80 của đề tính điểm |
| Tổng điểm tối đa | Có điểm câu tự luận | Không có |
| Sau khi nộp | Chờ chấm nếu có làm tự luận | Có điểm ngay |
| Câu bị hủy | Trọn điểm như câu khác | 0 trên 0 |

Đổi được khi phiên bản còn là bản nháp. Bản nháp chép từ phiên bản khác (kể cả khi sửa chữ, D-79) giữ chế độ của bản gốc. Sửa đề hoặc đổi loại đề qua lại không tự đổi chế độ (D-93).

**Khi chấm tay (`MANUAL`):**
- Câu có ảnh (hoặc có chữ, ở bài làm trước D-89) là đã trả lời và phải chờ chấm (`PendingManualCount`). Bỏ trống thì 0 điểm, không chờ.
- Còn câu chờ chấm: học viên chưa thấy tổng điểm, đạt / chưa đạt và phần xem lại. Nếu chính sách cho xem điểm thì thấy ngay **điểm phần tự động chấm** (`autoScore` / `autoMaxScore`).
- Người có `Attempt.Grade` chấm ở trang "Chấm tự luận" hoặc tab cùng tên trong trang kết quả của đề: từ 0 đến điểm tối đa của câu, tối đa 2 chữ số thập phân (D-82), kèm nhận xét. Điểm và nhận xét **tự lưu** (D-96), không có nút lưu. Chấm lại được; mỗi lần ghi audit `ANSWER_MANUALLY_GRADED` với điểm cũ và mới. Chấm xong câu cuối thì có tổng điểm.
- Sửa đáp án câu khác (mục 8) chấm lại phần tự động, giữ nguyên điểm chấm tay.

**Tự lưu khi chấm (D-96):**

| Tình huống | Xử lý |
|---|---|
| Chưa nhập điểm, kể cả khi đã gõ nhận xét | Không gửi, câu vẫn chờ chấm; không bao giờ tự thành 0 điểm |
| Điểm sai định dạng hoặc ngoài khoảng; xóa trắng điểm của câu đã chấm | Không gửi, báo tại thẻ |
| Điểm và nhận xét trùng bản đang có | Không ghi, không thêm audit, giữ người chấm và giờ chấm |
| Chỉ đổi nhận xét | Ghi nhận xét và audit, không tính lại tổng điểm |
| Câu có điểm mới từ nơi khác sau lúc màn hình tải | 409 `GRADE_CHANGED`, không ghi. Người chấm chọn dùng điểm hiện có hoặc ghi đè bằng nội dung của mình |

**Đề luyện chấm tay (D-93)** theo đúng các quy tắc trên. Khi lượt luyện còn chờ chấm:

| Nơi | Cách xử lý |
|---|---|
| Xem lại bài, đáp án, gợi ý | Chờ chấm xong, kể cả khi đề cho xem lại ngay sau khi nộp (D-33). Bỏ trống hết tự luận thì không phải chờ |
| Làm lại | Không phải chờ lượt trước được chấm. Mọi lượt đã nộp có làm tự luận đều phải chấm |
| Làm lại từ video | Lượt cũ bị hủy nên rời hàng chờ; chấm lượt đó → `RESULT_NOT_AVAILABLE` |
| Lịch sử thi | Hiện lượt luyện gần nhất, ghi trạng thái chờ, dù lượt trước đã có điểm |
| Bảng xếp hạng tháng | Chưa tính; chấm xong thì tính vào tháng nộp bài |
| Tiến độ Phòng luyện | Tính là đã làm ngay khi nộp |
| "Luyện câu sai" (mục 5.5, 5.6) | Chưa tạo được cho tới khi chấm xong |

**Ai chấm được bài nào (D-92):** ai có `Attempt.Grade` thì xem, chấm và chấm lại được bài của **mọi** học sinh, gồm em chưa có lớp, lớp chưa có chủ nhiệm và lớp đã ngừng.

- Chỉ xét quyền, không xét vai trò hay lớp chủ nhiệm. `ADMIN` và `TEACHER` có sẵn quyền; Trợ giảng phải được cấp (D-42).
- Không có quyền: mọi API chấm và "Gửi lại email" trả 403, kể cả khi là chủ nhiệm của học sinh; giao diện không hiện menu và không hỏi số đỏ.
- Hai người chấm cùng một câu: người lưu sau được báo câu vừa có điểm mới rồi tự chọn có ghi đè hay không (D-96); audit giữ điểm cũ và mới của từng lần. Không có khóa hay phân công người chấm.
- Điểm danh, tin Zalo và báo cáo lớp **không** đổi: vẫn theo lớp chủ nhiệm.

**Cách đếm ở trang Chấm tự luận (D-90):** một "bài" là **một học sinh ở một đề**, dù nộp mấy lượt. "Câu cần chấm" là câu tự luận đã trả lời, chưa bị hủy, của lượt đã nộp trên phiên bản `MANUAL`, ở cả đề tính điểm và đề luyện. Mọi người có quyền chấm thấy cùng các con số.

| Con số | Cách tính |
|---|---|
| Số học sinh nộp | Học sinh có ít nhất một câu cần chấm ở đề đó |
| Số lượng đã chấm | Học sinh mà mọi câu cần chấm, ở mọi lượt, đã có điểm (điểm 0 cũng là đã chấm) |
| Chưa chấm | Số học sinh nộp trừ số đã chấm |
| Số câu tự luận | Số câu tự luận chưa hủy có trong bài, kể cả câu bỏ trống; các bài khác nhau thì lấy số lớn nhất |
| Ô tổng đầu trang | Cộng mọi đề (một em làm hai đề là hai bài); không đổi theo ô tìm kiếm |
| Số đỏ trên menu | Bằng ô tổng "Chưa chấm": số bài, không phải số câu; bằng 0 thì ẩn (D-92). Thời điểm cập nhật: `06` mục 3.4a |

- Không tính: em bỏ trống hết tự luận, lượt đang làm, lượt bị hủy, phiên bản `NONE`. Đề đã đóng vẫn có và vẫn chấm được.
- Riêng tab trong trang kết quả của đề đếm theo **câu** chờ chấm.

**Ảnh bài làm:**
- Là cách làm câu tự luận duy nhất trên giao diện, ở cả hai chế độ (D-89). Tối đa 10 ảnh mỗi câu, mỗi ảnh 10 MB, JPEG hoặc PNG (nhận diện theo nội dung file).
- Chỉ thêm, xóa, sắp thứ tự khi lượt thi đang làm, cùng điều kiện giờ như lưu đáp án (mục 6.5). Sau khi nộp thì không đổi được.
- Giao diện thu nhỏ (cạnh dài 2.000 px) và xuất lại thành JPEG trước khi gửi, nhờ đó ảnh không còn vị trí GPS. Gọi thẳng API thì ảnh được lưu nguyên như gửi lên.
- Chỉ học sinh làm bài, người có `Attempt.Grade` / `Attempt.View` và email gửi giáo viên (mục 2.4) có được ảnh.

**Áp dụng chung và riêng chế độ `NONE`:**

- `ESSAY`: không có lựa chọn / đáp án chấp nhận; phần **Giải thích** là **đáp án mẫu**. Học sinh nộp bài bằng ảnh, không có ô gõ (D-89). API vẫn nhận chữ, tối đa 20.000 ký tự (`AttemptAnswers.AnswerText` kiểu `text`); bài cũ có chữ vẫn xem lại và chấm được.
- **Không tính điểm (`NONE`, D-70):** câu tự luận được 0 trên 0 (`EssayGrader`), kể cả khi bị hủy câu; không cộng vào tổng điểm tối đa của lượt thi (`ExamResults.MaxScore`) và của version (`ExamVersion.EffectiveMaxScore` / `MaxScore` trừ câu tự luận cố định và, từ D-82, cả quy tắc pool loại Tự luận; quy tắc pool không lọc loại câu vẫn tính đủ `ScorePerQuestion`). Không xếp vào câu đúng / sai và không tính vào số câu (`TotalQuestion`, VD "Số câu đúng 1/2" khi đề có 2 câu trắc nghiệm + 2 câu tự luận). Điểm của câu trong ngân hàng / snapshot vẫn giữ nguyên (`ExamQuestion.CountedScore` = 0 cho tự luận), API trả 0 cho câu tự luận khi làm bài và khi xem lại.
- **Không chấm tay (`NONE`):** không chờ chấm (`PendingManualCount` = 0), điểm và đạt / chưa đạt có ngay khi nộp. API chấm tay `POST /admin/attempts/{id}/questions/{qid}/manual-grade` trả lỗi `ESSAY_NOT_GRADED`. `ManualScore` / `ManualComment` cũ chỉ còn là lịch sử.
- **Xem lại bài:** theo chính sách hiển thị của đề (mục 7) như mọi câu, không bị chặn vì câu tự luận. Câu tự luận ghi "Tự luận · không tính điểm", hiện bài làm của học viên và **đáp án mẫu**; không có nút "Luyện 5 câu cùng dạng". Khi làm bài, đầu câu ghi "(tự luận, không tính điểm)".
- **Dữ liệu cũ:** migration `EssayNotScored` đặt điểm câu tự luận về 0, tính lại `MaxScore` / `TotalScore` / `CorrectCount` / `TotalQuestion` / `Percentage` / `Passed` của các lượt có câu tự luận, xóa "chờ chấm", và tính lại `ExamVersions.MaxScore` (bỏ câu tự luận cố định); chạy lại vẫn cho cùng kết quả.

**Chuyển đổi đề luyện cũ sang chấm tay (D-94, chạy một lần):**

Phạm vi: phiên bản `NONE` có câu tự luận của đề `PRACTICE` dùng chung (không có chủ). Đây là ngoại lệ một lần của D-03; sau đó chế độ chấm vẫn khóa khi đã phát hành.

| Trường hợp | Xử lý |
|---|---|
| Phiên bản đã phát hành hoặc lưu trữ | Thành `MANUAL`, tính lại `MaxScore` gồm câu tự luận và quy tắc pool loại Tự luận |
| Như trên nhưng có câu tự luận 0 điểm (kể cả câu ứng viên của pool) | Giữ `NONE`, không tự đặt điểm |
| Bản nháp | Thành `MANUAL`; câu chưa có điểm thì bị chặn khi phát hành (`SCORE_MISSING`) |
| Lượt đã nộp, câu tự luận có làm | Chờ chấm, `Passed` = null. Câu đã có `ManualScore` từ trước thì dùng lại điểm đó |
| Lượt đã nộp, câu tự luận bỏ trống | 0 điểm. Không còn câu nào chờ thì tính ngay % và Đạt / Chưa đạt: % giảm, có thể từ Đạt thành Chưa đạt |
| Câu tự luận đã hủy | Trọn điểm, không chờ |
| Lượt đã hủy | Tính lại cho khớp phiên bản; không vào hàng chờ, số đỏ, bảng xếp hạng |
| Lượt đang làm | Không sửa; khi nộp thì chấm theo `MANUAL` |

- Giữ nguyên: snapshot, câu trả lời, ảnh, giờ nộp, điểm các câu không phải tự luận, `GradingRevision`. Không tạo email.
- Không chạm đề tính điểm, đề luyện cá nhân và đề luyện không có tự luận.
- Điểm cũ lưu ở `04b` mục 2.2. Cách quay lại: `09` mục 5.8.

### 2.3a Chữa bài bên ngoài rồi nạp lại (D-95)

**Gói tải về** (`cham-tu-luan_<mã đề>_phan-<i>-<n>.zip`), của một đề, lọc bài chưa chấm (mặc định) hoặc tất cả:

| File | Nội dung |
|---|---|
| `HUONG-DAN.md` | Hướng dẫn chữa bài |
| `de-bai.md`, `hinh-de/` | Đề, đáp án / hướng dẫn chấm, điểm tối đa theo mã câu `Q1`, `Q2`…; hình của đề |
| `cham-diem.md` | Mỗi bài một khối, để trống điểm và nhận xét |
| `anh/<mã bài>_t<trang>.jpg` | Ảnh bài làm, chép nguyên |

- "Bài" ở đây là **một câu tự luận của một lượt thi**, khác với "bài" của số đỏ (mục 2.3). Chỉ gồm câu cần chấm.
- Mã bài: 8 ký tự suy ra từ id của câu trong lượt thi, không lưu trong CSDL và không cấp quyền gì. Mã câu tính trên mọi câu tự luận của đề, kể cả câu đã hủy.
- Không ghi họ tên, tên đăng nhập, email, lớp. Chữ học sinh tự viết trong ảnh hoặc bài làm thì vẫn còn.
- Mỗi phần tối đa 25 MB ảnh, 200 bài, 250.000 ký tự bài làm dạng chữ; không tách một bài ra hai phần.

**File điểm** (`elearning-grading/1`): `@score` từ 0 đến điểm của câu **trong hệ thống** (không đọc `@max`), tối đa 2 số thập phân, nhận `.` hoặc `,`; trống là chưa chữa. `@comment` tối đa 2000 ký tự. File của đề khác bị từ chối cả file; lỗi của một bài chỉ chặn bài đó. Bài làm dạng chữ nằm sau `> ` nên học sinh không chèn được điểm.

**Nạp lại:** xem trước không ghi gì. Xác nhận thì ghi từng bài:

| Trường hợp | Xử lý |
|---|---|
| Điểm, nhận xét, ảnh của một bài | Cùng một transaction; hỏng thì không lưu gì, kể cả file ảnh |
| Bài được chấm hoặc chấm lại sau lúc xem trước | 409 `GRADE_CHANGED`, giữ điểm đang có |
| Có ảnh đã chữa | Thay **cả bộ** ảnh chữa đang dùng của bài; ảnh cũ ẩn đi, không xóa |
| Không có ảnh đã chữa, hoặc sửa điểm bằng tay | Giữ ảnh chữa đang có |
| `@comment` trống mà bài đã có nhận xét | Giữ nhận xét đang có (chấm tay để trống thì xóa nhận xét) |

- Điểm, tổng điểm và trạng thái giống hệt khi chấm tay. Ảnh gốc của học sinh không đổi.
- Học sinh chỉ thấy ảnh đã chữa cùng điều kiện với nhận xét: chính sách cho xem lại **và** không còn câu chờ chấm. Trước đó API không trả ảnh hay dấu hiệu nào.
- Email bài nộp và file bài làm học sinh tải về không có ảnh đã chữa.

### 2.4 Email bài nộp cho giáo viên và file bài làm (D-80)

**Khi nào gửi:** lượt thi của đề `GRADED` đã nộp, kể cả tự nộp do hết giờ. Không gửi cho đề luyện và lượt bị hủy. Worker chỉ xét lượt nộp trong **24 giờ** gần nhất, nên bật email lần đầu không gửi lại bài cũ.

**Người nhận:** giáo viên chủ nhiệm (tài khoản đang hoạt động) của lớp học sinh đang học.
- Đề có gán theo lớp: chỉ chủ nhiệm của các lớp **được gán** mà học sinh đang học.
- Đề không gán theo lớp nào: chủ nhiệm mọi lớp đang hoạt động của học sinh.
- Không tìm được ai: ghi `SKIPPED` / `NO_RECIPIENT`.

**Nội dung:** tóm tắt, liên kết tới tab Chấm tự luận của đề (không có `Exam.View` thì được chuyển sang trang Chấm tự luận của đề đó, D-90), file `ket-qua_<tên đăng nhập>_<ngày>.md` và ảnh bài làm. Đính kèm quá 15 MB thì bỏ ảnh và ghi chú trong thư. Số câu và chữ cái phương án là thứ học sinh nhìn thấy (đã xáo).

**Chống lộ đáp án:** quyền được xét lúc gửi. Người nhận **không** có `Attempt.View` (kể cả khi có `Attempt.Grade` hoặc `Result.View`) nhận mẫu không có điểm, số câu đúng, ✓ / ✗ và đáp án; file tên `bai-lam_…`.

**Trạng thái** (`SubmissionEmails`, mỗi lượt thi và người nhận một dòng):

| Trạng thái | Ý nghĩa |
|---|---|
| `PENDING`, `SENDING` | Chờ gửi, đang gửi |
| `SENT` | Đã gửi; không bao giờ gửi lần hai |
| `FAILED` | Hết lượt thử, hoặc lỗi không thử lại được |
| `SKIPPED` | Không gửi: `NO_RECIPIENT`, `LOG_ONLY`, `ATTEMPT_CANCELLED`, `RECIPIENT_INACTIVE`, `RECIPIENT_REPLACED` |

- Lỗi tạm thời thử lại sau 1, 5, 15 và 60 phút.
- `SENDING` quá 10 phút (tiến trình dừng giữa chừng) thì chuyển `FAILED` / `INTERRUPTED` và **không** tự gửi lại, vì thư có thể đã tới.
- "Gửi lại" (tab Lượt thi, `Attempt.Grade`, bài của mọi lớp, D-92): chỉ khi có dòng `FAILED` / `SKIPPED`; tìm lại giáo viên chủ nhiệm hiện tại; người đã nhận không nhận nữa. Ghi audit `SUBMISSION_EMAIL_RESENT`.
- `EMAIL_MODE=LOG` không gửi, chỉ ghi log và đánh dấu `LOG_ONLY`; chuyển sang `SMTP` thì các dòng này không tự gửi.

**File của học sinh:** sau khi nộp, học sinh tải được file bài làm của mình; file không bao giờ có đáp án, ✓ / ✗, điểm từng câu hay lời giải, ở mọi chính sách xem lại. Giao diện học sinh không nhắc tới email.

## 3. Chuẩn hóa đáp án điền (D-12)

### 3.1 Văn bản — `Normalize(s)`
1. `null` → chuỗi rỗng.
2. Chuẩn hóa Unicode về **NFC**: `s.Normalize(NormalizationForm.FormC)`. Bắt buộc, vì "Hà Nội" gõ bằng Unikey (dựng sẵn) và "Hà Nội" copy từ Word/macOS (tổ hợp) khác nhau về byte.
3. Bỏ khoảng trắng đầu và cuối; gộp mọi chuỗi khoảng trắng (kể cả tab, NBSP ` `) thành 1 dấu cách.
4. Nếu `CaseSensitive = false` (mặc định): `ToLowerInvariant()`.
5. Nếu `IgnoreAccent = true` (mặc định `false`):
   - Tách dấu bằng NFD và bỏ các ký tự thuộc `UnicodeCategory.NonSpacingMark`.
   - **Map thủ công `đ → d`, `Đ → D`**, vì hai chữ này không tách được bằng NFD.
   - Chuẩn hóa lại về NFC.

Ví dụ: `"  Hà   Nội "` khớp với `"hà nội"`. Nếu `IgnoreAccent = true` thì cũng khớp `"ha noi"`.

`CaseSensitive` và `IgnoreAccent` được cấu hình theo từng câu hỏi.

### 3.2 Nhiều đáp án chấp nhận
Mỗi câu `FILL_IN` + `TEXT` có từ 1 đến 20 đáp án chấp nhận (bảng `QuestionAcceptedAnswers`). Bài làm khớp một trong số đó là đúng.

### 3.3 Số
- Client gửi **chuỗi thô** (`answerText`); server là nơi duy nhất parse số.
- Định dạng hợp lệ: `^[+-]?\d{1,20}([.,]\d{1,10})?$`, áp dụng sau khi trim.
- Dấu `,` và `.` đều được hiểu là **dấu thập phân**. **Không** chấp nhận dấu phân cách hàng nghìn và ký hiệu mũ.
- Parse bằng cách thay `,` bằng `.` rồi gọi `decimal.Parse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)`.
- **Tuyệt đối không** gọi `decimal.Parse(s, CultureInfo.InvariantCulture)` với style mặc định, vì `"3,5"` sẽ bị hiểu thành `35` (xem `10-bay-ky-thuat.md`).
- Chuỗi sai định dạng → lỗi 422 `INVALID_NUMBER_FORMAT` khi lưu. Phòng làm bài **không** hiện cảnh báo sai định dạng trên ô điền số (học viên đang gõ dở như `0,` hay `-` là bình thường), chỉ hiện từng ký tự đã nhập.
- Lưu cả chuỗi gốc (`AnswerText`) và giá trị đã parse (`AnswerNumber`).

## 4. Đề thi và version

### 4.1 Phân chia trường (D-03)

| Nằm ở `Exams` (sửa được sau publish, có audit) | Nằm ở `ExamVersions` (bất biến sau publish) |
|---|---|
| `Name`, `Description`, `Instructions` | `DurationMinutes` |
| `StartAt`, `EndAt` | `PassPercentage` |
| `MaxAttempts` | `ScoreVisibility`, `ReviewPolicy` |
| `AccessMode`, danh sách gán đề | `ShuffleQuestions`, `ShuffleOptions` (mặc định `false`, xem mục 4.7) |
| `RetakeScoringPolicy` (khóa khi đã có lượt thi) | Danh sách câu hỏi và điểm |
| `CategoryId` — chuyên đề của đề (D-30, mục 4.4) | Quy tắc pool `ExamPoolRules` (mục 4.8) |
| | `HintsEnabled`, `MaxHints` (D-62, mục 4.7) |
| | `EssayGradingMode` (D-80, mục 2.3; đổi sau phát hành đúng một lần bằng migration, D-94) |

`Code` và `Kind` (đề tính điểm / đề luyện, D-33) cũng nằm ở `Exams` nhưng **chỉ sửa được khi đề còn `DRAFT`**. Đề đã publish thì đổi mã → 409 `EXAM_NOT_DRAFT`, đổi loại → 409 `EXAM_KIND_LOCKED`.

`ReviewPolicy` là ngoại lệ: đổi được sau publish qua thao tác riêng (D-37, mục 7).

### 4.2 Trạng thái đề thi (D-04)

```text
            publish (version đầu tiên)
  DRAFT ─────────────────────────────► PUBLISHED ◄──── reopen ────┐
    │                                      │                      │
    │ delete                               └──── close ────► CLOSED
    ▼
 (xóa cứng)
```

Xóa được ở cả ba trạng thái khi không còn lượt đang làm; đề đã có lượt thi thì phải xác nhận xóa luôn kết quả (mục 10).

| Trạng thái | Ý nghĩa |
|---|---|
| `DRAFT` | Chưa từng publish; sửa tự do; xóa được |
| `PUBLISHED` | Có đúng 1 version PUBLISHED; học viên bắt đầu được nếu nằm trong `StartAt`–`EndAt` |
| `CLOSED` | Không cho bắt đầu lượt mới; mở lại được |

### 4.3 Trạng thái version

```text
DRAFT ──publish──► PUBLISHED ──(publish version mới)──► ARCHIVED
```

- Mỗi đề có **tối đa 1 version DRAFT** và **tối đa 1 version PUBLISHED**, được enforce bằng unique index có điều kiện (partial index).
- Tạo version mới: `POST /api/exams/{id}/versions`, copy câu hỏi, điểm và cấu hình từ version PUBLISHED hiện tại (hoặc tạo trống).
- Publish version N:
  - Version PUBLISHED cũ chuyển sang `ARCHIVED`.
  - Lượt thi đang làm trên version cũ **làm tiếp bình thường** và được chấm theo version cũ.
  - Lượt mới dùng version N.
- Chỉ xóa được version khi nó đang ở `DRAFT`.
- **Sửa chữ của version đang dùng (D-79):** `POST …/content-revisions` tạo version DRAFT mới chép từ version PUBLISHED, chỉ khác phần chữ của câu và phương án đã gửi. Version PUBLISHED, bài đã nộp và lượt đang làm không đổi; quản trị xem bản nháp rồi tự phát hành.
  - Chỉ làm được khi version không xáo câu, không xáo đáp án và không có câu bốc ngẫu nhiên. Đã có bản nháp thì báo `DRAFT_VERSION_EXISTS`, không ghi đè.
  - Không đổi đáp án, loại câu, điểm, thứ tự. Câu Đúng / Sai kiểu cũ (`TRUE` / `FALSE`) chỉ sửa được phần đề.
  - Câu đã hủy ở version cũ trở lại **bình thường** trong bản nháp. Câu gốc trong ngân hàng không đổi, nên "Đồng bộ từ ngân hàng" ở bản nháp sẽ ghi đè chữ vừa sửa.
  - Phát hành bản nháp thì học viên đã nộp có lượt làm mới, như khi phát hành mọi version mới.

### 4.4 Câu hỏi trong draft version (D-02)

- Khi admin thêm câu hỏi vào draft version, hệ thống **copy ngay** nội dung, option và đáp án từ ngân hàng vào `ExamQuestions` / `ExamQuestionOptions` / `ExamQuestionAcceptedAnswers`, đồng thời lưu `SourceQuestionId` và `SourceRowVersion`.
- Khi còn DRAFT:
  - Sửa được điểm và thứ tự.
  - Xóa được câu.
  - Không thêm trùng một câu hỏi nguồn (unique index có điều kiện).
- **Điểm (D-82)** do người soạn đề đặt, từ 0,01 đến 100, tối đa 2 chữ số thập phân; áp dụng cho câu trong đề, quy tắc pool, ma trận và `@score`.
  - Thêm câu hoặc bốc ma trận cố định mà không nhập điểm: câu **chưa có điểm** (lưu `Score = 0`). Quy tắc pool luôn phải có điểm.
  - **Cân đối điểm:** đặt điểm nhiều câu cố định và nhiều quy tắc pool trong một lần lưu, lưu tất cả hoặc không. Đổi điểm quy tắc thì mọi câu ứng viên của quy tắc đổi theo. Hai lần lưu chạy đúng cùng lúc thì một lần nhận 409 `CONCURRENCY_CONFLICT`. Request không mang `rowVersion`, nên nếu hai người cùng mở đề rồi lưu lần lượt thì người lưu sau **ghi đè** điểm của người trước mà không được báo.
  - Đồng bộ từ ngân hàng và làm mới pool giữ điểm trong đề.
- Nếu câu hỏi trong ngân hàng thay đổi sau khi được thêm (so sánh `RowVersion`): UI hiển thị cảnh báo "Câu hỏi gốc đã thay đổi". Admin có thể chạy "Đồng bộ từ ngân hàng" cho từng câu hoặc toàn bộ.
- **Nhóm biến thể (D-106):** `ExamQuestions` chụp mã nhóm của câu lúc thêm câu, đồng bộ hoặc làm mới quy tắc pool. "Làm mới" còn lấy lại mã nhóm của câu cố định, không đổi nội dung câu đó. Câu cố định được phép cùng nhóm, giao diện chỉ nhắc.
- Khi publish, `ExamQuestions` bị khóa. **Publish không tự động đồng bộ**: admin publish đúng những gì đang thấy trong preview.
- **Chuyên đề của đề (D-30):** đề có thể gắn một chuyên đề (chọn khi tạo / sửa đề, hoặc theo danh mục khi nhập đề từ file
  Markdown) hoặc để trống.
  - Đề có chuyên đề: câu thêm thủ công phải thuộc chuyên đề đó (câu không có chuyên đề cũng bị từ chối); quy tắc ngẫu nhiên
    và ma trận không chọn chuyên đề thì tự lấy chuyên đề của đề, chọn chuyên đề khác thì bị từ chối
    (`QUESTION_CATEGORY_MISMATCH`, 422). Giao diện khóa bộ lọc chuyên đề của ngân hàng theo đề.
  - Đổi sang chuyên đề khác chỉ được khi mọi câu cố định (theo câu hỏi nguồn) và mọi quy tắc ngẫu nhiên trong các version
    nháp / đang publish thuộc chuyên đề mới (`EXAM_CATEGORY_MISMATCH`, 422). Bỏ chuyên đề (để trống) luôn được.
  - Kiểm tra theo chuyên đề hiện tại của câu hỏi nguồn trong ngân hàng; snapshot đã publish không đổi theo.
  - Xóa chuyên đề (sau khi xác nhận): đề vẫn giữ, chỉ thành không có chuyên đề.

### 4.5 Kiểm tra khi publish

Không cho publish nếu gặp bất kỳ lỗi nào sau đây (trả về danh sách đầy đủ, không dừng ở lỗi đầu tiên):

1. `Name` rỗng; `DurationMinutes` ngoài khoảng 0–600 (0 = không giới hạn thời gian).
2. Version không có câu hỏi, hoặc có hơn 500 câu.
3. Có câu hỏi vi phạm quy tắc ở mục 1.1.
4. Còn câu cố định chưa có điểm (`SCORE_MISSING`, một lỗi nêu số câu và tối đa 10 số thứ tự); câu tự luận của phiên bản `NONE` không cần điểm. Nếu không thiếu điểm mà `MaxScore = 0` thì báo `MAX_SCORE_ZERO`.
5. `StartAt ≥ EndAt`, hoặc `EndAt` đã ở quá khứ.
6. `PassPercentage` ngoài khoảng 0–100.
7. `ReviewPolicy = AFTER_EXAM_END` hoặc `ScoreVisibility = AFTER_EXAM_END` nhưng `EndAt` là null.
8. `ReviewPolicy = AFTER_SUBMIT` nhưng `MaxAttempts > 1` (người thi xem đáp án rồi làm lại). Đề luyện được miễn (D-33).
9. `AccessMode = ASSIGNED` nhưng chưa gán cho lớp, nhóm hoặc người nào.
10. Quy tắc pool thiếu câu ứng viên (`POOL_TOO_SMALL`), hoặc đủ câu mà không đủ câu khác nhóm biến thể (`POOL_VARIANT_SHORTAGE`, mỗi quy tắc một lỗi). Từng quy tắc đều đủ mà xếp cả đề vẫn thiếu thì báo một lỗi chung, trường `poolRules`.

Các bước publish, trong **một transaction**:
1. Khóa đề (kiểm tra `RowVersion`).
2. Chạy toàn bộ kiểm tra ở trên.
3. Tính và lưu `MaxScore`, `QuestionCount` vào version.
4. Chuyển version cũ sang `ARCHIVED`; version mới sang `PUBLISHED`, ghi `PublishedAt` và `PublishedBy`.
5. Chuyển `Exam.Status` sang `PUBLISHED`.
6. Ghi audit `EXAM_PUBLISHED`.
7. Commit.

Quy tắc chéo được kiểm tra lại mỗi khi sửa `Exams`: `MaxAttempts` so với `ReviewPolicy`, và `EndAt` so với chính sách hiển thị.

### 4.6 Đóng và mở lại (D-06)

- `POST /api/exams/{id}/close` với body `{ "forceSubmitInProgress": false }`:
  - Chặn lượt mới.
  - Lượt đang làm tiếp tục tới `ExpiredAt` của chúng.
  - Nếu `forceSubmitInProgress = true`: mọi lượt `IN_PROGRESS` được nộp ngay với trạng thái `AUTO_SUBMITTED` và `SubmitReason = FORCED_BY_ADMIN`.
- `POST /api/exams/{id}/reopen`: `CLOSED → PUBLISHED`, dùng lại version PUBLISHED hiện có.

### 4.7 Xáo câu hỏi / đáp án (sau MVP, đã làm)

- Cấu hình theo **version** (`ShuffleQuestions`, `ShuffleOptions`), sửa được khi version còn DRAFT như các cấu hình khác.
- Thứ tự được **chốt lúc bắt đầu lượt thi** vào `AttemptQuestions.QuestionOrder` / `OptionOrder` (ví dụ `C,A,D,B`). Tải lại trang, thi tiếp trên máy khác hay xem lại bài đều thấy đúng thứ tự đó. Mỗi lượt thi có thứ tự riêng.
- Xáo câu hỏi **chỉ trong từng phần** (D-60): câu trắc nghiệm (chọn một / chọn nhiều), câu đúng sai, câu trả lời ngắn và câu tự luận chỉ đổi chỗ với câu cùng loại; vị trí của mỗi phần trong đề giữ nguyên.
- Chỉ xáo đáp án của câu chọn một / chọn nhiều. Câu Đúng / Sai giữ thứ tự Đúng → Sai; câu điền không có lựa chọn.
- **Gợi ý** (D-62, D-63): đề luyện có thể tắt gợi ý, hoặc giới hạn số câu được mở gợi ý trong mỗi lượt thi. Học viên bấm mở từng câu **ngay khi đang làm bài**; giới hạn chỉ tính lúc này. Xem lại sau khi nộp thì hiện hết gợi ý.
- Học viên luôn thấy nhãn **theo vị trí trên màn hình** (A, B, C…); client vẫn gửi **mã gốc** của lựa chọn nên chấm điểm, sửa đáp án và thống kê không phụ thuộc thứ tự. Màn hình admin hiển thị mã gốc.

### 4.8 Pool câu hỏi ngẫu nhiên (sau MVP, đã làm)

- Câu hỏi có thêm **độ khó** 10 mức `LEVEL1` … `LEVEL10` (hiển thị Mức 1 … Mức 10: Mức 1–4 = nhận biết, thông hiểu, vận dụng, vận dụng cao, Mức 5–10 = nâng cao; Mức 5 thêm bằng migration `QuestionDifficultyLevel5`, Mức 6–10 bằng `QuestionDifficultyTenLevels` (chỉ đổi CHECK); có thể để trống; migration `QuestionDifficultyFourLevels` chuyển dữ liệu cũ Dễ / Trung bình / Khó → Mức 1 / 2 / 3). File Excel / `.md` ghi số 1–10. Ma trận đề ngẫu nhiên nhập số câu theo 10 mức (`level1Count` … `level10Count`) và tối đa 10 **tag** (chuẩn hóa chữ thường, tối đa 50 ký tự). Ngân hàng lọc được theo độ khó và tag; import Excel có cột `Độ khó`, `Tag`.
- Một version gồm **câu cố định** (lượt thi nào cũng có) và các **quy tắc pool** (`ExamPoolRules`): tiêu chí **nhiều chuyên đề** / **nhiều mức độ khó** (D-61), **nhiều tag** (tối đa 10, chọn từ các tag đang gắn trên câu hỏi, chuẩn hóa như tag câu hỏi; câu mang một trong các tag là khớp), loại câu (để trống = không lọc), `DrawCount` câu bốc mỗi lượt (bốc chung từ mọi chuyên đề và mức đã chọn), `ScorePerQuestion`.
- **Giữ D-01:** khi thêm quy tắc (hoặc bấm "Làm mới"), các câu **đang hoạt động** khớp tiêu chí được **snapshot** vào `ExamQuestions` với `PoolRuleId` (câu ứng viên). Chấm điểm, sửa đáp án, hủy câu, thống kê vẫn chỉ đọc snapshot.
- Câu đã có trong version (cố định hoặc thuộc quy tắc khác) bị loại khỏi ứng viên → một lượt thi không gặp trùng câu. Tối đa **500** câu ứng viên mỗi quy tắc; vượt thì báo `POOL_TOO_LARGE` để admin lọc thêm.
- Chỉ sửa được khi version là DRAFT. Câu ứng viên không sửa điểm / xóa riêng lẻ (điểm theo quy tắc); đồng bộ nội dung vẫn dùng được.
- **Publish:** mỗi quy tắc phải có số câu ứng viên ≥ `DrawCount` (`POOL_TOO_SMALL`). `QuestionCount` = số câu cố định + Σ `DrawCount`; `MaxScore` = điểm câu cố định + Σ `DrawCount × ScorePerQuestion`; phiên bản `NONE` bỏ câu tự luận cố định và quy tắc loại Tự luận (mục 2.3). Mọi lượt thi có cùng số câu và cùng điểm tối đa.
- **Bắt đầu lượt thi:** câu cố định theo thứ tự trong đề, sau đó mỗi quy tắc (theo thứ tự quy tắc) bốc ngẫu nhiên `DrawCount` câu; rồi áp dụng xáo (mục 4.7) nếu bật. Bộ câu được chốt vào `AttemptQuestions`.
- **Xem trước:** bốc thử một bộ; bản nháp có pool thiếu câu thì bốc hết số đang có (không báo lỗi).
- Clone đề / tạo version mới sao chép cả quy tắc lẫn câu ứng viên.
- **Tối đa một câu mỗi nhóm biến thể (D-106):** một lượt thi không có hai câu bốc cùng nhóm, tính trên mọi quy tắc của đề, và không bốc câu cùng nhóm với câu cố định. Câu không có nhóm coi như một nhóm riêng. Bốc chọn nhóm trước rồi mới chọn câu, nên nhóm nhiều câu không dễ trúng hơn.
  - Xếp trên cả đề (`VariantGroupDraw`), không bốc lần lượt: quy tắc 1 có nhóm X, Y còn quy tắc 2 chỉ có X thì quy tắc 1 luôn nhường X.
  - Chỉ đọc mã nhóm đã chụp. Nhóm trong kho đổi sau đó thì thẻ quy tắc của bản nháp nhắc "Làm mới" (`variantGroupsChanged`), không chặn publish; phiên bản đã publish không đổi.
  - **Học viên luôn vào thi được:** phiên bản cũ không đủ câu khác nhóm thì lấy tối đa số câu khác nhóm, phần thiếu bốc như trước.
  - Ma trận bốc cố định bốc mọi mục, mọi mức trong một lần theo cùng quy tắc. Không đủ câu khác nhóm → `INSUFFICIENT_VARIANT_GROUPS`, không thêm câu nào.
  - Không áp dụng cho đề luyện cá nhân (D-64, D-68).
- **Bốc từ một ngân hàng nhỏ (D-81):** quy tắc có thêm tiêu chí ngân hàng nhỏ, kết hợp VÀ với các tiêu chí khác, cả lúc thêm lẫn lúc "Làm mới".
  - Không chọn loại câu thì **bỏ qua câu tự luận**; muốn bốc tự luận phải chọn loại câu Tự luận. Áp dụng cho cả đề tính điểm và đề luyện (D-93): ở form bốc từ file, chỉ cách "Theo loại câu" bốc được tự luận, hai cách kia ghi số câu bị bỏ qua.
  - Không đủ câu thì từ chối ngay khi thêm (`INSUFFICIENT_POOL_CANDIDATES`). Quy tắc thường vẫn chỉ bị chặn lúc publish. "Làm mới" không bị từ chối; thiếu câu thì chặn lúc publish.

### 4.9 Địa chỉ trang đề theo tên (D-91)

Trang đề của học viên mở được bằng địa chỉ theo tên, gọi là **slug**: `/student/exams/{slug}`. Server sinh slug, không nhận từ client.

**Đổi tên đề thành slug**, theo thứ tự:

1. Bỏ dấu; `đ` thành `d`, `Đ` thành `D`. Giữ hoa / thường như tên đề.
2. Chỉ giữ `A-Z a-z 0-9`; mỗi đoạn ký tự khác thành một dấu `-`; bỏ `-` ở hai đầu.
3. Dài quá 100 ký tự thì cắt ở cuối từ gần nhất.
4. Không còn ký tự nào thì dùng mã đề; vẫn rỗng thì dùng `de-thi`.
5. Là `assigned`, `sections` (địa chỉ đã dùng) hoặc có dạng GUID thì thêm `de-` ở đầu.
6. Trùng với đề khác (không phân biệt hoa / thường) thì thêm số nhỏ nhất còn trống, từ `-2`.

| Tên đề | Slug |
|---|---|
| `Đề HK2 Toán 12 THPT Số 1 Ngô Gia Tự - Đắk Lắk 2025-2026` | `De-HK2-Toan-12-THPT-So-1-Ngo-Gia-Tu-Dak-Lak-2025-2026` |
| `Mục tiêu 6,5+ & 7.0` | `Muc-tieu-6-5-7-0` |
| `Assigned` | `de-Assigned` |

**Khi nào đặt:**
- Một lần, lúc đề phát hành lần đầu. Đề nháp chưa có slug; bản sao có slug riêng khi được phát hành.
- Sau đó không đổi: sửa tên, đóng, mở lại, phát hành phiên bản mới đều giữ nguyên. Đổi tên rồi thì link vẫn mang tên cũ.
- Hai người cùng lúc phát hành hai đề cùng tên thì cả hai thành công, slug khác nhau.
- Đề phát hành trước D-91 được điền slug khi nâng cấp; đề tạo trước nhận slug không có số (`09` mục 5.7). Đề đã phát hành mà còn thiếu slug thì phát hành phiên bản mới cũng đặt slug.
- Đề luyện cá nhân (mục 5.5, 5.6) không có slug.
- Xóa đề thì slug được dùng lại: đề mới cùng tên có thể nhận slug đó, link cũ khi ấy mở đề mới, theo quyền của đề mới.

**Khi mở:**
- Link mã dài vẫn mở được; trang tự đổi địa chỉ sang slug. Gõ slug sai hoa / thường cũng mở được.
- Slug đoán được nên không cấp quyền: slug không tồn tại, đề nháp và đề không được làm (mục 5) đều trả cùng một 404 `EXAM_NOT_FOUND`.
- Bắt đầu làm bài vẫn chỉ nhận mã dài.

## 5. Quyền dự thi (D-10)

- `Exam.AccessMode`:
  - `PUBLIC`: mọi user đang hoạt động có role `STUDENT`.
  - `ASSIGNED`: chỉ những user được gán trực tiếp, hoặc thuộc một nhóm / lớp học được gán (bảng `ExamAssignments`).
- Nhóm người dùng (`UserGroups`, `UserGroupMembers`) do admin quản lý. Một user có thể thuộc nhiều nhóm. **Giao diện nhóm đang ẩn** (`Features.userGroups = false`); API, dữ liệu và quyền dự thi theo nhóm vẫn hoạt động.
- **Cài đặt riêng của dòng gán (D-78):** lớp và học viên có giờ đóng (`CloseAt`) và `ReviewPolicy` riêng, học viên có thêm ghi chú tối đa 500 ký tự. Để trống = theo lớp, không có thì theo đề. Dòng gán theo nhóm không có cài đặt riêng. Bỏ gán rồi gán lại thì mất cài đặt.
  - Giờ riêng phải sau `StartAt` và không muộn hơn `EndAt`; đặt ở quá khứ được phép (đóng ngay). Sửa `EndAt` sớm hơn giờ riêng thì giờ hiệu lực tự lùi theo. Đề `PUBLIC` bỏ qua giờ riêng.
  - **Giờ đóng của một học viên:** giờ của dòng gán trực tiếp; không có thì giờ muộn nhất trong các lớp đang hoạt động được gán mà học viên thuộc (lớp để trống tính bằng `EndAt`, bỏ qua nhóm); không thuộc lớp nào thì `EndAt`. Không bao giờ vượt `EndAt`.
  - **Giờ đóng cuối của đề** = giờ muộn nhất của mọi dòng gán, không tính lớp và nhóm đã tắt; còn dòng không giới hạn thì chưa có. Đề `PUBLIC` là `EndAt`. Chỉ dùng cho chính sách xem lại (mục 7).
  - Gán, bỏ gán, sửa từng dòng và đổi "Người được thi" đều khóa dòng đề, nên hai người cùng thao tác không làm mất dòng của nhau. Đề `ASSIGNED` không còn ở trạng thái nháp phải còn ít nhất một dòng gán.

### 5.1 Lớp học (sau MVP, đã làm, D-28)

- Lớp (`Classrooms`): mã lớp duy nhất (2–50 ký tự `A-Z a-z 0-9 . _ -`, không đổi sau khi tạo), tên, năm học, ngày bắt đầu / kết thúc (ngày kết thúc ≥ ngày bắt đầu), mô tả.
- Học viên ↔ lớp là quan hệ **nhiều-nhiều** (`ClassroomStudents`): một học viên học nhiều lớp, một lớp có nhiều học viên. Chỉ user có role `STUDENT` mới được thêm vào lớp; tối đa 500 người mỗi lần thêm; thêm trùng thì bỏ qua.
- Đề `ASSIGNED` có thể gán cho lớp. Học viên thấy đề khi là thành viên **hiện tại** của một lớp **đang hoạt động** được gán. Rút khỏi lớp hoặc tắt lớp thì mất quyền thấy / bắt đầu đề đó; lượt thi và kết quả đã có vẫn giữ nguyên (D-16).
- **Xóa lớp** (xóa cứng lớp và các dòng `ClassroomStudents`, có audit `CLASSROOM_DELETED` lưu mã, tên và danh sách học viên): chỉ khi lớp không còn được gán cho đề thi nào; nếu còn → 409 `CLASSROOM_IN_USE`, admin bỏ gán lớp khỏi đề trước hoặc tắt lớp (`IsActive = 0`). Lớp không gắn với lượt thi / kết quả nên xóa không ảnh hưởng điểm hay snapshot (D-16 không áp dụng cho lớp).
- Học viên chỉ thấy các lớp đang hoạt động trong "Lớp của tôi", và chỉ lọc được đề theo lớp mình thuộc về.
- Xem lớp cần `Class.View`, quản lý lớp cần `Class.Manage`; gán đề cho lớp vẫn dùng `Exam.Assign`.
- Lớp đã có buổi điểm danh (mục 5.2) không xóa được → 409 `CLASSROOM_IN_USE`; tắt lớp thay vì xóa.

### 5.1a Báo cáo điểm trung bình tháng của lớp

- Chọn tháng (giờ nghiệp vụ `App:BusinessTimeZone`). Lấy các **học viên hiện tại** của lớp và kết quả nộp bài (`ExamResults.SubmittedAt` trong tháng) của các đề **đã phát hành được gán cho lớp**.
- Một đề làm nhiều lần trong tháng: chọn một kết quả theo `RetakeScoringPolicy` của đề (`HIGHEST` = tỉ lệ điểm cao nhất, `LATEST` = lần nộp cuối).
- Điểm mỗi bài quy về **thang 10**: `TotalScore / MaxScore × 10`, làm tròn 2 chữ số (đề có tổng điểm khác nhau vẫn cộng được).
- **Điểm trung bình** = tổng điểm thang 10 các bài ÷ số bài, làm tròn 2 chữ số. Bài còn câu tự luận chờ chấm (`PendingManualCount > 0`) vẫn hiện, ghi "Chờ chấm", **không** tính vào trung bình. Chưa có bài → ĐTB trống.
- Học viên xếp ĐTB **cao → thấp**, người chưa có ĐTB xuống cuối (cùng ĐTB thì theo họ tên). ĐTB cả lớp = trung bình ĐTB của những học viên có điểm.
- Xuất Excel: sheet "Chi tiết" (mỗi học viên: thông tin, bảng ngày / đề / điểm, dòng tổng kết) và sheet "Xếp hạng". Quyền `Class.View`.

### 5.2 Điểm danh & BTVN theo buổi (D-31)

"BTVN" ở mục này là bài giao trên lớp, giáo viên tự chấm. Nó không liên quan tới nút "Bài tập về nhà" của bài giảng (mục 5.2e).

- **Ai điểm danh:** người có `Attendance.Take` điểm danh các lớp mình là **giáo viên chủ nhiệm** (`HomeroomTeacherId`); thêm `Attendance.ManageAll` thì điểm danh mọi lớp. Lớp ngoài phạm vi → 404 `CLASSROOM_NOT_FOUND`. Danh sách lớp chỉ gồm lớp đang hoạt động (tối đa 100).
- **Buổi học** = một lớp + một ngày (lịch Việt Nam). Mỗi lớp tối đa một buổi mỗi ngày; buổi được tạo ở lần lưu đầu tiên. Không điểm danh ngày tương lai (cho lệch 1 ngày vì múi giờ) → 400, trường `date`.
- Mỗi buổi có **nội dung bài học** (≤ 500 ký tự), **BTVN giao cho buổi sau** (`NextHomework`, ≤ 1000), hạn nộp (≤ 200) và chú ý (≤ 1000).
- **BTVN giao cho buổi sau** là chữ giáo viên gõ. Nó chỉ hiện ở trang Điểm danh, báo cáo và tin Zalo cho phụ huynh, file Excel của buổi. Cổng học viên **không** hiện và API học viên không trả trường này.
- **Điểm BTVN** (`HomeworkScore`) do giáo viên nhập tay ở trang Điểm danh. Điểm thi, điểm đề luyện **không** tự chuyển sang; link "Bài tập về nhà" của bài giảng (mục 5.2e) cũng không sinh ra điểm. Người dùng quyết định giữ nguyên cách này (23/12/2026).
- Mỗi học sinh trong buổi: trạng thái `PRESENT` (có mặt) / `LATE` (đi muộn) / `ONLINE` (học trực tuyến, tính là có tham gia) / `EXCUSED` (vắng có phép) / `UNEXCUSED` (vắng không phép) hoặc chưa điểm danh (NULL); mức BTVN `EXCELLENT` / `DONE` / `PARTIAL` / `MISSING` hoặc chưa chấm; **điểm BTVN 0–10, tối đa 2 chữ số thập phân** (`decimal`); nhận xét ≤ 5000 ký tự (nhận xét chung của nhóm cũng ≤ 5000). Sai → 400 (`SCORE_INVALID`, …).
- **Điểm KTĐG** (kiểm tra đánh giá) của từng học sinh trong buổi: 0–10, tối đa 2 chữ số thập phân, giáo viên nhập tay (`AssessmentScore`), độc lập với điểm BTVN; hiện ở báo cáo học tập ngày. Trên bảng điểm danh, cột chọn mức BTVN được thay bằng cột nhập điểm KTĐG; mức BTVN vẫn được gợi ý tự động theo điểm BTVN khi chưa chọn.
- **Danh sách học sinh** của buổi = thành viên hiện tại của lớp + học sinh đã rời lớp nhưng còn dữ liệu ở buổi đó (`inClass = false`). Chỉ ghi được cho hai nhóm này; học sinh khác → 400, trường `records`. Thứ tự STT theo tên gọi (từ cuối của họ tên), rồi họ tên — theo collation `vi-VN`.
- **Lưu tự động:** client gửi nội dung buổi + các học sinh vừa đổi; server ghi đè dòng của từng học sinh (lần lưu sau thắng). Hai người lưu buổi mới cùng lúc → 409, client lưu lại. Không audit từng lần lưu (giống lưu đáp án, docs/07 mục 9); mỗi dòng có `UpdatedBy` / `UpdatedAt`.
- **Làm mới buổi học:** đưa mọi học sinh về chưa điểm danh, xóa nội dung buổi; giữ dòng dữ liệu (không xóa cứng), audit `ATTENDANCE_SESSION_RESET` lưu giá trị cũ.
- **Liên hệ phụ huynh** (`StudentContacts`: tên, số điện thoại 8–20 ký tự gồm chữ số `+ . -` khoảng trắng) do giáo viên sửa cho học sinh **đang trong lớp** mình; audit `STUDENT_CONTACT_UPDATED`. Dùng cho nút gọi (`tel:`) và Zalo (`zalo.me/<số>`).
- **Lịch sử tháng của học sinh:** mỗi buổi của lớp trong tháng một dòng; **ĐTB tháng** = trung bình điểm BTVN các buổi có điểm; **xếp hạng** trong lớp theo ĐTB tháng (bằng điểm thì cùng hạng; học sinh không có điểm nào không xếp hạng).
- **Xuất Excel:** sheet buổi đang xem + sheet tổng hợp tháng (mỗi ô `C/M/P/K` / điểm).
- **Báo cáo Zalo phụ huynh** (chi tiết / ngắn gọn, tuyên dương BTVN ≥ 8,5 hoặc Xuất sắc) và tổng kết tháng được soạn ở trình duyệt để giáo viên sao chép; nút này vẫn có và không gửi tin. Việc **gửi tự động** nằm ở mục 5.2a.

- **Phân loại và nhận xét chung (D-47):** cột "Phân loại" (Nhóm 1–5 hoặc trống) cạnh cột điểm. Xếp theo STT thì học sinh cùng loại tự đứng cạnh nhau (Nhóm 1 → 5, chưa phân loại cuối) ; nhận xét chung của từng nhóm nhập ở khối "Nhận xét chung từng nhóm" cuối trang (D-51), cột Nhận xét trong bảng là nhận xét riêng, nhập được cho mọi học sinh (D-77). Báo cáo / tin Zalo: học sinh có nhóm ghi **nhận xét riêng trước, nhận xét chung của nhóm sau**, mỗi phần một dòng, phần trống thì bỏ; tin ZNS không giữ xuống dòng nên hai phần cách nhau một dấu cách. Học sinh chưa có nhóm chỉ có nhận xét riêng. **Buổi học trước mốc `App:CombinedCommentFrom`** giữ cách cũ (D-55): ô nhận xét riêng bị khóa khi đã chọn nhóm và báo cáo, tin Zalo, lịch sử tháng chỉ dùng nhận xét nhóm. Server trả `combinesComments` cho từng buổi. File Excel của buổi luôn ghi nhận xét riêng (file nội bộ). "Làm mới buổi học" xóa cả phân loại, 5 nhận xét chung, hạn nộp và chú ý.

- **Báo cáo điểm danh đầu giờ** (nút cạnh "Báo cáo học tập", theo mẫu EduCheck Pro): ảnh phiếu sĩ số của lớp — tiêu đề lớp, ngày, giờ cập nhật, số tham gia (đúng giờ + đi muộn + online) / sĩ số, tổng 5 trạng thái, danh sách chia đều 2 bảng (tùy chọn xếp Đúng giờ → Online → Đi muộn → Vắng có phép → Vắng không phép → Chưa điểm danh; chỉ hiện học sinh đã điểm danh), lời nhắn cuối phiếu sửa được. Chép ảnh vào bộ nhớ tạm để dán Zalo hoặc tải PNG; không lưu gì thêm.

### 5.2a Gửi tin Zalo tự động cho phụ huynh (D-45)

- **Ai gửi:** người có `Zalo.Send` (vai trò `TEACHER` có mặc định) cho lớp mình chủ nhiệm; `Attendance.ManageAll` mở rộng ra mọi lớp. Lớp ngoài phạm vi → 404 `CLASSROOM_NOT_FOUND`. Nút "Gửi Zalo tự động" nằm ở trang Điểm danh và chờ lưu xong điểm danh trước khi mở.
- **Kênh:** ZNS của Zalo OA, gửi theo số điện thoại phụ huynh; mỗi tin điền các tham số của mẫu đã được Zalo duyệt. Hệ thống không gửi tin tự do ngoài mẫu.
- **Loại tin:**
  - `DAILY_REPORT` — cần `sessionDate`. Mỗi học sinh **đang trong lớp và đã điểm danh** một tin riêng, dữ liệu lấy từ buổi học: tên phụ huynh, tên học sinh, lớp, ngày, trạng thái điểm danh, điểm BTVN, nhận xét, nội dung buổi học, BTVN giao thêm; giáo viên nhập thêm hạn nộp và chú ý.
  - `ANNOUNCEMENT` — cần `content` (≤ `Zalo:MaxParamLength`, mặc định 200 ký tự), gửi cả lớp; phụ huynh dùng chung một số điện thoại chỉ nhận **một** tin.
- **Người nhận:** số điện thoại phải là di động Việt Nam (`0912…`, `+84912…`, `84912…` đều được; chuẩn hóa thành `84` + 9 số). Bị bỏ qua và báo lý do: `NO_PHONE`, `INVALID_PHONE` (số bàn / sai), `NOT_MARKED` (chưa điểm danh), `DUPLICATE_PHONE` (thông báo chung), `NOT_SELECTED` (khi chỉ chọn một số học sinh). Không còn ai đủ điều kiện → 422 `ZALO_NO_RECIPIENTS`.
- **Xem trước** (`preview`) trả danh sách người nhận và dữ liệu điền mẫu của từng người trước khi gửi; giao diện bắt xác nhận ("không thu hồi được, có thể tính phí").
- **Chống gửi trùng:** báo cáo của một buổi đã có đợt gửi (còn tin chưa hủy) thì tạo đợt mới trả 409 `ZALO_ALREADY_SENT` trừ khi `force = true` (giao diện hỏi lại). Tin lỗi **không** tự gửi lại; giáo viên bấm "Gửi lại tin lỗi". Giá trị tham số dài hơn giới hạn bị cắt kèm "…"; trường trống thành "-" vì ZNS không nhận tham số rỗng.
- **Vòng đời tin:** `PENDING → SENDING → SENT | FAILED`; `PENDING → CANCELLED` (giáo viên hủy đợt); `FAILED → PENDING` (gửi lại). Job nhận tin bằng `UPDATE … WHERE Status = 'PENDING'` nên hủy và gửi lại không đua với nhau (cột `Status` là concurrency token → 409 nếu trùng lúc). Tin `SENDING` quá 5 phút (job chết giữa chừng) → `FAILED` / `INTERRUPTED`.
- **Dữ liệu cá nhân:** audit (`ZALO_BROADCAST_CREATED` / `_RETRIED` / `_CANCELLED`) chỉ ghi số lượng, không ghi số điện thoại hay nội dung. Log `Log`-provider che số điện thoại.

**Quy tắc chung của quyền dự thi (mục 5):**
- Danh sách đề của học viên chỉ gồm những đề họ có quyền thi. Gọi API cho đề không có quyền → **404** (không để lộ đề có tồn tại).
- Tự đăng ký: giá trị khởi đầu lấy từ cấu hình `Auth:AllowSelfRegistration` (`true` ở Development, `false` ở Production). Admin bật / tắt được lúc chạy ở trang Người dùng (`PATCH /api/users/registration-setting`); giá trị này lưu ở `SystemSettings` và **thắng cấu hình**, có audit `REGISTRATION_POLICY_CHANGED`.

### 5.2b Nhắn Zalo từng phụ huynh (miễn phí, bán tự động)

**Hiện đang ẩn trên giao diện** (`Features.zaloPerParent = false` trong `src/constants/features.ts`); phần dưới mô tả hành vi khi bật lại.

- Nút **"Nhắn từng PH"** ở trang Điểm danh, không cần quyền `Zalo.Send` và không cần OA / ZNS. Thầy cô gõ nội dung **một lần** (mẫu "Thông báo chung" hoặc "Báo cáo buổi học"), chèn chỗ trống `{phụ huynh}`, `{học sinh}`, `{lớp}`, `{ngày}`, `{điểm danh}`, `{BTVN}`, `{điểm}`, `{nhận xét}`, `{nội dung}`, `{bài tập}`; phần mềm điền theo từng học sinh (thiếu tên phụ huynh → "em <tên học sinh>", thiếu dữ liệu → "—").
- Số điện thoại lấy từ `StudentContacts.ParentPhone`. Bấm vào **số điện thoại** phụ huynh: tin của đúng học sinh được sao chép và mở `https://zalo.me/<số>` (Zalo PC / app); thầy cô dán và tự bấm gửi từ Zalo của mình. Zalo không cho điền sẵn nội dung qua link; gửi tự động tới số điện thoại chỉ có qua ZNS (5.2a, tính phí). Server chạy http thì sao chép dùng `execCommand` vì không có Clipboard API.
- Thầy cô tự tích ô **"Đã gửi"** sau khi gửi; đánh dấu theo lớp + ngày chỉ lưu trên trình duyệt (localStorage) để tránh nhắn trùng; không ghi gì vào server.

### 5.2c Bảng tổng hợp điểm BTVN tháng của lớp

- Cùng phạm vi với điểm danh: quyền `Attendance.Take`, giáo viên chủ nhiệm xem lớp mình; `Attendance.ManageAll` xem mọi lớp; lớp ngoài phạm vi → 404.
- **Cột buổi** (B1, B2, …): các buổi điểm danh trong tháng (`SessionDate`) có ít nhất một học viên được chấm điểm BTVN. Mỗi học viên hiện tại của lớp một dòng; buổi học viên không có điểm ghi **KP** (không nộp).
- **TB BTVN (1)** = tổng điểm BTVN ÷ **số buổi của tháng** (buổi KP tính 0), làm tròn 2 chữ số. Tháng chưa có buổi nào → trống.
- **KT tháng (2)**: điểm kiểm tra cuối tháng giáo viên nhập cho từng học viên (0–10, tối đa 2 chữ số thập phân; để trống = xóa), lưu ở `MonthlyHomeworkScores`, có audit `MONTHLY_HOMEWORK_SCORE_UPDATED`.
- **TB tháng** = ((1) + (2)) ÷ 2, làm tròn 2 chữ số; chưa có KT tháng thì trống.
- **Xếp loại** theo TB tháng: ≥ 8,5 Xuất sắc; ≥ 7 Khá; ≥ 5 Đạt; dưới 5 Cần cố gắng; chưa có KT tháng = Chờ KT.
- Xếp TB tháng **cao → thấp** (chưa có TB tháng xuống cuối, theo TB BTVN). **Hạng**: cùng TB tháng thì đồng hạng, hạng sau nhảy cóc (1, 2, 2, 4).
- Xuất Excel: một sheet "Tổng hợp" cùng bố cục với màn hình.

### 5.2d Bảng điểm lớp theo tháng (D-74)

Trang **Lớp học** (người có `Attendance.Take`, cùng phạm vi lớp với điểm danh) mở bảng điểm theo tháng của lớp chọn ở thanh trên. Người có `Class.Manage` có nút "Chỉnh sửa" (đổi tên, xóa, tạo lớp, "Xem danh sách lớp đầy đủ"); người chỉ có `Class.View` có nút "Xem danh sách lớp đầy đủ". Trang chi tiết lớp có tab "Bảng điểm".

- Cột = mọi buổi điểm danh của lớp trong tháng; mỗi buổi hai ô **KT** (điểm KTĐG) và **BT** (điểm BTVN). Buổi vắng có / không phép gộp thành một ô "Vắng CP / Vắng KP".
- **Điểm TB buổi** = trung bình mọi đầu điểm KTĐG và BTVN trong tháng, **bỏ qua buổi vắng** (khác bảng tổng hợp BTVN 5.2c, nơi buổi không nộp tính 0).
- **Điểm KT tháng** nhập ngay trong bảng, dùng chung với điểm cuối tháng của bảng tổng hợp BTVN (`MonthlyHomeworkScores`).
- **Điểm tháng** = (Điểm TB buổi + KT tháng) ÷ 2; thiếu một trong hai thì lấy cái còn lại.
- **Hạng**: học sinh đã có KT tháng xếp trước, trong mỗi nhóm theo điểm tháng; đồng điểm đồng hạng (1, 2, 2, 4); chưa có điểm tháng thì không xếp hạng.
- Lọc: điểm tháng dưới 5, nghỉ từ 2 buổi, chưa có KT tháng. **Báo cáo tháng** vẽ ảnh (top 3, điểm từng buổi = TB KTĐG và BTVN, V = vắng) để chép vào Zalo hoặc tải PNG; chọn đoạn dòng để chụp từng phần.

### 5.4 Chấm công, lương giáo viên và thời khóa biểu (D-57)

- **Ai:** quản lý có `Payroll.Manage` (chấm công, đơn giá, tổng hợp, xuất Excel) và `Timetable.Manage` (xếp thời khóa biểu). Giáo viên / trợ giảng (vai trò `TEACHER` / `TEACHING_ASSISTANT`) xem **phiếu lương và lịch dạy của mình** ở trang "Lịch dạy & lương của tôi". Riêng **trợ giảng** còn tự chấm công và ghi chú tháng cho **dòng của mình** ở trang này, không cần `Payroll.Manage` hay mật khẩu cấp 2; ca dạy thay, thưởng và đơn giá vẫn do quản lý nhập. Giáo viên chỉ xem (gọi API tự chấm công → 403). Trợ giảng chưa có quyền nào thì đăng nhập vào thẳng trang này.
- **Chấm công theo tháng dương lịch**, 3 bảng: THCS, THPT, Tăng cường (giáo viên × ngày). Ô ghi số ca (`1`, `1,5`…, 0–10), `x` = nghỉ phép, `TC` = 1 ca tăng cường ghi ngay ở bảng THCS / THPT. Ô tự lưu; giá trị sai bị báo, không lưu. Mỗi tháng mỗi người thêm **số ca dạy thay** và **thưởng** (số âm = khấu trừ).
- **Lương:** Lương THCS = ca THCS × đơn giá ca chính; Lương THPT = (ca THPT + dạy thay) × đơn giá ca chính; Lương TC = (ca bảng TC + số ô `TC`) × đơn giá TC; **Thực lĩnh** = lương cứng + tổng ba khoản + thưởng. Làm tròn tới đồng. **Lương cứng** là số tiền cố định mỗi tháng đặt riêng từng người (mặc định 0), không phụ thuộc số ca hay ngày nghỉ; "Áp dụng cho toàn bộ GV" chỉ đổi đơn giá ca, giữ nguyên lương cứng.
- **Đơn giá:** mỗi người một đơn giá ca chính + một đơn giá ca TC (kèm chức danh, ghi chú). Chưa đặt thì dùng đơn giá mặc định; "Áp dụng cho tất cả" ghi đè đơn giá của mọi người. Đổi đơn giá thì bảng lương **mọi tháng** tính lại theo đơn giá mới (chưa có lịch sử đơn giá / khóa kỳ).
- **Xóa dữ liệu tháng:** xóa mọi ô chấm công, dạy thay, thưởng của tháng; giữ đơn giá; có nhật ký `TIMESHEET_MONTH_CLEARED`.
- **Thời khóa biểu** theo tuần: **mỗi tuần một lịch riêng** (`WeekStart` = Thứ 2), chuyển tuần trước / sau, chọn ngày bất kỳ; **sao chép** lịch một khối từ tuần khác về tuần đang xem hoặc từ tuần đang xem sang tuần khác (lịch khối đó ở tuần đích bị thay, có cảnh báo; trùng phòng / người với khối kia ở tuần đích → 409 `COPY_CONFLICT`). Mỗi ô: thứ × khung giờ × phòng; ô Lớp chọn trong danh sách lớp đã có (mục Lớp học), ô Phòng chọn trong danh sách phòng đã khai báo của khối. **Không có dữ liệu cố định:** người dùng tự tạo các thứ trong tuần, danh sách phòng từng khối và các khung giờ; chưa tạo thì bảng trống. Xếp lớp vào thứ / phòng chưa có thì tự thêm vào bố cục. Bỏ một thứ, phòng hoặc khung giờ thì **xóa luôn** các lớp đã xếp ở đó **từ tuần đang xem trở đi** (các tuần trước giữ nguyên làm lịch sử) (giao diện báo trước số lớp bị xóa và bắt xác nhận); nút "Xóa hết lịch" xóa mọi lớp của một khối trong tuần đang xem, giữ nguyên thứ / phòng / khung giờ. Mỗi lớp: khối THCS / THPT, môn, lớp / nhóm, phòng, 1 giáo viên đứng lớp (chỉ tài khoản vai trò Giáo viên), tối đa 2 trợ giảng (chỉ vai trò Trợ giảng), đánh dấu ca tăng cường. **Chặn** trùng phòng và một người bị xếp hai nơi trong cùng ca. Thời khóa biểu **chưa tự sinh** chấm công: quản lý vẫn ghi ô chấm công.
- Tuần này / tuần sau còn trống thì tự lấy lịch tuần gần nhất có lịch trong 8 tuần trước, mỗi tuần một lần. Tuần đã xóa lịch, kể cả hết lớp do bỏ thứ, phòng hoặc khung giờ, thì không tự chép lại (D-88).

### 5.2e Cổng học viên: Điểm tháng, xếp hạng, đề được giao (D-75)

- **Thẻ Điểm tháng** (trang Thông tin): lấy từ bảng điểm lớp của tháng (mục 5.2d) cho chính học viên: Điểm tháng, hạng / sĩ số, điểm KT tháng, ĐTB ĐGĐG và ĐTB BTVN (trung bình các điểm có, bỏ buổi vắng). Top 3 lớp chỉ hiện họ tên và điểm tháng, không lộ điểm từng buổi của bạn khác.
- **Bảng điểm theo đề** (trang Thông tin): các lượt đã nộp **và được xem điểm** trong tháng (giờ Việt Nam), mỗi đề lấy lượt nộp gần nhất; lấy bằng `GET /api/student/history?month=` nên đủ bài của tháng dù có trên 100 lượt thi (D-76); điểm quy về thang 10 từ `Percentage`. Số câu đúng chỉ trả khi được xem điểm.
- **Đánh giá** theo điểm thang 10: < 5 Chưa đạt, < 7 Đạt, ≤ 8 Khá, < 9 Tốt, còn lại Xuất sắc (dùng ở bảng điểm theo đề và Lịch sử thi).
- **Bảng xếp hạng tháng** (Phòng luyện): chỉ so với các bạn cùng lớp đang hoạt động của mình. Xếp theo điểm TB thang 10 của các bài được xem điểm, rồi số đề khác nhau đã nộp trong tháng (D-84; bỏ lượt hủy, bài còn chờ chấm tự luận, đề tự luyện cá nhân); bằng cả hai thì cùng hạng, chưa có điểm nào được xem thì xếp cuối.
- **Các đề được giao**: mọi đề chấm điểm (`GRADED`) học viên thấy được, cộng đề luyện được gán cho học viên (trực tiếp, qua lớp hoặc nhóm; D-86). Đề luyện đã làm có thêm liên kết "Làm lại" khi đề còn mở. (API lọc `assigned=true`, giao diện tải lần lượt các trang 100 đề, tối đa 1.000 đề, quá thì ghi rõ chỉ hiện các đề đầu). Mỗi đề có đúng một trong 5 trạng thái, xét theo thứ tự:
  1. **Đang làm**: có lượt đang làm.
  2. **Đã nộp**: có lượt đã nộp, kể cả trên phiên bản cũ. Phát hành phiên bản mới không đưa đề về Chưa làm, chỉ thêm liên kết "Làm phiên bản mới" khi đề còn mở. Lượt bị hủy không tính.
  3. **Quá hạn**: hết hạn hoặc đề đã đóng mà chưa nộp.
  4. **Sắp mở**: chưa tới giờ mở.
  5. **Chưa làm**: còn lại.

  "Cần làm" = Chưa làm + Đang làm; số này ở ô trong Phòng luyện và ở trang danh sách luôn bằng nhau. Nút lọc: Tất cả, Cần làm, Đã nộp, Quá hạn (đề sắp mở chỉ có trong Tất cả).


  Hạn nộp là giờ đóng áp dụng cho học viên (giờ riêng của dòng gán nếu có, D-78): tô cam khi đề thuộc Cần làm, tô đỏ khi Quá hạn, không tô ở trạng thái khác. Đề bị đóng tay trước hạn ghi "Đã đóng"; không có hạn ghi "Không giới hạn".

  Cột giáo viên giao / ngày giao lấy từ dòng gán **áp dụng cho học viên** (gán trực tiếp, qua lớp hoặc nhóm của mình), **lấy dòng gán mới nhất** (D-86); đề công khai không gán cho mình thì để trống, không lộ người giao của lớp khác (D-76).

  Danh sách xếp đề giao sau lên đầu; đề không có ngày giao xếp sau (D-86).
- **Nhật ký học tập & Điểm danh** (trang Thông tin): mỗi buổi điểm danh của tháng một dòng, mới nhất trước, mặc định 4 buổi ("Xem tất cả"). Cột Đề luyện / Video lấy từ bài giảng của lớp tạo cùng ngày buổi học (giờ Việt Nam) hoặc có tên bắt đầu bằng ngày đó (dd/MM/yyyy). "Xem nhận xét" mở báo cáo tháng (tổng kết và nhận xét từng buổi, không có biểu đồ).
- **Phòng luyện**: nút lọc theo mục gốc; mỗi ô có thanh tiến độ = số đề đã nộp ít nhất một lượt / số đề học viên thấy (gồm mục con).
- **Lịch sử thi**: hai khung "Đề chấm điểm" và "Đề luyện" (kèm số lượt), sắp xếp theo Điểm / Đánh giá trên các dòng đã tải ("Xem thêm" tải tiếp).
- **Màn xem bài giảng**: thanh trên có cụm bật / tắt "Video" và "Tài liệu" (luôn còn ít nhất một khung), "Luyện đề", "Bài tập về nhà" và nút ✕ đóng. Khung bên phải có các thẻ Tài liệu PDF / Bài tập về nhà / Luyện đề. Học viên bấm "Luyện đề" thì đề mở (hoặc tiếp tục lượt đang làm) và làm ngay trong khung bên phải, không rời trang video; nộp xong hiện điểm (nếu được xem), "Xem kết quả chi tiết" (tab mới) và "Làm lại" (hỏi trước khi xóa kết quả cũ, D-38). Mọi quy tắc làm bài (tự lưu, nộp idempotent, chấm ở server) giữ nguyên.
- **"Bài tập về nhà" của bài giảng chỉ là link tài liệu** (`VideoLessons.HomeworkUrl`, Google Drive / Docs, D-39): học viên xem PDF hoặc mở trong Drive. Không làm bài, không nộp, không chấm trên hệ thống; muốn học viên làm và có điểm thì gắn đề luyện vào bài giảng ("Luyện đề") hoặc giao đề. Người dùng quyết định tạm giữ nguyên (23/12/2026).
- **Video bài giảng**: bảng 20 bài/trang, lọc theo từ khóa, chuyên đề, lớp của tôi và tháng (ngày tạo bài, giờ Việt Nam). Học viên chỉ thấy và mở được bài đang bật, là bài chung hoặc gắn với một lớp **đang hoạt động** của mình; danh sách, trang xem và "Luyện đề" dùng cùng quy tắc, khác thì 404.

### 5.2f Phòng học Zoom của lớp (D-109)
- Mỗi lớp tối đa một phòng. Nhận link mời `https://…zoom.us/j/<số phòng>` hoặc số phòng 9–11 chữ số; link ngoài zoom.us / zoom.com bị từ chối. Link có `pwd=…` thì dùng luôn giá trị đó làm mật mã khi vào phòng; chỉ nhập số phòng thì phải nhập mật mã riêng. Mật mã không ghi vào nhật ký.
- **Đặt, đổi, gỡ phòng:** người có `Class.Manage` hoặc `Attendance.ManageAll`, và giáo viên chủ nhiệm của lớp.
- **Vào phòng:** những người trên và học viên của lớp đang hoạt động. Người khác nhận 404. Tên hiện trong phòng là họ tên trong hệ thống.
- Lối vào: học viên ở trang Thông tin, chỉ hiện phòng của lớp đang chọn; giáo viên ở trang Điểm danh và trang lớp.

### 5.3 Import tài khoản từ Excel

- File `.xlsx` (≤ 5 MB, tối đa **500** tài khoản): dòng đầu tiên có dữ liệu là tiêu đề, mỗi dòng bên dưới là một tài khoản.
  Cột nhận theo tiêu đề (không phân biệt hoa thường), thứ tự cột tùy ý. File mẫu có sheet `TaiKhoan`, `HuongDan`,
  `VaiTro` (bảng số vai trò) và `Lop` (lớp đang hoạt động). Sheet `TaiKhoan` chỉ có tiêu đề; ví dụ ở cuối sheet `HuongDan`.
- Cột: **Tên đăng nhập** (bắt buộc), **Mật khẩu**, **Họ tên** (bắt buộc), **Email**, **Vai trò**, **Lớp**, và ba cột liên hệ không bắt buộc **SĐT học sinh**, **Tên phụ huynh**, **SĐT phụ huynh** (D-43).
  - Mỗi dòng đi qua đúng validator của chức năng tạo user (tên đăng nhập, email, họ tên, chính sách mật khẩu).
  - Mật khẩu trống → sinh mật khẩu tạm 12 ký tự, trả về **một lần** trong kết quả import.
  - **Không bắt đổi mật khẩu** (`MustChangePassword = false` cho mọi tài khoản import, kể cả mật khẩu tạm): người dùng
    đăng nhập rồi tự đổi ở trang hồ sơ. Khác với admin tạo lẻ / đặt lại mật khẩu (vẫn bắt đổi).
  - Email trống → `<tên đăng nhập>@elearning.local` (email là bắt buộc và duy nhất trong hệ thống).
  - Vai trò ghi **số**: `0` = `ADMIN` (Quản trị viên), `1` = `TEACHER` (Giáo viên), `2` = `STUDENT` (Học viên), `3` = `TEACHING_ASSISTANT` (Trợ giảng, D-43); trống → `2`.
    Số khác → `ROLE_NOT_FOUND`. File mẫu có danh sách chọn ở cột này.
  - Lớp ghi **mã lớp** đang hoạt động (không phân biệt hoa thường), nhiều lớp cách nhau dấu phẩy. Chỉ xếp lớp cho tài khoản
    có vai trò `STUDENT` (như mục 5.1); người import phải có thêm quyền `Class.Manage`.
- Trùng tên đăng nhập / email với tài khoản đã có (`USERNAME_TAKEN`, `EMAIL_TAKEN`) hoặc trùng nhau trong file
  (`DUPLICATE_IN_FILE`) đều là lỗi dòng.
- **Tất cả hoặc không** (như import câu hỏi): kiểm tra trước (`dryRun`), có dòng lỗi thì không tạo tài khoản nào. Import thật
  tạo user, vai trò và xếp lớp trong **một transaction**, ghi một audit `USERS_IMPORTED`. Quyền: `User.Create`.

### 5.7 Kế toán học phí (D-72)

Trang Kế toán cần thêm mật khẩu cấp 2, dùng chung với trang Chấm công & lương (D-85).

- Mỗi học viên có **mức CK** 0–3. Mức 1–3 là số tiền cấu hình chung; mức 0 là miễn học phí (không tính vào phải thu, không có tháng nợ).
- Học phí một tháng = số tiền theo mức CK, hoặc số **sửa tay** của riêng tháng đó (đặt lại về theo CK được).
- Chưa có bản ghi thu của tháng = **chưa thu**. Đổi về "Chưa thu" thì xóa ngày thu, hình thức, người thu; ghi chú của tháng giữ nguyên. Ngày thu mặc định và tháng vào lớp tính theo giờ Việt Nam.
- **Tháng nợ** = các tháng từ tháng 9 (đầu năm học) hoặc tháng vào lớp đầu tiên (nếu muộn hơn) đến tháng đang xem mà chưa thu và học phí > 0.
- Tổng phải thu / đã thu tính theo **học viên**; bảng "Học phí theo lớp" tính theo từng lớp.
- **Tên và SĐT phụ huynh** (D-97) xem và sửa được trong popup lịch sử học phí (bấm tên học viên). Đây là cùng một dữ liệu với trang Người dùng và Điểm danh (mục 5.2), nên sửa một nơi thì mọi nơi đổi, kể cả số nhận tin Zalo. Để trống được; SĐT theo quy tắc ở mục 5.2.
- **Sổ thu – chi** chỉ thêm phiếu, không sửa hay xóa (D-16). Mọi thay đổi học phí, mức CK, cấu hình mức và phiếu đều ghi audit.

### 5.8 Học sinh cần chú ý và Tổng quan theo tháng (D-73)

- Ở Điểm danh, trợ giảng tick cột **Cần chú ý** cho học sinh của lớp; cờ giữ nguyên qua các buổi cho tới khi bỏ tick.
- Trang Tổng quan liệt kê các học sinh đang được đánh dấu (của lớp đang hoạt động) kèm số liệu của tháng chọn: ĐTB BTVN, điểm kiểm tra tháng (điểm cuối tháng của báo cáo BTVN), số buổi nghỉ (vắng có / không phép). Điểm < 5 tô đỏ, nghỉ ≥ 2 buổi tô cam.
- Top 5 theo lớp xếp theo điểm tổng kết tháng = (ĐTB BTVN + điểm cuối tháng) ÷ 2; chưa có điểm cuối tháng thì lấy ĐTB BTVN.
- Học viên mới: tài khoản học viên tạo trong 30 ngày gần nhất.
- "Điểm TB ĐGĐG" = trung bình điểm KTĐG (`AssessmentScore`) các buổi trong tháng, bỏ buổi trống; không tính vào top theo lớp.

### 5.9 Phòng luyện (D-49)

- Trang "Phòng luyện" của học viên chia thành các **mục** do quản trị quản lý (có sẵn: Toán 10, Toán 11, Toán 12, HSA, Đề thi THPT Quốc gia). Tối đa 100 mục (gồm cả mục con, D-52), mỗi mục tối đa 500 đề; tên mục không trùng nhau trong cùng mục cha (không phân biệt hoa thường). Mỗi mục gốc có thể có **mục con** (D-52), ví dụ Toán 10 gồm Đề GK1, Đề CK1, Đề GK2, Đề CK2, Chuyên đề.
- Trang Phòng luyện hiện **lưới ô, mỗi mục gốc một ô** (tên, số đề, số mục con, tiến độ), có nút lọc theo mục gốc; không liệt kê đề. Gõ tìm kiếm thì tìm đề trong toàn Phòng luyện (hiện tối đa 30 đề).
- Bấm ô mở trang riêng của mục (`/student/exams/sections/{sectionId}`). Mục có mục con thì hiện lưới ô mục con, thêm ô "Đề chung" (`?own=1`) nếu có đề đặt thẳng vào mục gốc. Mục không có mục con thì hiện danh sách đề, **9 đề mỗi trang**, tìm kiếm trong mục; trang và từ khóa nằm trên URL.
- Chỉ đề **đã được thêm vào mục** mới hiện ở Phòng luyện, theo thứ tự quản trị sắp. Một đề được nằm ở nhiều mục. Chuyên đề của đề (D-30) không còn quyết định đề hiện ở đâu.
- Mục **không cấp quyền**: danh sách trong mục = đề trong mục ∩ đề học viên được thấy (mục 5; đề còn `DRAFT` không bao giờ hiện). Số đề ghi trên mỗi mục chỉ đếm đề học viên đó thấy được. Muốn học viên làm đề `ASSIGNED` thì vẫn phải gán đề.
- Chỉ thêm được đề đã publish (`PUBLISHED` hoặc `CLOSED`), cả `GRADED` lẫn `PRACTICE`. Thêm theo lô là "tất cả hoặc không" (tối đa 100 đề mỗi lần); đề đã có trong mục được bỏ qua.
- Đề mới thêm nằm **đầu mục**; thêm nhiều đề một lần thì giữ thứ tự đã chọn. Đề sẵn có lùi xuống, giữ thứ tự cũ (D-87).
- Ẩn mục: học viên không thấy mục và đề trong mục (đề ở mục khác đang hiện vẫn thấy). Xóa mục chỉ xóa mục và danh sách đề của nó.
- Bỏ đề khỏi mục, ẩn hay xóa mục **không** ảnh hưởng lượt đang làm, kết quả, quyền dự thi, lịch mở / đóng, cách chấm. Đề ngoài mọi mục vẫn vào được từ trang đề của lớp, lịch sử thi, "Luyện đề" ở video (D-38) và đường dẫn trực tiếp.
- Mọi thay đổi ghi audit (`PRACTICE_SECTION_*`).

### 5.5 Đề luyện từ câu làm sai (D-64)

Học viên đang xem lại bài (chính sách mục 7 cho phép, không còn câu chờ chấm) bấm **Luyện 5 câu cùng dạng** ở một câu sai (câu bỏ trống cũng là sai; câu đã hủy không có nút).

1. **Dạng toán**: tag hiện tại của câu gốc trong ngân hàng (khớp một tag là đủ). Câu không có tag thì lấy đúng chuyên đề của câu. Không có cả hai, hoặc câu gốc đã bị xóa khỏi ngân hàng → `PRACTICE_TOPIC_UNKNOWN`.
2. **Nguồn câu**: câu đang bật trong ngân hàng, không lấy tự luận; bỏ mọi câu đã có trong lượt thi nguồn và mọi câu đang nằm trong version chưa lưu trữ của đề `GRADED` ở trạng thái nháp, hoặc đang mở mà chưa qua `EndAt`. Đề `GRADED` còn lượt `IN_PROGRESS` thì bỏ câu của mọi version, kể cả khi đề đã đóng (D-78). Đề tính điểm không đặt `EndAt` giữ câu của nó ngoài đề luyện cho tới khi được đóng.
3. **Bốc câu**: tối đa 5 câu, sắp từ dễ đến khó. Có hơn 5 mức độ: lấy các mức cách đều (gồm mức dễ nhất và khó nhất); ít hơn: xoay vòng từng mức; thiếu thì bù câu chưa gắn mức. Không có câu nào → `PRACTICE_NO_QUESTIONS`.
4. **Đề sinh ra**: `PRACTICE` cá nhân (`OwnerUserId`), mỗi câu 2 điểm, không tính giờ, làm lại không giới hạn, xem đáp án ngay sau khi nộp. Snapshot và publish như đề thường (D-01), chấm bằng cùng bộ chấm.
5. Bấm lại cùng câu sai khi đề trước chưa nộp lần nào → mở lại đề đó, không sinh đề mới.

### 5.6 Đề luyện gộp mọi câu sai (D-68)

Ở **Lịch sử thi**, lượt đã nộp và được xem điểm mà chưa đạt tối đa có nút **Luyện câu sai** (bảng điểm theo đề ở trang Thông tin cũng có). Máy chủ kiểm tra như mục 5.5 (bài phải đang được xem lại, nếu không → `PRACTICE_NOT_AVAILABLE`).

1. Với từng câu sai theo thứ tự trong bài, bốc tối đa 5 câu như mục 5.5 (bước 1–3), bỏ cả các câu đã bốc cho câu sai trước đó.
2. Câu sai chưa phân dạng hoặc không còn câu cùng dạng thì bỏ qua. Không bốc được câu nào → `PRACTICE_NO_QUESTIONS`. Đủ 500 câu thì dừng.
3. Đề sinh ra giống bước 4 của mục 5.5, tên "Luyện câu sai: <tên đề>". Bấm lại khi đề trước chưa nộp lần nào → mở lại đề đó.

## 6. Lượt thi

### 6.1 Trạng thái

```text
IN_PROGRESS ──submit──────────────────────► SUBMITTED
     │ ──hết giờ / job / admin buộc nộp──► AUTO_SUBMITTED
     └──admin hủy────────────────────────► CANCELLED
```

- Không có chuyển trạng thái nào đi ra từ `SUBMITTED`, `AUTO_SUBMITTED`, `CANCELLED`.
- `SubmitReason`: `STUDENT`, `TIME_EXPIRED`, `FORCED_BY_ADMIN`.

### 6.2 Điều kiện được bắt đầu

Đề **khả dụng** với một user khi thỏa **tất cả**:
- `Exam.Status = PUBLISHED`.
- `now ≥ StartAt` (nếu có) và `now <` giờ đóng của học viên (nếu có; mục 5, D-78).
- User có quyền dự thi (mục 5).
- Số lượt đã dùng < `MaxAttempts + ExtraAttempts` của user (mục 6.3; không áp dụng cho đề luyện, D-33).

### 6.3 Đếm lượt và lượt song song (D-07)

- `MaxAttempts` nằm trong khoảng 1–50. Đề tính điểm **không có** "không giới hạn"; đề luyện bỏ qua `MaxAttempts` và làm lại không giới hạn (D-33).
- Số lượt đã dùng = số lượt **trên version đang PUBLISHED** có trạng thái **khác** `CANCELLED`. Vì vậy admin hủy một lượt tương đương với trả lại lượt đó cho học viên.
- Phát hành version mới thì đếm lại từ đầu: học viên đã hết lượt ở version cũ được làm version mới.
- Admin cấp thêm lượt cho từng người qua bảng `ExamUserOverrides.ExtraAttempts`.
- Mỗi `(UserId, ExamId)` có **tối đa 1 lượt `IN_PROGRESS`**, được enforce bằng unique index có điều kiện (partial index).
- Gọi `start` khi đã có lượt đang làm → trả về lượt đó (HTTP 200, `resumed: true`) thay vì tạo mới. UI hiển thị nút "Tiếp tục bài đang làm".

### 6.4 Các bước start (một transaction)

1. Xác thực user; tải đề cùng version PUBLISHED.
2. Kiểm tra điều kiện ở mục 6.2. Nếu đã có lượt `IN_PROGRESS` → trả về lượt đó.
3. `AttemptNumber = max(AttemptNumber) + 1` (tính cả lượt `CANCELLED`, vì số thứ tự không được dùng lại).
4. `StartedAt = now`; `ExpiredAt = min(StartedAt + DurationMinutes, giờ đóng của học viên ?? +∞)` (D-05, D-78). Đổi giờ sau đó không đổi `ExpiredAt`; muốn thêm giờ thì gia hạn. Thời lượng 0 (không giới hạn) thì `ExpiredAt` là giờ đóng của học viên; không có giờ đóng thì sau 1 năm.
5. Tạo `AttemptQuestions`: mỗi `ExamQuestion` một dòng, lưu `QuestionOrder` và `OptionOrder` (thứ tự hiển thị option; `null` nếu không xáo).
6. Tạo sẵn `AttemptAnswers` cho mọi câu, với `IsAnswered = false`.
7. Lưu `StartedIp` và `StartedUserAgent`; ghi audit `ATTEMPT_STARTED`.
8. Commit và trả về DTO an toàn cho học viên (xem `05-api.md`).

Nếu hai request start chạy song song, request thua sẽ vi phạm unique index. Bắt lỗi này và trả về lượt đang làm.

Trước khi start, UI cảnh báo khi thời gian thực tế sẽ ít hơn `DurationMinutes`, ví dụ: "Đề đóng lúc 10:00, bạn chỉ còn 12 phút".

### 6.5 Tính giờ và ân hạn (D-05)

- Server tạo `StartedAt` và `ExpiredAt`. Frontend chỉ hiển thị đồng hồ đếm ngược, tính từ `expiredAt` và `serverTime` trong response.
- **Ân hạn** `Exam:SubmitGraceSeconds = 30`: request lưu đáp án hoặc nộp bài mà server nhận được khi `now ≤ ExpiredAt + 30s` vẫn được chấp nhận. Mục đích là bù độ trễ mạng.
- Sau khoảng ân hạn: request lưu đáp án bị từ chối với lỗi `ATTEMPT_EXPIRED`, và lượt thi được tự nộp ngay trong chính request đó.
- **Job nền** `AttemptExpirationWorker` (`BackgroundService`, chạy mỗi 60 giây):
  - Tìm các lượt `IN_PROGRESS` có `ExpiredAt + grace < now`, lấy theo lô 100 lượt (`Exam:ExpirationSweepBatchSize`) và lặp tới khi hết, nên nhiều lượt hết giờ cùng lúc (cùng `EndAt`) được nộp ngay trong một vòng quét.
  - Nộp từng lượt trong transaction riêng, với `AUTO_SUBMITTED` và `SubmitReason = TIME_EXPIRED`.
  - Nhờ chuyển trạng thái nguyên tử, chạy nhiều instance cũng không bị chấm trùng.
- Admin **gia hạn** cho một lượt: `ExpiredAt += N phút`, cộng dồn vào `TimeExtensionMinutes`, có audit. Được phép vượt quá `EndAt`.

### 6.6 Lưu đáp án

- Mỗi request lưu một câu hoặc một lô (batch).
- Backend kiểm tra:
  - Lượt thi thuộc user hiện tại (nếu không → 404).
  - Trạng thái là `IN_PROGRESS`.
  - Chưa hết giờ (tính cả ân hạn).
  - Câu hỏi thuộc lượt thi.
  - Định dạng câu trả lời khớp loại câu hỏi.
- **Thứ tự ghi (D-18):** mỗi lần ghi mang theo `clientSeq`, một số tăng dần do client sinh ra. Server chỉ áp dụng khi `clientSeq > AttemptAnswers.ClientSeq`; nếu không thì bỏ qua (`applied: false`). Điều này chống việc request cũ đến sau ghi đè request mới, và chống xung đột khi mở hai tab. `clientSeq` **chỉ dùng để sắp thứ tự**, không mang ý nghĩa thời gian.
- Lưu `IsMarkedForReview` cùng câu trả lời.
- Lưu đáp án và nộp bài **khóa dòng attempt** (`SELECT … FOR UPDATE` qua `IAttemptLock`, D-21), nên hai thao tác này không chạy chen nhau.

### 6.7 Nộp bài (idempotent)

Trong một transaction:
1. Khóa dòng attempt bằng `SELECT … FOR UPDATE`; kiểm tra quyền sở hữu.
2. Nếu trạng thái khác `IN_PROGRESS` → trả về kết quả đã có. Không chấm lại, không báo lỗi.
3. Nếu `now > ExpiredAt + grace` → trạng thái `AUTO_SUBMITTED` / `TIME_EXPIRED`; ngược lại là `SUBMITTED` / `STUDENT`.
4. Chấm từng câu, lưu `IsCorrect`, `Score`, `GradedAt` vào `AttemptAnswers`.
5. Tạo `ExamResults`.
6. Cập nhật trạng thái, `SubmittedAt`, `SubmittedIp`.
7. Ghi audit (`ATTEMPT_SUBMITTED` hoặc `ATTEMPT_AUTO_SUBMITTED`).
8. Commit.

### 6.8 Thời gian làm từng câu và nhắc làm lâu

- Khi làm bài, trình duyệt **đo ngầm** thời gian mỗi câu hiện trên màn hình (tạm dừng khi tab bị ẩn), không hiển thị cho học viên. Tổng cộng dồn (giây) gửi qua `POST /student/attempts/{id}/question-times` mỗi 15 giây, khi đổi câu, khi rời trang và trước khi nộp; lưu ở `AttemptQuestions.TimeSpentSeconds`.
- Server không tin số giây của client: chỉ nhận khi lượt còn `IN_PROGRESS`, chỉ tăng (gửi lại giá trị cũ không sao), mỗi câu không vượt quá thời gian đã trôi qua kể từ `StartedAt`. Chỉ để tham khảo khi xem lại, **không ảnh hưởng điểm**.
- Xem lại bài (học viên ở trang kết quả khi chính sách cho xem lại; giáo viên / quản trị ở chi tiết lượt thi): mỗi câu hiện thời gian đã làm, và nhãn **"Làm lâu"** khi vượt ngưỡng theo loại câu và mức độ của câu gốc trong ngân hàng (`QuestionTimeLimits`):

| Loại câu | Mức 1–2 | Mức 3 | Mức 4 trở lên |
|---|---|---|---|
| Đúng / sai | 10 phút | 10 phút | 10 phút |
| Trả lời ngắn (FILL_IN) | không nhắc | 5 phút | 10 phút |
| Chọn đáp án (SINGLE / MULTIPLE) | 1 phút | 5 phút | 10 phút |

- Không nhắc: tự luận, câu chưa có mức độ (trừ Đúng / sai). Lượt thi làm trước khi có tính năng (`TimeSpentSeconds` NULL) không hiện thời gian.
- **Giả định:** mức độ đọc từ câu gốc (`Questions.Difficulty` qua `SourceQuestionId`) tại lúc xem lại, vì snapshot không lưu mức độ; chỉ dùng để nhắc, không dùng chấm điểm nên không trái D-01. Đổi mức độ câu gốc sau này thì ngưỡng của bài cũ đổi theo.

### 6.9 Nhận xét bài làm

- Khi xem lại bài (cùng điều kiện với xem lại từng câu: chính sách cho phép, không còn câu chờ chấm tay), trang kết quả học viên và trang chi tiết lượt thi của giáo viên có thẻ **Nhận xét bài làm**, sinh tự động ở trình duyệt từ kết quả từng câu (`attemptFeedback.ts`), không lưu DB.
- Chỉ tính câu đã chấm và không bị hủy. **Câu làm tốt**: đúng và không vượt ngưỡng thời gian (mục 6.8). **Câu làm sai**: sai, đúng một phần hoặc bỏ trống. **Câu làm quá thời gian**: vượt ngưỡng, đúng hay sai (ẩn nhóm này khi bài chưa có số liệu thời gian). Bấm số câu để tới câu đó.
- Mức tổng quát theo tỉ lệ đúng: ≥ 85% rất tốt, ≥ 65% khá tốt, ≥ 50% trung bình, còn lại cần ôn lại; lời văn cho học viên xưng "em", cho giáo viên gọi "học sinh".
- Gợi ý ôn tập: ưu tiên câu vừa làm lâu vừa sai, xem lời giải câu sai, luyện tốc độ khi có câu quá thời gian, nhắc câu bỏ trống.

## 7. Kết quả và chính sách hiển thị (D-09)

**`ScoreVisibility`** — khi nào học viên thấy điểm:

| Giá trị | Ý nghĩa |
|---|---|
| `IMMEDIATE` | Ngay sau khi nộp |
| `AFTER_EXAM_END` | Sau `EndAt` |
| `HIDDEN` | Không bao giờ; học viên chỉ thấy "Đã nộp bài" |

**`ReviewPolicy`** — khi nào học viên xem lại bài, đáp án đúng và giải thích:

| Giá trị | Ý nghĩa |
|---|---|
| `NEVER` | Không bao giờ |
| `AFTER_SUBMIT` | Ngay sau khi nộp; lúc publish chỉ cho phép khi `MaxAttempts = 1`, trừ đề luyện (D-33) |
| `AFTER_EXAM_END` | Khi giờ đóng cuối của đề (mục 5) đã qua **và** đề không còn lượt `IN_PROGRESS` ở version nào (D-78) |
| `AFTER_LAST_ATTEMPT` | Khi học viên đã dùng hết lượt, hoặc theo điều kiện của `AFTER_EXAM_END` |

**Quy tắc:**
- Xem lại bài luôn kèm điểm. Nếu `ReviewPolicy` cho phép nhưng `ScoreVisibility` chưa cho phép, thì phải chờ cả hai.
- **Mở xem lại sau khi thi (D-37):** `PATCH /api/exams/{id}/review-policy` đổi `ReviewPolicy` cho mọi version của đề, kể cả version đã publish (quyền `Exam.Update`, audit `EXAM_UPDATED`). Thao tác này không chạy lại các kiểm tra chéo lúc publish (ví dụ `AFTER_SUBMIT` với nhiều lượt), nên người đổi tự chịu trách nhiệm về thời điểm mở.
- **Mở đáp án riêng cho từng lớp (D-65):** mỗi lớp được gán đề có thể đặt `ReviewPolicy` riêng, hoặc để "Theo đề". Đổi được cả khi đề đã publish (quyền `Exam.Update`, audit `EXAM_UPDATED`); cũng không chạy lại các kiểm tra chéo lúc publish. `PATCH` chính sách chung (D-37) không ghi đè thiết lập riêng của lớp. Bỏ gán lớp rồi gán lại thì về "Theo đề".
  - Học viên đang thuộc (lớp đang hoạt động) một hay nhiều lớp được gán: xét chính sách của từng lớp đó (lớp "Theo đề" dùng chính sách của đề); **chỉ cần một chính sách cho xem lại là được xem**. Lớp được xét cả khi học viên còn được gán trực tiếp / theo nhóm.
  - Không thuộc lớp nào được gán: theo chính sách của đề. Lưu ý: rút học viên khỏi lớp đang đóng, hoặc tắt lớp đó, thì học viên theo chính sách của đề (nếu đề mở thì xem được đáp án bài đã làm).
  - `ScoreVisibility` không đặt riêng theo lớp; đề ẩn điểm thì không lớp nào xem lại được.
  - Quyền xét tại lúc xem (không chốt vào lượt thi), dùng chung cho đề luyện từ câu làm sai (mục 5.5).
- **Xem lại sau khi đóng đề (D-78):** chờ hết mọi lớp / học viên để lớp đóng sớm không chuyển đáp án cho lớp còn thi, và chờ hết lượt đang làm (cả đề công khai) vì đổi giờ sớm hơn hoặc gia hạn không dừng lượt đang làm. Một lượt bỏ dở có thể giữ đáp án lâu; quản trị "Buộc nộp" lượt đó để mở. `reviewAvailableAt` là mốc muộn nhất còn phải chờ; chỉ còn chờ lượt đang làm thì để trống.
- **Quyền xem lại riêng của học viên (D-78):** học viên được gán trực tiếp và có đặt riêng thì **chỉ** theo mức đó, kể cả khi lớp cho xem.
- `ScoreVisibility` luôn theo `EndAt` chung, không theo giờ riêng.
- Trong khi lượt thi còn `IN_PROGRESS`, **không bao giờ** trả về: `IsCorrect`, đáp án chấp nhận, `CorrectAnswerNumber`, `NumericTolerance`, `Explanation`, `TheoryBasis`, điểm từng câu.
- Admin luôn thấy đầy đủ.

### 7.1 Điểm chính thức khi thi nhiều lượt (D-08)

- `Exam.RetakeScoringPolicy` nhận `LATEST` (mặc định khi tạo đề, D-08) hoặc `HIGHEST`. Không sửa được sau khi đề đã có lượt thi đầu tiên.
- Điểm chính thức của một học viên được tính khi truy vấn từ `ExamResults` (bỏ qua lượt `CANCELLED`), không lưu thành cột riêng.

## 8. Chấm lại và hủy câu (D-11)

Đây là **ngoại lệ duy nhất đổi được đáp án và điểm** của version đã publish. Ngoại lệ còn lại chỉ đổi chính sách xem lại bài (D-37, D-65, D-78; mục 7), không đụng điểm.

- Permission: `Exam.Regrade`.
- Thao tác trên một `ExamQuestion` của version PUBLISHED hoặc ARCHIVED:
  - **Sửa đáp án:** đổi `IsCorrect` của option, đáp án chấp nhận, `CorrectAnswerNumber` hoặc `NumericTolerance`. Không được sửa nội dung câu hỏi, nội dung option, điểm hay loại câu.
  - **Hủy câu:** đặt `IsVoided = true`; mọi thí sinh được điểm tối đa.
- Bắt buộc nhập lý do. Hệ thống ghi `AnswerKeyCorrections` (đáp án cũ, đáp án mới, lý do, người sửa, thời điểm).
- Sau đó chấm lại **mọi** lượt đã nộp của version này:
  - Lưu điểm cũ vào `ExamResultHistory`.
  - Cập nhật `AttemptAnswers` và `ExamResults`, tăng `ExamResults.GradingRevision`, ghi `RegradedAt`.
- Câu trả lời của học viên **không bao giờ** bị sửa.
- Nộp bài chạy cùng lúc với sửa đáp án: việc sửa chờ các lượt đang chấm theo đáp án cũ ghi xong rồi chấm lại cả các lượt đó; lượt nộp sau dùng đáp án mới. Không bài nào giữ điểm theo đáp án cũ.
- Một câu chỉ hủy được một lần: nhiều người hủy cùng lúc thì người sau nhận `INVALID_STATE_TRANSITION`, không ghi thêm lịch sử.
- Nếu một version có tới 2.000 lượt thi: chấm lại đồng bộ, chia lô 200 lượt, mỗi lô một transaction. Nhiều hơn thì sau MVP chuyển sang job nền.
- Ghi audit `EXAM_REGRADED`.

### 8.1 Học sinh báo câu hỏi lỗi (D-46)

- **Chỉ sau khi nộp bài.** Lượt `IN_PROGRESS` hoặc `CANCELLED` không báo được (422 `QUESTION_REPORT_NOT_ALLOWED`): trong giờ thi học sinh vẫn làm bài bình thường; muốn quay lại câu nào thì dùng cờ "đánh dấu xem lại" (chỉ học sinh thấy).
- Ở trang kết quả có hộp **"Báo câu hỏi lỗi"**: chọn số câu (theo thứ tự câu trong bài của chính học sinh), lý do (sai đáp án / sai đề / lỗi chính tả – hiển thị / thiếu hình / khác) và mô tả (bắt buộc khi chọn "khác", tối đa 1.000 ký tự). Đề cho xem lại bài thì mỗi câu có thêm nút "Báo lỗi".
- Mỗi lượt thi báo một câu tối đa **một** lần; báo lại khi còn chờ xử lý thì cập nhật lý do / mô tả. Đã xử lý thì không sửa được (422 `QUESTION_REPORT_CLOSED`).
- Người có quyền `QuestionReport.Manage` mở trang **"Câu hỏi bị báo lỗi"**: mỗi dòng là một câu trong một phiên bản đề (nhiều học sinh báo cùng câu thì gộp), sắp theo số lượt báo. Mở một câu để xem nội dung, đáp án, các báo lỗi; sửa lỗi bằng **sửa đáp án / hủy câu** ở trang phiên bản đề (mục 8, cần `Exam.Regrade`) — báo lỗi **không** tự đổi đề hay điểm. Xong thì đánh dấu **Đã sửa** (`RESOLVED`) hoặc **Câu không lỗi** (`REJECTED`) cho mọi báo lỗi đang chờ của câu, kèm ghi chú gửi học sinh; bấm nhầm thì **mở lại**. Học sinh thấy kết quả xử lý ở trang kết quả.
- Audit: `QUESTION_REPORT_RESOLVED`, `QUESTION_REPORT_REOPENED`.

## 9. Thao tác admin trên lượt thi

| Thao tác | Điều kiện | Hiệu ứng |
|---|---|---|
| Gia hạn | `IN_PROGRESS` | `ExpiredAt += N` (1–240 phút) |
| Buộc nộp | `IN_PROGRESS` | Nộp với `AUTO_SUBMITTED` / `FORCED_BY_ADMIN` |
| Hủy lượt | Mọi trạng thái trừ `CANCELLED` | `CANCELLED`, không tính vào số lượt đã dùng; kết quả (nếu có) được giữ lại nhưng bị loại khỏi điểm chính thức |
| Cấp thêm lượt | Theo học viên và đề | `ExamUserOverrides.ExtraAttempts += N` |

Mọi thao tác đều yêu cầu lý do và ghi audit.

## 10. Xóa dữ liệu (D-16, D-36)

- **Không xóa:** lượt thi, câu trả lời, kết quả, snapshot của version đã publish, ảnh (`MediaFiles`), ảnh bài làm (`AttemptAnswerImages`; học sinh chỉ xóa được khi đang làm bài), ảnh đã chữa (`AttemptAnswerGradedImages`, kể cả ảnh đã bị thay), audit log, người dùng. Có **hai ngoại lệ** xóa vĩnh viễn cả lượt thi, kết quả, lịch sử điểm, ảnh bài làm và ảnh đã chữa (cả file) và các dòng email:
  - tài khoản khóa quá hạn (D-41). Hiện trạng code: job chưa xử lý dữ liệu học phí, sổ thu – chi (D-72) và cờ "Cần chú ý" (D-73), nên tài khoản có các dữ liệu này có thể không xóa được do khóa ngoại;
  - xóa đề kèm kết quả (`force`, D-54, xem "Đề thi" bên dưới).
- **Người dùng:** tắt bằng `IsActive`. Khi user yêu cầu xóa dữ liệu cá nhân: **ẩn danh hóa** (xem `07-bao-mat.md`), giữ nguyên lượt thi.
- **Đề thi** (quyền `Exam.Delete`, xóa một đề hoặc tối đa 100 đề mỗi lần, D-54), ở mọi trạng thái của đề:
  - Còn lượt đang làm → 409 `EXAM_HAS_ACTIVE_ATTEMPTS`, kể cả khi có `force`; phải buộc nộp trước.
  - Đã có lượt thi (tính cả lượt đã hủy) → 409 `EXAM_HAS_ATTEMPTS`; gọi lại với `force=true` thì xóa luôn mọi lượt thi, kết quả, lịch sử điểm, báo lỗi câu hỏi và lịch sử sửa đáp án của đề. **Không khôi phục được**; audit `EXAM_DELETED` chỉ ghi mã, tên đề và số lượt đã xóa.
  - Video và Phòng luyện chỉ mất liên kết tới đề. Muốn giữ kết quả thì đóng đề thay vì xóa.
- **Câu hỏi:** cách thường dùng là bật / tắt. Xóa cứng được qua `DELETE /api/questions/{id}` (quyền `Question.Update`):
  - Câu đang nằm trong version của đề nào đó → 409 `QUESTION_IN_USE` kèm tên đề; gọi lại với `?force=true` mới xóa.
  - Dữ liệu so trùng, các cặp giống nhau và quyết định "không trùng" của câu bị xóa cùng transaction; nhóm biến thể còn một câu thì giải tán (D-105).
  - Snapshot trong đề **giữ nguyên nội dung và đáp án**, chỉ mất liên kết về câu gốc (`ExamQuestions.SourceQuestionId = NULL`). Chấm điểm và xem lại bài không đổi (D-01).
- **Chuyên đề:** xóa cứng được qua `DELETE /api/question-categories/{id}` (quyền `Category.Manage`):
  - Còn chuyên đề con → 409 `CATEGORY_HAS_CHILDREN` (không có `force`; phải xóa hoặc chuyển chuyên đề con trước).
  - Còn câu hỏi, đề hoặc video thuộc chuyên đề → 409 `CATEGORY_HAS_QUESTIONS`; gọi lại với `?force=true` thì **xóa luôn mọi câu hỏi trực thuộc** (theo quy tắc xóa câu hỏi ở trên), còn đề thi, video và quy tắc ngẫu nhiên chỉ mất chuyên đề (D-30).
- **Nhóm người dùng:** xóa cứng được qua `DELETE /api/groups/{id}`, xóa kèm thành viên và các dòng gán đề của nhóm. Học viên chỉ thấy đề nhờ nhóm này sẽ không còn thấy đề; lượt thi đã có giữ nguyên.
- **Lớp học, video bài giảng:** xem mục 5.1 và `04a` mục 3.2.
- Mọi thao tác xóa đều ghi audit kèm mã và tên của thứ bị xóa (`QUESTION_DELETED`, `CATEGORY_DELETED`, `GROUP_DELETED`, `CLASSROOM_DELETED`, `EXAM_DELETED`).
- `Code` là duy nhất trong các bản ghi đang tồn tại. Mã của câu hỏi / chuyên đề / nhóm đã xóa có thể được dùng lại.

## 11. Quyết định / Giả định

- **(M8) Chấm lại chạy theo 3 bước:** (1) đổi đáp án và ghi `AnswerKeyCorrections` trong một transaction; (2) chấm lại theo lô 200 lượt, mỗi lô một transaction; (3) ghi số lượt bị ảnh hưởng. Nếu tiến trình dừng giữa bước 2, những lượt chưa chấm lại vẫn giữ điểm cũ; chạy lại chấm lại (hủy câu / sửa đáp án lần nữa) sẽ đồng bộ. Mọi lượt có kết quả của version đều được chấm lại, kể cả lượt đã hủy.
- **Đề tính điểm không giới hạn thời gian:** cho phép thời lượng 0 (màn cấu hình có ô chọn này). Trước đây ràng buộc trong database chỉ nhận 1–600 nên lưu bị lỗi 500; migration `AllowUntimedExamVersions` nới thành 0–600.
- **(M8) Sửa đáp án** không đổi được mã lựa chọn, nội dung hay điểm; đáp án mới phải hợp lệ theo quy tắc của loại câu (ví dụ câu chọn một vẫn phải có đúng 1 đáp án).
- **(M8) Export Excel** tối đa 20.000 dòng, thời gian theo múi giờ nghiệp vụ.
- **(M5) Start trả 201 khi tạo lượt mới, 200 kèm `resumed: true` khi trả về lượt đang làm**, kể cả khi hai request start chạy song song (bắt cả lỗi unique lẫn trường hợp request kia vừa tạo xong giữa hai lần đọc).
- **(M5) Lưu đáp án theo lô là "tất cả hoặc không":** một phần tử sai dạng (`INVALID_OPTION`, `INVALID_ANSWER_SHAPE`, `INVALID_NUMBER_FORMAT`) → 422 cho cả lô, không lưu gì; `field` chỉ rõ `answers[i]`. Gửi `selectedOptions: []` hoặc `answerText: ""` = xóa câu trả lời.
- **(M5) Nộp muộn:** học viên bấm nộp sau ân hạn → ghi `AUTO_SUBMITTED` / `TIME_EXPIRED`, và `SubmittedAt = ExpiredAt` (thời gian làm bài không vượt quá hạn).
- **(D-27) Ảnh trong câu hỏi** dùng tham chiếu `media:<id>` thay vì URL cố định, để snapshot không phụ thuộc vào cách phục vụ ảnh (đổi domain, đổi khóa ký không làm hỏng đề đã publish).
- **(M9) Vòng quét tự nộp xử lý hết mọi lô**, không dừng sau lô đầu tiên. Trước đây mỗi vòng chỉ nộp 100 lượt, nên 500 lượt hết giờ cùng `EndAt` mất khoảng 5,5 phút (5 vòng × 60 giây + ân hạn), vượt ngưỡng `expiry-sweep` < 5 phút (`08-kiem-thu.md` mục 7). Lượt bị lỗi khi nộp được bỏ qua tới vòng sau để vòng hiện tại không lặp mãi.
- **(M5) Sự kiện của lượt đã kết thúc** được bỏ qua (trả `accepted: 0`), không báo lỗi.
- **(M6) Câu chọn nhiều không chọn gì luôn sai**, kể cả khi dữ liệu hỏng có tập đáp án rỗng.
- **(M6) Điểm chính thức trên danh sách đề của học viên** chỉ hiện khi `ScoreVisibility` cho phép; lượt bị hủy bị loại.
- **(M4) Thêm câu hỏi đã bị tắt vào đề:** bị từ chối (`QUESTION_INACTIVE`). Thêm trùng câu hỏi nguồn: bỏ qua, không báo lỗi.
- **(M4) Xóa câu khỏi bản nháp** không đánh lại số thứ tự (có thể có khoảng trống); thứ tự hiển thị luôn sắp theo `QuestionOrder`, và lượt thi đánh số lại 1..N khi bắt đầu.
- **(M4) Xóa version nháp** chỉ được khi đề đã từng publish; đề chưa publish chỉ có một version, muốn bỏ thì xóa cả đề.
- **(M4) Clone đề:** tạo đề DRAFT mới, copy cấu hình và câu hỏi từ version đang publish (hoặc version mới nhất). Không copy lịch thi và danh sách gán. Mã mặc định là `<mã cũ>-COPY`.
- **(M4) Sửa đề đã publish** được kiểm tra chéo với version đang publish: `AFTER_SUBMIT` chỉ cho 1 lượt (hiện trạng code: bước này chưa miễn cho đề luyện như lúc publish); `AFTER_EXAM_END` cần `EndAt`; `ASSIGNED` phải có người được gán.

- **D-01 — Chỉ snapshot một lần.**
  - Spec gốc copy nội dung hai lần (vào `ExamQuestions` và `AttemptQuestions`), nhưng `AttemptQuestions` lại không lưu đáp án cho câu trắc nghiệm, còn cột `SourceExamQuestionId` thì cho phép NULL.
  - Vì `ExamQuestions` đã bất biến, `AttemptQuestions` chỉ cần tham chiếu `ExamQuestionId NOT NULL` và lưu thứ tự. Kết quả cũ vẫn đúng tuyệt đối, dữ liệu giảm khoảng 50 lần.
  - Random pool sau này: snapshot cả pool vào version lúc publish; mỗi lượt chọn một tập con.
- **D-02:** chọn "copy khi thêm" thay vì tạo bảng draft riêng, vì chỉ cần một luồng dữ liệu và preview đúng với những gì sẽ publish.
- **D-03:** `PassScore` (điểm tuyệt đối) đổi thành `PassPercentage`, vì `MaxScore` thay đổi theo version.
- **D-05:**
  - Chọn cắt giờ theo `EndAt` để công bằng với đề thi theo lịch.
  - Ân hạn 30 giây là giả định *(cần xác nhận)*.
  - Job nền dùng `BackgroundService` có sẵn, không cần Hangfire.
- **D-07:**
  - Spec §144 để ngỏ cách đếm lượt; chốt là tính mọi lượt trừ `CANCELLED`.
  - Spec §145 để ngỏ "trả về lượt cũ hay 409"; chốt là trả về lượt cũ.
  - Bỏ "không giới hạn" để tránh các trường hợp biên với `AFTER_LAST_ATTEMPT`.
- **D-09:** kết hợp `AFTER_SUBMIT` với `MaxAttempts > 1` bị cấm, vì học viên xem đáp án rồi làm lại.
- **D-12:** thêm `IgnoreAccent` ngay trong MVP, vì chi phí thấp và nhu cầu thực tế cao với tiếng Việt.
- **Số lượng:** giới hạn 2–10 option, tối đa 500 câu / đề và 600 phút / đề là giả định *(cần xác nhận)*.
- **Audit:** spec gốc §31 và §119 lệch nhau. Danh sách hợp nhất nằm ở `07-bao-mat.md`.
