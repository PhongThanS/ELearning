# 06 — Frontend

Cấu trúc thư mục và thư viện: xem `03-kien-truc.md` mục 1.2 và 7.

## 1. Route

```text
Công khai
/login
/register                     (ẩn nếu tắt tự đăng ký)
/forgot-password              (MVP: hướng dẫn liên hệ admin)

Đã đăng nhập (mọi vai trò)
/                             → chuyển hướng theo vai trò (HomeRedirect)
/change-password              (bắt buộc khi mustChangePassword = true)
/profile                      hồ sơ, đổi mật khẩu

Học viên  (/student/*)
/student                      → chuyển hướng tới /student/attendance
/student/attendance           "Thông tin" (trang mặc định): thẻ Điểm tháng, bảng điểm theo đề, nhật ký học tập & điểm danh (D-31, D-75)
/student/exams                "Phòng luyện" (D-49): mỗi mục gốc là một ô (tên, mô tả, số đề gồm cả mục con, số mục con); bấm ô mở trang của mục. Ô tìm kiếm tìm đề trong toàn Phòng luyện.
/student/exams/sections/:sectionId  trang một mục: có mục con thì hiện lưới ô mục con (cùng kiểu ô mục gốc) + ô "Đề chung" nếu mục có đề đặt thẳng vào (?own=1); mục không có mục con / "Đề chung" thì lưới đề 9 đề / trang (?page=), tìm kiếm (?q=)
/student/exams/assigned       các đề được giao: thống kê, tìm, lọc theo trạng thái (docs/02 mục 5.2e)
/student/exams/:examId        chi tiết đề, hướng dẫn, nút Bắt đầu / Tiếp tục; tham số là slug theo tên đề hoặc mã đề (D-91)
/student/attempts/:attemptId  exam player (PlayerLayout, không có menu)
/student/results/:attemptId   kết quả / xem lại bài
/student/history              lịch sử thi: "Đề chấm điểm" và "Đề luyện" (D-75)
/student/classes              lớp của tôi (D-28)
/student/classes/:classId     đề thi được gán cho lớp
/student/videos               kho video bài giảng
/student/videos/:id/watch     xem bài giảng toàn màn hình (tab mới)
/student/live/:classId         phòng học Zoom toàn màn hình (D-109); giáo viên: /admin/live/:classId

Quản trị  (/admin/*)
/admin                        → trang đầu tiên mà tài khoản có quyền (AdminHome)
/admin/dashboard
/admin/users   /admin/users/:id
/admin/groups  /admin/groups/:id              "Nhóm người dùng" (UserGroups): đang ẩn (Features.userGroups = false), đường dẫn cũ về /admin
/admin/classes /admin/classes/:id            menu "Lớp học" (Classrooms): lớp học, thêm / rút học viên (D-28);
                                              flyout ở menu liệt kê toàn bộ lớp, ô tìm theo mã hoặc tên
/admin/videos                                 kho video bài giảng
/admin/videos/:id/watch                       xem bài giảng toàn màn hình (tab mới)
/admin/attendance?class=&date=               menu "Điểm danh" (D-31); tài khoản chỉ có Attendance.Take vào thẳng trang này
/admin/roles
/admin/categories
/admin/questions   /admin/questions/create   /admin/questions/:id/edit
/admin/questions/import-markdown              nhập đề từ file .md (D-29); prompt + file mẫu ở /huong-dan/; chọn .docx gốc ở bước ảnh để lấy hình; sửa câu / chọn độ khó ngay lúc xem trước (`markdownBlocks.ts`)
/admin/questions/duplicates                   "Rà câu trùng" (Question.View, D-105): bộ lọc và cặp đang mở (?pair=) nằm trên URL; xem mục 3.2a. Tạm chưa có trên menu (D-107)
/admin/exams       /admin/exams/:id           danh sách đề (tạo đề bằng hộp thoại); chi tiết đề gồm version, gán đề, lượt thi
/admin/exams/:id/preview                      xem trước version đang publish
/admin/exams/:id/versions/:versionId          exam builder
/admin/exams/:id/results?tab=                 kết quả, lượt thi (attempts), thống kê câu hỏi (stats), sửa nội dung (content); xem mục 3.4
/admin/attempts/:attemptId                    chi tiết lượt thi, sự kiện, thao tác admin
/admin/question-reports                       câu hỏi bị báo lỗi (QuestionReport.Manage, D-46)
/admin/essay-grading                          chấm tự luận: các đề có bài (Attempt.Grade, D-90); xem mục 3.4a
/admin/essay-grading/:examId                  học sinh đã nộp tự luận của đề
/admin/essay-grading/:examId/students/:userId bài tự luận của một học sinh
/admin/practice-room                          quản lý Phòng luyện (PracticeRoom.Manage, D-49)
/admin/payroll                                chấm công & lương (Payroll.Manage + mật khẩu cấp 2, D-57, D-67)
/admin/timetable                              thời khóa biểu (Timetable.Manage, D-57)
/admin/my-teaching                            lịch dạy & lương của tôi: giáo viên, trợ giảng; route không đòi quyền, backend kiểm tra vai trò
/admin/accounting                             kế toán (Accounting.Manage + mật khẩu cấp 2, D-72, D-85)
/admin/audit-logs
```

**Tính năng đang ẩn** (`src/constants/features.ts`; chỉ ẩn giao diện, API và dữ liệu giữ nguyên): `userGroups` (trang Nhóm, mục menu, cột nhóm của người dùng), `tagFilter` (ô lọc tag ở hộp Ma trận đề), `zaloPerParent` (nút "Nhắn từng PH" ở Điểm danh). Đổi thành `true` rồi build lại để hiện.

Nguồn chuẩn của bảng route là `src/app/routes.tsx`. Route lạ chuyển về `/`.

**Bảo vệ route:**
- `RequireAuth` (đã đăng nhập), `RequireStudent`, `RequirePermission` (dựa trên `permissions` từ `/api/auth/me`), nằm ở `features/auth/guards.tsx`.
- Đây **chỉ là UX**. Backend luôn kiểm tra quyền.
- User có `mustChangePassword = true` bị chuyển hướng tới `/change-password` với mọi route khác.

## 2. Xác thực phía client

- Access token giữ **trong bộ nhớ** (module-level, hoặc `AuthContext` + `ref`). **Không** lưu vào `localStorage` / `sessionStorage`.
- Khi tải trang: gọi `POST /api/auth/refresh`, trình duyệt tự gửi cookie. Thành công thì có access token; server trả 401 / 403 thì chuyển tới `/login`.
- **Lỗi tạm thời khi refresh không phải là hết phiên (CS-105):** mất mạng, quá thời gian chờ, 5xx, 429.
  - `refreshSession` trả `null` khi hết phiên, ném `ApiError` khi lỗi tạm thời. Mất mạng và 5xx được thử lại sau 1 và 2 giây; không bắt đầu lần thử mới sau 15 giây, vì server chỉ cho dùng lại refresh token trong 30 giây (D-24). 429 thì không thử lại ngay.
  - Đang dùng trang: request gốc báo lỗi như lỗi mạng, người dùng vẫn đăng nhập, autosave tự gửi lại.
  - Mới mở trang: `status = "unavailable"`, giữ nguyên địa chỉ, hiện "Chưa kết nối được máy chủ" kèm nút "Thử lại"; tự thử lại sau 3, 5, 10 rồi mỗi 15 giây (cộng tối đa 1 giây ngẫu nhiên) và ngay khi có mạng.
- **Thời gian chờ tối đa (CS-107):** refresh 10 giây; lưu đáp án, gửi thời gian từng câu và nộp bài 15 giây; tải ảnh bài làm 120 giây. Các request khác không đặt.
- Trang đăng nhập / đăng ký không gọi API cần đăng nhập (CS-108): trước đây truy vấn chuyên đề tốn ba request thừa mỗi lần mở.
- Chỉ **một request refresh** được chạy tại một thời điểm; các request 401 khác chờ chung promise đó.
- Đăng xuất: gọi `/api/auth/logout`, xóa token trong bộ nhớ, xóa cache của TanStack Query, xóa backup bài làm trong `sessionStorage`.
- Đồng bộ đăng xuất giữa các tab qua `BroadcastChannel('auth')`.

## 3. Màn hình quản trị

### 3.1 Tổng quan (D-73)
Cần `Report.View`. Chọn một trong 12 tháng gần nhất (`GET /admin/dashboard/insights`). Từ trên xuống:
- **Số liệu chung:** học viên đang học, lớp đang hoạt động, tổng số đề, tổng số câu hỏi.
- **Học sinh cần chú ý:** lấy từ cột "Cần chú ý" ở Điểm danh; lọc theo lớp, sắp xếp theo cột; điểm dưới 5 tô đỏ, nghỉ từ 2 buổi tô cam; "Xem nhận xét" mở báo cáo tháng (cần `Attendance.Take`).
- **Top theo lớp:** 5 học sinh mỗi lớp theo điểm tổng kết tháng.
- **Học viên mới** trong 30 ngày, kèm liên hệ.
- **Đề thi sắp diễn ra** (`GET /admin/dashboard`, tự tải lại mỗi 60 giây).

Cách tính ở `02` mục 5.8.

### 3.2 Ngân hàng câu hỏi
- Tìm kiếm, lọc theo danh mục / loại / trạng thái, phân trang, sắp xếp.
- Tạo, sửa, clone, bật/tắt, xem trước.
- Trình soạn thảo:
  ```text
  QuestionEditor
  ├── QuestionBasicFields      (mã, danh mục, định dạng nội dung; không có điểm, D-82)
  ├── ContentEditor            (textarea + tab Xem trước Markdown)
  ├── QuestionTypeSelector
  ├── SingleChoiceEditor | MultipleChoiceEditor | TrueFalseEditor | FillInEditor
  └── ExplanationEditor
  ```
- **Mở câu đã có thì ở tab Xem trước** (tab đầu): một khung gộp đề bài, đáp án (lựa chọn đúng nền xanh + nhãn "Đáp án đúng"; câu Đúng/Sai ghi Đúng / Sai từng mệnh đề; câu điền đáp án hiện đáp án số kèm sai số hoặc các đáp án chữ được chấp nhận) và lời giải, hiển thị như học viên thấy (công thức, hình); các khung soạn đáp án / giải thích bên dưới ẩn đi. Tab **"Nội dung"** mới hiện ô soạn mã (`$…$`) của đề cùng khung soạn đáp án và giải thích. Câu mới mở thẳng tab Nội dung; Lưu bị lỗi nhập liệu thì tự chuyển sang tab Nội dung để thấy ô báo lỗi.
- **Gợi ý (`theoryBasis`, D-48, tên cũ "Cơ sở lý thuyết"):** ô soạn riêng phía trên ô giải thích. Mọi nơi hiển thị dùng chung `TheoryBasisBox` (khung vàng, viền trái đậm): xem trước khi soạn và khi import, kết quả của học viên, chi tiết lượt thi, chấm tay, báo lỗi câu hỏi.
- **Cắt hình từ PDF (D-50):** `PdfCropDialog` (toàn màn hình), tính toán thuần ở `pdfCrop.ts`; `pdf.js` chỉ import động (`pdfDocument.ts`) nên không nằm trong bundle chính; plugin `pdfjsAssets` trong `vite.config.ts` phục vụ file phụ ở `/pdfjs/`.
- Chỉ render editor ứng với `questionType`. Đổi loại câu thì hỏi xác nhận vì dữ liệu option sẽ bị xóa.
- Option: thêm / xóa / kéo thả sắp xếp; đánh dấu đúng. Với chọn một thì dùng radio, tức là chỉ được chọn 1.
- `FillInEditor`:
  - Với `TEXT`: danh sách đáp án chấp nhận (1–20), công tắc `CaseSensitive`, `IgnoreAccent`, và ô "Thử đáp án" để kiểm tra chuẩn hóa ngay trên client (cùng thuật toán với server; kết quả cuối cùng vẫn do server chấm).
  - Với `NUMBER`: đáp án và sai số.
- Zod schema khớp với quy tắc ở `02-nghiep-vu.md` mục 1.1.
- **Cảnh báo câu trùng khi thêm câu (D-104)**: `duplicateCheck.ts`, `DuplicateMatches.tsx`. Chỉ cảnh báo, không bao giờ chặn lưu hoặc nhập.
  - Soạn tay: bấm Lưu thì gọi `duplicate-check` trước. Có `EXACT`, `ANSWER_CONFLICT` hoặc `CASE_ONLY` thì hỏi "Quay lại sửa" / "Vẫn lưu"; không có hai loại đầu thì tiêu đề hộp thoại không khẳng định câu đã có, vì "AA" và "Aa" có thể là hai câu khác nhau. Chỉ có `SAME_FORM` thì lưu rồi báo nhẹ kèm link. Lỗi hoặc quá 3 giây thì lưu luôn. Lúc lưu lấy nội dung mới nhất, gồm phần gõ thêm trong lúc chờ. Đã rời trang thì lưu, không hỏi.
  - Nhập Markdown: khung vàng ở câu trùng, dòng chữ nhỏ cho "cùng dạng", nhãn tổng và ô "Chỉ hiện câu có cảnh báo". Ô này chỉ ẩn thẻ (không gỡ, để giữ phần đang sửa dở) và luôn hiện câu còn lỗi.
  - Ảnh chờ chưa tải lên: lần kiểm tra gửi `pendingImageHashes` (SHA-256 của file gốc). `crypto.subtle` chỉ có trên HTTPS và localhost; không tính được thì không gửi và server trả `imageCheck = UNKNOWN`.
  - Nhập Excel: bảng "Dòng có cảnh báo" riêng với bảng lỗi, hiện cả khi mọi dòng hợp lệ.
  - `CASE_ONLY`: chỉ soạn tay mới nhắc "So kỹ trước khi lưu"; hai màn nhập file thì không, vì ở đó không lưu từng câu.
  - Link mở câu trong kho luôn sang tab mới, và chỉ có khi người dùng có `Question.View`.
- **Khung "Nhóm biến thể"** (`VariantGroupCard.tsx`, D-105): chỉ hiện khi câu thuộc một nhóm. "Bỏ khỏi nhóm" không tải lại câu, để phần đang soạn và `rowVersion` giữ nguyên. Không gọi nhóm là "cùng dạng", vì học viên đã có "Luyện 5 câu cùng dạng" với nghĩa cùng tag (D-64).

### 3.2a Rà câu trùng (D-105)

`SimilarPairsPage.tsx` (danh sách, bộ lọc, chuyển cặp), `SimilarPairPanel.tsx` (so hai câu và thao tác).

- Danh sách theo đúng thứ tự server trả. Phần trăm chỉ hiện ở loại `SIMILAR`; ô ngưỡng chỉ áp cho loại này khi chưa xử lý, cặp đã xử lý thì không gửi ngưỡng.
- Ba thao tác cần `Question.Update`: "Tắt câu này", "Cùng dạng" (đưa vào nhóm biến thể), "Không trùng". Gửi kèm `rowVersion` của hai câu. Xong thì tải lại danh sách và mở cặp kế tiếp, kể cả cặp vừa dồn lên từ trang sau. "Bỏ qua" chỉ chuyển cặp. Sang trang sau thì bỏ qua các cặp của trang vừa xem bị cặp mới đẩy xuống, và không bao giờ mở lại chính cặp đang xem; hết cặp thì về danh sách.
- **Chống bấm hai lần:** nội dung vừa hiện ra (cặp mới, hộp thoại, câu vừa tải lại) thì các nút bị khóa 0,5 giây, vì nút của các cặp nằm cùng chỗ và lần bấm thứ hai sẽ trúng cặp chưa xem. Lần bấm đầu dựng cờ đồng bộ nên hai lần bấm sát nhau chỉ gửi một request.
- Tắt câu chỉ hỏi lại khi câu nằm trong đề nháp (nêu tên đề) hoặc cặp là `CASE_ONLY`. Hai câu ở hai nhóm khác nhau thì hỏi gộp kèm số câu mỗi nhóm.
- 409 `PAIR_ALREADY_RESOLVED` và 404: báo rồi sang cặp kế. 409 `CONCURRENCY_CONFLICT`: tải lại và ở nguyên cặp đó để người dùng xem nội dung mới. Quay lại từ tab khác thì cặp tự tải lại.
- **Tô nổi chỗ khác hoa thường** (`caseDiff.ts`, `highlightMarks.ts`): đánh dấu chữ bằng hai ký tự vùng dùng riêng của Unicode trước khi dựng Markdown, rồi đổi thành `<mark>` trong cây HTML. Không cần HTML thô (D-17). Công thức, mã nguồn, ảnh và địa chỉ link không bị đánh dấu.

### 3.3 Exam builder

**Sao chép link cho học sinh** (`CopyStudentLinkButton`): ở đầu trang chi tiết đề, cột "Link" của danh sách đề và mỗi đề trong trang quản lý Phòng luyện. Chép `<origin>/student/exams/{slug}`, đề chưa có slug thì dùng mã đề (D-91) (trang đề phía học sinh; chưa đăng nhập thì đăng nhập xong quay lại đúng trang). Đề nháp: nút khóa. Đề chỉ cho người được gán / đang đóng: vẫn chép nhưng nhắc học sinh ngoài danh sách gán / đề đóng sẽ chưa vào làm được. Quyền vào đề vẫn do backend kiểm tra như mọi lần mở đề.

**Trang đề mở bằng tên hoặc mã (D-91, `StudentPages.tsx`):** tham số có dạng GUID thì gọi `GET /student/exams/{examId}`, không thì gọi `by-slug`. Khác `slug` server trả về (mở bằng mã, hoặc sai hoa / thường) thì tự đổi thanh địa chỉ bằng `navigate(..., { replace: true })`: giữ query string, không thêm bước vào lịch sử, đưa sẵn dữ liệu vào cache để không nháy "Đang tải". Vì vậy các link nội bộ vẫn dùng mã đề. Nút Bắt đầu luôn gửi `examId` lấy từ dữ liệu, không lấy từ URL.

**Thông tin đề (trang chi tiết đề) và tab "Cấu hình" của phiên bản tự lưu** (hook dùng chung `useAutoSave` + `AutosaveIndicator` ở `components/common/autosave.tsx`), không có nút Lưu: gom thay đổi, gửi `PUT /exams/{id}` sau 0,8 giây kể từ lần gõ cuối hoặc ngay khi rời ô; đang lưu mà có thay đổi mới thì lưu tiếp; rời trang thì gửi nốt. Mỗi lần lưu dùng `rowVersion` mới nhất trả về. Góc thẻ hiện "Đang lưu… / Đã lưu lúc … / Chưa lưu được"; thiếu mã hoặc tên thì không gửi. Không có quyền `Exam.Update` thì form chỉ xem.

```text
ExamBuilder
├── Bước 1  ExamBasicInfo      tên, mã, mô tả, hướng dẫn, khung giờ, số lượt, cách tính điểm thi lại
├── Bước 2  QuestionPicker     tìm trong ngân hàng, lọc, chọn nhiều → thêm
│           SelectedQuestionList  sắp xếp kéo thả, sửa điểm, xóa, cảnh báo "câu gốc đã thay đổi", đồng bộ
├── Bước 3  ExamSettings       thời lượng, % đạt, ScoreVisibility, ReviewPolicy
├── Bước 4  AccessSettings     PUBLIC / ASSIGNED, bảng Lớp được gán và Người được gán
├── Bước 5  ExamPreview        render bằng đúng component ExamPlayer ở chế độ preview (không lưu, không tính giờ)
└── Bước 6  PublishDialog      gọi /validate, hiển thị toàn bộ lỗi kèm liên kết tới bước tương ứng, xác nhận publish
```
- Khi đề đã publish, builder mở version DRAFT (nếu có) hoặc có nút "Tạo phiên bản mới".
- Bảng "Phiên bản" ở trang chi tiết đề có thao tác theo dòng (hiện theo quyền): version DRAFT → "Xuất bản" (`Exam.Publish`;
  hộp thoại gọi `validate` trước, chỉ cho xác nhận khi hợp lệ, báo version PUBLISHED hiện tại sẽ chuyển ARCHIVED);
  version PUBLISHED → "Đóng" khi đề `PUBLISHED`, "Mở lại" khi đề `CLOSED` (`Exam.Close`; đóng / mở là trạng thái của đề).
  Version ARCHIVED không có thao tác. Publish khi đề đang `CLOSED` không tự mở lại đề.
- **Điểm trong đề (D-82):** mọi ô điểm nhận 0,01–100, bước 0,01; câu chưa có điểm thì để ô trống và có cảnh báo khi `missingScoreCount > 0`. Thẻ **"Cân đối điểm"** đặt điểm theo loại câu cố định và theo quy tắc pool, chia đều theo tổng điểm, bấm "Áp dụng" mới gọi `PUT …/scores` một lần. Tổng khác 10 chỉ nhắc, không chặn.
- **Đề bốc từ file (D-81):** hộp thoại Import ở trang Nhập đề có ba lựa chọn và form bốc (chung cả file / theo loại câu / theo mức độ), kiểm tra đủ câu và đủ điểm trước khi gửi. Form quy tắc pool và trang Ngân hàng câu hỏi lọc được theo ngân hàng nhỏ (`GET /question-sets`).
- **Nhóm biến thể trong đề (D-106):** thẻ quy tắc pool hiện số câu khác nhóm khi ít hơn số câu ứng viên, báo đỏ số còn thiếu ở bản nháp. `poolVariantShortage` chỉ hiện khi từng quy tắc đã đủ. `variantGroupsChanged` thì nhắc bấm "Làm mới". Hai câu cố định cùng nhóm chỉ nhắc, không chặn. Lỗi `INSUFFICIENT_VARIANT_GROUPS` và `POOL_VARIANT_SHORTAGE` hiện nguyên lời server vì có số còn thiếu, nên không có bản dịch trong `vi.json`.
- **Giáo viên chấm tự luận** (công tắc ở form tạo đề và tab Cấu hình, D-80, D-93): có ở cả đề tính điểm và đề luyện, mặc định bật; đổi loại đề không tự đổi công tắc; khóa sau khi phát hành. Đề luyện ghi thêm rằng học sinh có làm tự luận phải chờ chấm xong mới có tổng điểm và xem lại được bài.
- **Gán đề** (`AssignmentTables.tsx`, trang chi tiết đề, D-78): hai bảng "Lớp được gán" và "Người được gán". Mỗi thay đổi lưu ngay cho đúng dòng đó, không có nút Lưu chung, không ảnh hưởng dòng khác.
  - Lớp: giờ đóng đề, quyền xem lời giải. Học viên: thêm ghi chú. Để trống = theo lớp, rồi theo đề. Gán / bỏ gán cần `Exam.Assign`; sửa cài đặt của dòng cần `Exam.Update`.
  - Gửi `rowVersion` của **dòng gán**. Gặp 409 thì báo và tải lại, không ghi đè giá trị người khác vừa đặt.
  - Ở mức xem lại "Sau khi đề đóng" có dòng cho biết đáp án mở từ lúc nào, hoặc lý do chưa mở (còn dòng không có giờ đóng, còn lượt đang làm). Cho thi tiếp khi mọi giờ đóng đã qua thì phải xác nhận.
  - Đề `PUBLIC` dùng giờ đóng chung nên khóa ô giờ riêng. Nhóm đã gán chỉ hiện thành ghi chú.
- Version PUBLISHED / ARCHIVED chỉ ở chế độ đọc, trừ tab "Sửa nội dung" (mục 3.4) và thao tác "Sửa đáp án / Hủy câu" (cần permission `Exam.Regrade`, có hộp thoại nhập lý do, hiển thị số lượt bị ảnh hưởng trước khi xác nhận).

### 3.4 Kết quả và lượt thi
- Trang `/admin/exams/:id/results` có 5 tab, mỗi tab chỉ hiện khi có quyền. Mở thẳng một tab bằng `?tab=`; thiếu tham số hoặc không có quyền với tab đó thì mở tab đầu tiên tài khoản được xem.

  | Tab | `?tab=` | Quyền |
  |---|---|---|
  | Kết quả | (không cần) | `Result.View` |
  | Lượt thi | `attempts` | `Attempt.View` |
  | Chấm tự luận | `essays` | `Attempt.Grade`; có ở cả đề luyện (D-93) |
  | Thống kê câu hỏi | `stats` | `Result.View` (bảng học sinh × câu), `Report.View` (bảng tỉ lệ) |
  | Sửa nội dung | `content` | `Exam.View` để xem; quyền sửa ở dưới |

- **Sửa nội dung** (`EditContentTab.tsx`):
  - Sửa đáp án, hủy câu (`Exam.Regrade`): hỏi lý do một lần, lưu lần lượt từng câu, có hiệu lực và chấm lại ngay trên phiên bản đang chọn (D-11). Câu lỗi giữ nhãn "Đã sửa"; câu đã lưu không gửi lại.
  - Sửa chữ (`Exam.Update`): tạo một bản nháp mới, phiên bản đang dùng giữ nguyên; học viên chỉ thấy sau khi phát hành (D-79). Phần đáp án được lưu trước, phần chữ sau.
  - Khóa sửa chữ và ghi rõ lý do khi: không có quyền, phiên bản đã lưu trữ, có xáo trộn, có câu bốc ngẫu nhiên. Đề đã có bản nháp thì báo trước khi lưu, chưa ghi gì.
- **Chấm tự luận** (`ManualGradingTab.tsx`, D-80): lọc chờ chấm / đã chấm, xem đề, đáp án mẫu, ảnh của học sinh (và chữ, ở bài làm trước D-89), nhập điểm và nhận xét. Tên tab có số **câu** đang chờ. Liên kết trong email mở thẳng `?tab=essays`; người có `Attempt.Grade` mà không có `Exam.View` được chuyển sang `/admin/essay-grading/:examId` (D-90).
- Tab Lượt thi có cột "Email giáo viên" (`SubmissionEmailCell.tsx`): trạng thái, lý do lỗi, nút "Gửi lại" khi gửi lỗi hoặc chưa gửi (`Attempt.Grade`).
- Bảng học sinh × câu: câu tự luận được một phần điểm hiện số điểm, trọn điểm là ✓, 0 điểm là ✗; đề không chấm tay hiện "TL".
- Bảng kết quả: lọc, chuyển giữa "điểm chính thức" và "tất cả lượt", export Excel.
- Chi tiết lượt thi:
  - Từng câu với câu trả lời, đáp án đúng, điểm.
  - Dòng thời gian sự kiện (`AttemptEvents`); IP, user agent.
  - Nút gia hạn / buộc nộp / hủy lượt (đều bắt buộc nhập lý do).

### 3.4a Trang Chấm tự luận (D-90, D-92)
- Menu "Chấm tự luận" ở nhóm "Đề và câu hỏi", ngay dưới "Phòng luyện", chỉ hiện khi có `Attempt.Grade`. Số đỏ (`PendingEssaysBadge.tsx`) lấy từ `GET /admin/essay-grading/pending-count`, hiện ở cả menu máy tính và ngăn trượt trên điện thoại; bằng 0 hoặc API lỗi thì ẩn số, lần hỏi thành công kế tiếp thì hiện lại.
- **Số đỏ phải khớp ô "Chưa chấm" (D-92):** cập nhật ngay khi mở trang Chấm tự luận, chấm xong hoặc quay lại tab trình duyệt; để yên thì hỏi lại mỗi 1 phút, tab đang ẩn thì không hỏi. `App.tsx` tắt `refetchOnWindowFocus` cho toàn ứng dụng nên số đỏ và trang tổng phải tự bật. Trang tổng không dùng dữ liệu tạm (`staleTime: 0`) và chép số vừa tải sang số đỏ; hai màn sau thì gọi hỏi lại số đỏ khi mở (`pendingCount.ts`).
- Ba màn (`EssayGradingPages.tsx`), hai màn sau có đường quay lại màn trước; bấm vào hàng để mở. Từ khóa, bộ lọc và số trang của hai màn đầu nằm trên URL:
  1. **Các đề:** 4 ô tổng (Đề có bài nộp, Bài nộp, Chưa chấm, Đã chấm), ô tìm đề, bảng đề (mã, tên, thời gian đóng, số học sinh nộp, số câu tự luận, số lượng đã chấm). Dưới bảng ghi chỉ tính học sinh có làm phần tự luận. Gồm học sinh mọi lớp; không dùng `seesAllClasses`.
  2. **Học sinh của đề:** 3 ô tổng của đề; lọc Chờ chấm (mặc định) / Đã chấm / Tất cả, tìm theo họ tên hoặc tên đăng nhập.
  3. **Bài của một học sinh:** chỉ câu tự luận cần chấm, ở mọi lượt; câu đã chấm vẫn hiện để sửa. Dùng chung thẻ chấm (`GradeCard.tsx`) với tab ở mục 3.4. Liên kết "chi tiết lượt thi" chỉ hiện khi có `Attempt.View`.
- **Thẻ chấm tự lưu (D-96)**, không có nút Lưu (`gradeDrafts.ts`, `useGradeAutosave.ts`; quy tắc ở `02` mục 2.3):
  - Gửi sau 0,8 giây ngừng gõ điểm, 3 giây ngừng gõ nhận xét, hoặc ngay khi rời ô, bấm Enter hay ẩn tab. Chỉ gửi khi nội dung hợp lệ và khác bản đã lưu. Mỗi câu chỉ có một request lưu tại một thời điểm; gõ tiếp trong lúc lưu thì lưu tiếp khi xong.
  - Lưu lỗi: giữ nội dung, báo lỗi, **không tự gửi lại**; bấm "Thử lại" hoặc gõ tiếp mới gửi. 409: hiện điểm hiện có, chờ người chấm chọn.
  - Nội dung chưa lưu nằm ngoài component, theo từng câu: đổi trang, đổi bộ lọc thì gửi nốt; chưa gửi được thì báo và còn nguyên khi mở lại. Đóng hoặc tải lại tab thì trình duyệt hỏi lại (`beforeunload`). Đăng xuất hoặc đổi người thì bỏ.
  - **Sau khi lưu không tải lại danh sách hay ảnh:** ghi điểm mới vào dữ liệu đang có và chỉ đánh dấu các bảng liên quan là cũ để lần mở sau tải mới (tab Kết quả, Lượt thi tải khi đổi tab). Số đỏ chỉ hỏi lại khi lượt thi vừa hết câu chờ.
  - Đang lọc "Chờ chấm" ở tab trong trang đề, thẻ vừa chấm đứng yên; có nút "Tải lại bài chờ chấm". Chuyển sang trang sau khi đã chấm vài bài thì lùi lại một trang để không sót bài dồn lên.
- **Tải bài về để chữa / Nạp bài đã chữa (D-95)**, hai nút ở màn 2 (`DownloadPackageDialog.tsx`, `ImportGradesDialog.tsx`, `gradingFiles.ts`; quy tắc ở `02` mục 2.3a):
  - Trình duyệt tự giải nén, chỉ gửi chữ của file `.md` và tên ảnh để xem trước. Zip có cả `anh/` và `da-chua/` thì chỉ lấy `da-chua/`.
  - Bài đã có điểm không tích sẵn. Gửi từng bài, tối đa 3 bài cùng lúc; bài lỗi có nút thử lại, riêng `GRADE_CHANGED` thì phải kiểm tra lại từ đầu.
  - Ảnh đã chữa đi qua `prepareAnswerImage` như ảnh bài làm; xem trước dùng `data:`, không dùng `blob:` (CSP).
- Khối "Bài đã chữa" nằm ngay dưới ảnh bài làm ở thẻ chấm, chi tiết lượt thi và trang kết quả; `gradedImages` rỗng hoặc không có thì không hiện khối.
- Tài khoản chỉ có `Attempt.Grade` đăng nhập thì vào thẳng trang này; có thêm `Attendance.Take` (như vai trò Giáo viên mặc định) thì vẫn vào trang Điểm danh.

### 3.5 Kho video bài giảng

- Form bài giảng: dán link YouTube thì tự lấy tiêu đề video (`/api/videos/youtube-info`) điền vào ô tiêu đề khi ô trống hoặc
  đang là tiêu đề tự điền trước đó; người dùng đã tự gõ tiêu đề thì chỉ hiện nút "Dùng tiêu đề này". Ô "Mô tả / Ghi chú" cũng
  được điền tiêu đề video theo cùng quy tắc (trống hoặc đang là giá trị tự điền). Ảnh bìa lấy từ mã video.
- Ô "Lớp học được xem" và bộ lọc lớp lấy **toàn bộ** lớp học (`classesApi.listAll`, gọi lần lượt từng trang 100 lớp;
  hook `useAllClassrooms`), tìm theo mã hoặc tên. Video gắn với Lớp học (`Classrooms`), không phải Nhóm người dùng.
  Form chọn được **nhiều lớp** (`components/common/MultiSearchableSelect.tsx`: lớp đã chọn là thẻ, bấm × để bỏ);
  không chọn lớp nào = bài chung. Thẻ / trang xem hiện nhãn từng lớp (`LessonClassBadges`, quá 3 lớp gộp "+N lớp").
- Form bài giảng không có ô thời lượng và thứ tự sắp xếp: tạo mới gửi mặc định (`durationMinutes` null, `displayOrder` 0),
  sửa thì gửi lại giá trị đang lưu của bài giảng.
- Danh sách bài giảng là **bảng** dùng chung cho quản trị và học viên (`VideoListTable.tsx`, 20 bài / trang): STT, ngày, tên bài, Xem video, Link tài liệu, Link BTVN, Đề luyện, ghi chú; quản trị có thêm cột thao tác. Ở trang học viên (D-76): ghi chú là dòng phụ dưới tên bài, điện thoại mỗi bài là một thẻ, bấm "Tài liệu PDF" mở trang xem với `?open=document` (chỉ khung tài liệu, video chưa phát); ở trang quản trị thì mở cửa sổ xem PDF.
- Bấm xem bài giảng mở **tab mới** tới trang xem toàn màn hình (`features/videos/VideoWatchPage.tsx`, không có menu):
  admin `/admin/videos/:id/watch` (quyền `Video.View`, `GET /api/videos/{id}`), học viên `/student/videos/:id/watch`
  (`GET /api/student/videos/{id}`). Tab mới tự lấy phiên đăng nhập qua refresh cookie.
- Xem bài có cả video và tài liệu (`documentUrl`): video bên trái, tài liệu Drive bên phải;
  thanh giữa (`features/videos/SplitView.tsx`, `role="separator"`) kéo bằng chuột / cảm ứng, phím mũi tên ±5%,
  Home / End, nhấp đúp để chia đều; tỉ lệ 15–85% nhưng mỗi khung không nhỏ hơn 240px (xếp dọc: 160px) để không bị che mất.
  Video YouTube / file trực tiếp luôn giữ tỉ lệ 16:9 và co vừa khung (`.lesson-media-fit`, container query), không bị cắt.
  Màn hẹp hơn 768px xếp trên / dưới. Khi kéo, hai khung không nhận chuột (`pointer-events: none`) để iframe YouTube / Drive
  không giữ mất sự kiện.
- Khung bên phải có các thẻ "Tài liệu PDF", "Bài tập về nhà" và "Luyện đề" (chỉ học viên; làm bài ngay trong khung bằng `EmbeddedExamPlayer`, nộp xong hiện điểm tại chỗ, D-75); bài có gì thì hiện thẻ đó. Thanh trên có nút bật / tắt "Video" và "Tài liệu", luôn còn ít nhất một khung.
- Bài chỉ có tài liệu Drive (link ở `videoUrl`): xem toàn màn hình như trang xem của Drive.
- **"Bài tập về nhà"** (`homeworkUrl`, D-39) chỉ mở PDF Drive: khung bên phải của trang xem (thẻ "Bài tập về nhà", kèm "Mở bài tập trong tab mới"), hoặc cửa sổ xem PDF từ nút "Link BTVN" ở danh sách (`DrivePdfButton` trong `HomeworkButton.tsx`). Không có ô làm bài, không nộp, không chấm. Bài không có link thì không hiện nút. Muốn làm bài có điểm thì dùng "Luyện đề" (`02` mục 5.2e).

### 3.6 Phòng luyện (D-49)

- `/admin/practice-room` (menu "Phòng luyện", quyền `PracticeRoom.Manage`). Trái: danh sách mục kèm số đề (điện thoại: ô chọn mục). Phải: thêm đề, đưa mục lên / xuống, ẩn / hiện, sửa, xóa (có xác nhận). Mục con thụt vào dưới mục gốc; "Thêm mục con" có ở mục gốc; sắp thứ tự trong cùng cấp (D-52).
- Đề trong mục: tìm theo mã / tên, phân trang 20; chọn nhiều để bỏ (có xác nhận); sắp thứ tự bằng mũi tên, sửa số vị trí (chuyển được sang trang khác) hoặc kéo thả (tắt khi đang tìm).
- Hộp "Thêm đề" (toàn màn hình trên điện thoại): tìm khi gõ (trễ 300 ms), lọc loại / trạng thái / chuyên đề (chuyên đề cần `Category.View`) / ẩn đề đã có / đề chưa ở mục nào; chọn nhiều qua nhiều trang (tối đa 100), "Chọn cả trang"; đề đã có trong mục hiện nhãn và không chọn lại; ghi rõ đề đang ở mục khác.
- Mỗi dòng đề cho biết ai thấy được: "Mọi học viên", "Chỉ người được gán (n)", hoặc cảnh báo đỏ khi đề giới hạn mà chưa gán cho ai.
- Học viên: xem hai route `/student/exams` và `/student/exams/sections/:sectionId` ở mục 1; mỗi ô mục có thanh tiến độ, trang có bảng xếp hạng tháng và ô "đề được giao" (`02` mục 5.2e, 5.9).

### 3.7 Chấm công & lương, thời khóa biểu, kế toán

Quy tắc tính ở `02` mục 5.4 và 5.7. Chuỗi, ô nhập và tự lưu nằm trong `features/payroll` và `features/accounting`.
- **Chấm công & lương** (`PayrollPage.tsx`): mở khóa bằng mật khẩu cấp 2 trước (`PayrollGate.tsx`, `07` mục 2.1). Thẻ số liệu tháng; tab Tổng hợp, Khối THCS, Khối THPT, Tăng cường, Bảng hệ số & đơn giá, và Phân công chuyên môn (khi có `Timetable.Manage`). Ô chấm công tự lưu; có xóa trắng tháng (hỏi xác nhận) và xuất Excel.
- **Thời khóa biểu** (`TimetablePage.tsx`): lịch theo tuần, từng khối; tự tạo thứ, phòng, khung giờ; chép lịch giữa các tuần.
- **Lịch dạy & lương của tôi** (`MyTeachingPage.tsx`): ca dạy và phiếu lương của mình; trợ giảng tự chấm công và ghi chú.
- **Kế toán** (`AccountingPage.tsx`): mở khóa bằng mật khẩu cấp 2 trước, dùng chung với trang Chấm công & lương (`AccountingRoute.tsx` bọc `PayrollGate.tsx`, D-85, `07` mục 2.1); chọn tháng; học phí theo lớp, học viên (mức CK, học phí, trạng thái thu, ghi chú tự lưu), sổ thu – chi; xuất Excel (D-76). Popup lịch sử học phí có thêm Tên và SĐT phụ huynh (`ParentFields.tsx`, D-97): lưu khi rời ô, Enter hoặc Esc; mỗi lần chỉ gửi ô vừa đổi, SĐT sai thì báo và không gửi, lưu xong không tải lại bảng tháng; quay lại ô khi lần lưu trước chưa xong thì phần gõ thêm được giữ và lưu tiếp.

## 4. Exam player (học viên)

### 4.1 Bố cục
```text
+------------------------------------------------------------+
| C# Basic                     ● Đã lưu        ⏱ 38:25       |
+----------------------------------+-------------------------+
| Câu 3/10                  [☆ Đánh dấu] | Danh sách câu     |
|                                  | [1✓][2✓][3 ][4⚑][5 ]    |
| Nội dung câu hỏi (Markdown)      | [6 ][7 ][8 ][9 ][10]    |
|                                  |                         |
| ( ) A. ...                       | Chú thích:              |
| (•) B. ...                       | ✓ Đã trả lời  ⚑ Xem lại |
|                                  | □ Chưa trả lời          |
| [← Câu trước]      [Câu sau →]   | Đã trả lời: 6/10        |
+----------------------------------+-------------------------+
|                         [ NỘP BÀI ]                        |
+------------------------------------------------------------+
```
- Danh sách câu luôn hiện: cột phải 300px, hoặc nằm trên câu hỏi khi khung chứa hẹp từ 860px trở xuống (điện thoại, khung cạnh video; mục 5b). Đồng hồ luôn cố định ở đầu màn hình.
- Trạng thái câu được thể hiện bằng **biểu tượng và chữ**, không chỉ bằng màu.

### 4.2 Component
```text
ExamPlayer
├── ExamHeader
│   ├── ExamTimer
│   └── SaveStatusIndicator      (Đã lưu / Đang lưu / Chưa lưu – mất kết nối)
├── QuestionPanel
│   ├── AnswerInput → SingleChoiceInput | MultipleChoiceInput | TrueFalseInput | FillInInput
│   └── AnswerImageField         (câu tự luận: chỉ có phần đính kèm ảnh, không có ô gõ, D-80, D-89; chỉ chọn ảnh từ máy, không có nút chụp ảnh)
├── QuestionNavigator
├── MarkForReviewToggle
└── SubmitExamDialog             (liệt kê câu chưa trả lời và câu đánh dấu xem lại)
```

### 4.3 State
```ts
type AnswerDraft = {
  selectedOptions: string[];
  answerText: string | null;
  isMarkedForReview: boolean;
  clientSeq: number;          // seq của lần sửa gần nhất
  syncedSeq: number;          // seq đã được server xác nhận
};

type PlayerState = {
  attemptId: string;
  currentIndex: number;
  questionIds: string[];                     // theo thứ tự câu
  numberQuestionIds: string[];               // câu điền số: số gõ dở chưa được gửi
  answers: Record<string, AnswerDraft>;      // key = attemptQuestionId
  clockOffsetMs: number;                     // serverTime − Date.now() lúc nhận response
  expiredAt: string;
  online: boolean;
};
```
- Dùng `useReducer` (`playerState.ts`). Trạng thái đang nộp là `useState` riêng ở `Player`.
- **Không** lưu `remainingSeconds` trong state; giá trị này được suy ra mỗi lần render: `remaining = expiredAt − (Date.now() + clockOffsetMs)`.
- Một câu "chưa lưu" khi `clientSeq > syncedSeq`.
- **Nội dung câu chỉ dựng lại khi đổi nội dung (CS-304).** `Player` vẽ lại mỗi giây (đồng hồ) và khoảng ba lần cho mỗi lần chọn đáp án (chọn, đang lưu, đã lưu). `MarkdownView` có `memo` nên các lần đó không phân tích lại Markdown và công thức. Component bọc nội dung câu phải truyền chuỗi và bảng `media` giữ nguyên giữa các lần vẽ; tạo object `media` mới trong lúc vẽ là mất tác dụng.

### 4.4 Autosave (D-18, D-98)
Phần gửi, giãn cách và lưu nốt nằm ở `answerSaver.ts` (không phụ thuộc React); `useAutosave` nối nó với state. Chỉ có một bộ hẹn giờ và một request lưu.

1. Người dùng thay đổi câu trả lời: cập nhật state ngay, tăng `clientSeq`, ghi backup. Giao diện **không chờ** server; các bước sau chạy ngầm.
2. Debounce **500 ms** cho mỗi câu. Hết debounce thì đưa câu vào hàng đợi gửi.
3. Hàng đợi gom mọi câu chưa lưu thành một batch `PUT /answers` (tối đa 50 phần tử). **Mỗi thời điểm chỉ có một request lưu đang chạy.**
4. Thành công: cập nhật `syncedSeq`, `clockOffsetMs`, `expiredAt` từ response.
5. Khi lưu lỗi:
   - **Lỗi tạm thời** (mất mạng, hết thời gian chờ, 408, 409, 429, 5xx): thử lại mãi sau 1, 2, 4, 8, 15 giây rồi giữ 15 giây, mỗi lần cộng ngẫu nhiên 0–20%. Hiển thị "Chưa lưu — đang thử lại". Sửa thêm không làm lần thử sớm hay muộn hơn. Khi có sự kiện `online`, gửi lại ngay.
   - **4xx khác, `errors[].field` dạng `answers[i]…` chỉ ra câu sai:** để riêng câu đó, gửi ngay các câu còn lại, hiển thị "Chưa lưu được câu N". Câu đó chỉ được gửi lại khi học viên sửa nó hoặc khi nộp bài.
   - **4xx khác, không rõ câu nào:** dừng, hiển thị "Chưa lưu được, máy chủ từ chối". Gửi lại một lần khi học viên sửa câu bất kỳ hoặc khi nộp bài.
6. Lỗi `ATTEMPT_EXPIRED` / `ATTEMPT_NOT_IN_PROGRESS` / `ATTEMPT_NOT_FOUND`: dừng lưu, xóa backup, báo số câu chưa kịp lưu (nếu có), chuyển sang trang kết quả (trong khung cạnh video thì hiện kết quả tại chỗ).
7. `clientSeq` được sinh bằng `max(lastSeq + 1, Date.now())`. Như vậy seq tăng dần ngay cả qua các lần tải lại trang, và giữa các tab trên cùng một máy.
8. Câu điền số sai định dạng (gõ dở như `0,` hay `-`) **không** được đưa vào batch, vì server từ chối cả batch (`INVALID_NUMBER_FORMAT`). Câu đó vẫn ở trạng thái "Chưa lưu" (có backup trên máy), server giữ đáp án hợp lệ lưu gần nhất; gõ thành số hợp lệ thì gửi như thường.

**Bàn phím số trên trang** (câu điền số; bỏ ngày 11/12/2026, người dùng yêu cầu hiện lại ngày 29/12/2026): 0–9, dấu âm, dấu phẩy, Xóa lùi, Xóa hết. Ô nhập đặt `inputMode="none"` để điện thoại không mở thêm bàn phím riêng; bàn phím máy tính vẫn gõ được.

**Phản hồi nhanh khi làm bài:** chọn đáp án và lưu xong đều làm trang render lại, nên phần nặng không được dựng lại theo:
- `MarkdownView` bọc `memo`: Markdown và công thức KaTeX chỉ dựng lại khi nội dung câu đổi.
- `NavigatorCell` bọc `memo`: chọn đáp án chỉ vẽ lại ô câu vừa đổi.
- Ô đáp án, ô câu và nút chuyển câu trên màn làm bài không có `transition`, để màu đổi ngay khi bấm.
- `usePreloadImages` tải trước hình của 2 câu kế tiếp.
- `useCountdown` chỉ nằm trong component `Timer`, để nhịp mỗi giây không render cả trang.
- Đầu trang không hiện "Đã lưu" / "Đang lưu" (người dùng yêu cầu ngày 29/12/2026); chỉ hiện nhãn "Chưa lưu" khi gửi lỗi, mất mạng hoặc số đang gõ dở.

**Backup cục bộ:**
- Key `exam_attempt_{attemptId}` trong **`sessionStorage`** (không dùng `localStorage`, vì phòng máy dùng chung).
- Chỉ lưu câu trả lời và `clientSeq` của học viên. **Không bao giờ** lưu đáp án đúng, token hay điểm.
- Khi tải lại trang:
  - Lấy lượt thi từ server.
  - Với từng câu, nếu backup có `clientSeq` lớn hơn giá trị server trả về thì dùng bản backup và đưa vào hàng đợi gửi lại.
- Xóa backup khi server xác nhận lượt thi đã kết thúc (nộp thành công, hoặc mã lỗi ở điểm 6) hoặc khi đăng xuất. Nộp lỗi thì giữ nguyên.

**Nhiều tab:**
- Dùng `BroadcastChannel('attempt_{id}')` để phát hiện tab khác đang mở cùng lượt thi.
- Hiển thị cảnh báo "Bài thi đang mở ở một tab khác" và ghi sự kiện `MULTI_TAB_DETECTED`.
- Nhờ `clientSeq`, dữ liệu vẫn đúng ngay cả khi học viên bỏ qua cảnh báo.

### 4.5 Timer
- Tính lại mỗi giây từ `expiredAt` và `clockOffsetMs`. Không lưu bộ đếm cục bộ.
- Cảnh báo ở mốc 5 phút và 1 phút: thông báo `role="status"`; ở mốc 1 phút đồng hồ chuyển màu **và** có chữ "Sắp hết giờ".
- Khi `remaining ≤ 0`:
  - Hiển thị lớp phủ "Đã hết giờ, đang nộp bài…".
  - Đóng hộp thoại đang mở; đang lưu để nộp tay thì chuyển sang luồng này, đang gọi `submit` thì chờ lệnh đó.
  - Lưu nốt câu trả lời và chờ ảnh (tối đa 20 giây) **song song**. Lưu lỗi tạm thời thì thử lại sau 1, 2, 4, 8 giây rồi giữ 8 giây.
  - Gọi `submit` khi xong cả hai, chậm nhất **25 giây sau hạn** theo giờ server (ân hạn là 30 giây, `Exam:SubmitGraceSeconds`; đặt thấp hơn thì phải sửa mốc này). Còn câu chưa lưu thì báo số câu sau khi nộp (D-98).
  - Backend vẫn là bên quyết định cuối cùng; nếu tab bị đóng, job nền sẽ nộp.
- `clockOffsetMs` và `expiredAt` lấy lúc mở trang làm bài, sau đó chỉ cập nhật từ response của `PUT /answers`. Không có lệnh gọi định kỳ nào hỏi lại server.
- *Lệch chưa xử lý (12/2026), chờ quyết định sửa code:* thiết kế ban đầu là mỗi 60 giây gọi `GET /attempts/{id}` để nhận gia hạn, code chưa làm. Quản trị gia hạn mà từ đó tới hạn cũ học viên không lưu thêm câu nào và không tải lại trang thì trình duyệt vẫn tự nộp theo hạn cũ, phần gia hạn bị mất. Cách tạm: sau khi gia hạn, báo học viên tải lại trang làm bài.

### 4.6 Nộp bài
- `SubmitExamDialog` hiển thị số câu chưa trả lời, số câu đánh dấu xem lại, và cảnh báo nếu còn câu chưa lưu.
- Khi xác nhận:
  - Lưu nốt mọi câu, theo lô 50 câu, gồm cả câu đang bị để riêng. Dừng khi gặp lỗi 4xx (sau khi đã lưu các câu không sai), ba lần lỗi tạm thời, hoặc đủ 15 giây.
  - Lưu đủ thì gọi `submit` và vô hiệu hóa nút.
  - **Còn câu chưa lưu thì không gọi `submit` (D-98):** hộp thoại nêu số câu và ba nút "Thử lại", "Vẫn nộp" (nộp ngay, không chờ request đang treo), "Làm tiếp". Tự lưu xong trong lúc đang hỏi thì hộp thoại trở về dạng xác nhận, không tự nộp.
  - Số gõ dở (`0,`) không chặn việc nộp; hộp xác nhận ghi một dòng riêng.
  - Thời gian từng câu chỉ được chờ thêm tối đa 2 giây.
  - Lỗi mạng thì thử lại. `submit` là idempotent nên an toàn khi gọi lặp.
- `beforeunload` cảnh báo khi còn câu chưa lưu hoặc ảnh chưa tải lên.
- **Ảnh bài làm (D-80):** `useAnswerImages` đặt ở `Player` nên chuyển câu vẫn tải tiếp; các thao tác ảnh chạy lần lượt để giữ thứ tự trang. Mỗi ảnh được thu nhỏ và xuất lại JPEG (`utils/answerImage.ts`) trước khi gửi. Đọc ảnh và hiện ảnh nhỏ bằng `data:`, không dùng `blob:` vì CSP chặn. Ảnh HEIC mà trình duyệt không đọc được thì báo chọn ảnh JPG.
  - Còn ảnh đang tải hoặc lỗi: nút "Nộp bài" trong hộp xác nhận bị khóa; học sinh thử lại, hoặc chọn "Nộp không kèm ảnh này". Ảnh chỉ bị bỏ đúng lúc gọi `submit`.
  - Hết giờ: chờ ảnh đang tải tối đa 20 giây rồi nộp; ảnh không kịp thì báo số ảnh bị thiếu.
- Hộp nộp bài của đề chấm tay ghi "Phần tự luận sẽ được giáo viên chấm."; không nhắc tới email.

### 4.7 Sự kiện lượt thi
- Lắng nghe:
  - `visibilitychange`, `blur`, `focus`: có debounce, gộp các sự kiện cách nhau dưới 1 giây.
  - `online`, `offline`, `fullscreenchange`.
  - `paste` trong ô điền đáp án.
- Gửi theo lô mỗi 10 giây hoặc khi có ≥ 20 sự kiện.
- Không chặn thao tác của học viên. Đây là công cụ ghi nhận, **không phải** chống gian lận tuyệt đối.
- Hiển thị một dòng thông báo ở trang bắt đầu: "Hệ thống ghi nhận việc rời khỏi trang thi."

### 4.7b Thời gian từng câu

`useQuestionTimer` (playerHooks) đo ngầm thời gian câu đang mở, dừng khi tab ẩn; gửi tổng cộng dồn mỗi 15 giây, khi đổi câu, `pagehide` và trước khi nộp. Không hiển thị khi làm bài. Xem lại bài (học viên và trang chi tiết lượt thi của giáo viên) hiện `QuestionTimeBadge`: thời gian + nhãn "Làm lâu" khi vượt `slowThresholdSeconds` (02 mục 6.8).

### 4.7c Nhận xét bài làm

`AttemptFeedbackCard` (features/attempts) đặt trên phần xem lại từng câu ở trang kết quả học viên và trang chi tiết lượt thi; logic ở `attemptFeedback.ts` (02 mục 6.9).

### 4.8 Kết quả học viên
- Điểm, điểm tối đa, phần trăm, số câu đúng / tổng, thời gian làm bài, thời điểm nộp, Đạt / Không đạt (nếu có cấu hình).
- Khối "Đã nộp bài" (`SubmittedCard.tsx`, D-80): điểm phần tự động chấm (khi được xem điểm), "Tự luận chờ giáo viên chấm", nút "Tải bài làm của tôi (.md)".
- Nếu điểm bị ẩn: "Đã nộp bài. Điểm sẽ được công bố lúc …" (dùng `reviewAvailableAt` hoặc `endAt`).
- Nếu được xem lại: từng câu với lựa chọn của học viên, đáp án đúng, giải thích.

### 4.9 Trang điểm danh (D-31)

- Điểm BTVN, điểm KTĐG và "BTVN giao cho buổi sau" đều do giáo viên nhập; không lấy từ lượt thi, đề luyện hay link bài tập của video. "BTVN giao cho buổi sau" không hiện ở cổng học viên (`02` mục 5.2).
- Chọn lớp (ô tìm) và ngày (nút ‹ ›, không chọn ngày tương lai); lớp / ngày nằm trên URL để mở lại đúng buổi.
- **Lưu tự động:** mỗi thay đổi đánh dấu học sinh "chờ lưu", gom lại gửi sau 0,8 giây (một request `PUT` cho nhiều thay đổi); đổi lớp / ngày hoặc xuất Excel thì gửi ngay; lỗi thì giữ lại để gửi lần sau và hiện "Thử lại". Đang chờ lưu mà đóng tab → trình duyệt hỏi lại.
- Dữ liệu buổi không tải lại ngầm (`staleTime: Infinity`, không refetch khi focus) để không ghi đè thao tác đang làm.
- Thẻ thống kê (sĩ số / có mặt / muộn / có phép / không phép) bấm để lọc; thêm lọc "chưa điểm danh", "BTVN cần lưu ý" (thiếu, không làm hoặc điểm < 5); sắp xếp theo STT hoặc điểm.
- Điểm: nút − / + (bước 0,5), gõ được dấu phẩy, tối đa 2 chữ số thập phân (gõ thừa thì làm tròn); `Enter` / `↓` / `↑` sang dòng khác; phím `/` tìm học sinh. Nhập điểm khi chưa chọn mức BTVN thì gợi ý mức (≥ 8,5 Xuất sắc, ≥ 5 Đạt, còn lại Làm thiếu).
- Cột **Điểm KTĐG** (thay cột chọn mức BTVN) nhập giống cột **Điểm BTVN**: nút − / +, gõ dấu phẩy, `Enter` / `↓` / `↑` sang dòng khác; báo cáo học tập ngày (bảng và ảnh PNG) có cột ĐIỂM KTĐG đứng trước ĐIỂM BTVN. Ô tích "Chỉ học sinh đã điểm danh" bỏ các em chưa có trạng thái điểm danh (em vắng vẫn giữ).
- Học sinh chưa chọn trạng thái điểm danh thì **để trống** ở nơi chỉ hiển thị trạng thái (lịch sử, báo cáo, tin tổng kết, file Excel). Ô chọn và bộ lọc trên màn điểm danh vẫn có mục "Chưa điểm danh".
- "Tất cả có mặt" / "100% Đạt BTVN" chỉ áp cho học sinh chưa điểm danh / chưa chấm, không ghi đè lựa chọn đã có.
- Nhận xét nhanh (chip) theo trạng thái và học lực; không thêm câu đã có.
- Báo cáo Zalo, tổng kết tháng: soạn ở client (`attendanceLogic.ts`), giáo viên sao chép.
- **Gửi Zalo tự động (D-45):** nút "Gửi Zalo tự động" (cần `Zalo.Send`) trên trang Điểm danh, bị khóa khi điểm danh đang lưu / lỗi; bấm thì chờ `flush()` xong mới mở `ZaloBroadcastModal` (`features/attendance/`). Ba tab: "Báo cáo buổi học" (hạn nộp, chú ý), "Thông báo chung" (nội dung ≤ 200 ký tự), "Đã gửi" (tiến độ từng đợt, tự làm mới 5 giây khi còn tin chờ, gửi lại tin lỗi, hủy tin chờ). Luôn xem trước người nhận + lý do bị bỏ qua và bắt xác nhận trước khi gửi; chuỗi hiển thị ở `i18n/vi.json` khối `zalo`. `GET /api/zalo/status` báo `enabled = false` thì chỉ hiện hướng dẫn cấu hình.
- Biểu đồ tháng trong lịch sử của học sinh (chỉ phía giáo viên; báo cáo "Xem nhận xét" không có biểu đồ): SVG tự vẽ, dải màu ≥ 8 / 6,5 / 5 / < 5 (không thêm thư viện biểu đồ).

## 5. Quy tắc UX chung

- Chỉ dùng Bootstrap 5 / `react-bootstrap`.
- **Form:**
  - Mọi trường đều có label; lỗi hiển thị ngay dưới trường.
  - Vô hiệu hóa nút submit khi đang gửi; có trạng thái loading.
  - Toast thông báo thành công / thất bại.
  - Hỏi xác nhận trước thao tác không đảo ngược được.
- **Bảng:** phân trang phía server, sắp xếp theo whitelist, cuộn ngang khi màn hình hẹp.
- **Xử lý lỗi:** map `errors[].code` sang thông điệp i18n. Lỗi 409 `CONCURRENCY_CONFLICT` hiển thị "Dữ liệu đã được người khác cập nhật" kèm nút tải lại.
- **Ngày giờ:** hiển thị theo `Asia/Ho_Chi_Minh`, định dạng `dd/MM/yyyy HH:mm`. Ô nhập ngày giờ được hiểu theo giờ Việt Nam rồi đổi sang UTC trước khi gửi.
- **Markdown:** một component `MarkdownView` duy nhất dùng `react-markdown` + `remark-gfm` + `remark-math` / `rehype-katex` (công thức LaTeX `$…$`), không có `rehype-raw`. Liên kết mở tab mới với `rel="noopener noreferrer"`. Code block dùng font monospace, cuộn ngang được.
- **Ảnh (D-27):** `MarkdownView` chỉ hiển thị `![mô tả](media:<id>)` bằng URL trong bảng `media` của DTO (cung cấp qua `<MediaUrls value={dto.media}>` hoặc prop `media`); ảnh không có trong bảng hiện "(ảnh không hiển thị được)" và không tải gì; ảnh ngoài (`http…`) bị bỏ. Ảnh co theo chiều rộng khung (màn hình 360 px), lựa chọn đáp án hiển thị ảnh inline tối đa 10rem. Trình soạn câu hỏi có nút "Chèn ảnh" cho đề bài, từng lựa chọn và phần giải thích; tab Xem trước hiển thị cả lựa chọn và giải thích. Ảnh mới chọn là **ảnh chờ lưu** (`features/questions/pendingImages.ts`): xem trước bằng data URL (CSP đã cho `img-src data:`), có danh sách "Ảnh đã chọn — chưa lưu lên máy chủ" với nút Bỏ; bấm Lưu thì tải lên các ảnh còn dùng, thay mã tạm bằng id thật, rồi lưu câu hỏi (02-nghiep-vu mục 1.4).
- **Giao diện (theme):** Bootstrap 5 biên dịch từ Sass (`src/theme.scss`) + `src/styles.css`. Giữ màu nhận diện SClass (navy `#0c2363`, cyan `#00d2ff`, đỏ ở khẩu hiệu) cho logo, thanh trên; nút chính của quản trị `#143b87`, của cổng học viên `#2563eb`, của màn làm bài `#0f1e3d` (D-83, mục 5b); thêm mảng **pastel** (vàng chanh, tím nhạt, xanh trời, hồng…) cho nền loang, ô icon, đầu thẻ — tham khảo phong cách landing page giáo dục (bản cập nhật 2026-11). Màu nhấn theo khu chức năng: `.accent-blue|indigo|violet|pink|sky|teal|green|amber|orange` (đặt `--accent`, `--accent-soft`, `--accent-strong`). **Font:** tiêu đề, số liệu, nút, menu dùng **Be Vietnam Pro**; nội dung đọc (câu hỏi, bảng, form) giữ **Arial**. Font và **Bootstrap Icons** đóng gói trong bản build (không tải từ CDN nên CSP không đổi). Thành phần dùng chung: `page-title` (tiêu đề trang có gạch màu), `page-hero` (banner navy, hiện chỉ dùng ở trang một mục Phòng luyện), `stat-card` + `stat-icon` (thẻ số liệu, icon trên nền màu nhạt), `exam-card` + `exam-card-band` (thẻ đề / lớp có mảng pastel phía trên, icon nổi ở mép), `section-title` + `section-title-icon`. Bố cục: admin có sidebar trắng, icon trong ô màu nhạt, mục đang chọn nền navy; Tổng quan theo mục 3.1 (không có banner chào); học viên có thanh đầu navy, thẻ đề có thanh tiến độ lượt thi; trang đăng nhập / đăng ký: nền pastel loang, giới thiệu (tiêu đề có từ tô màu, 3 điểm nổi bật đánh số) bên trái, form bo lớn với nhãn nổi bên phải. Hiệu ứng trôi nhẹ tắt khi người dùng bật giảm chuyển động (`prefers-reduced-motion`). **Trang làm bài và trang kết quả** (`src/styles-exam.css`): thanh trên kính mờ có thanh tiến độ số câu đã trả lời, đồng hồ dạng viên (xanh trời → vàng khi còn ≤ 5 phút → đỏ nhấp nháy khi còn ≤ 1 phút), thẻ câu hỏi có dải màu trên cùng, phương án bấm chỗ nào trong ô cũng chọn, bảng câu dạng lưới (đang mở: navy; đánh dấu xem lại: vàng cả ô kèm cờ ở góc; đã trả lời: xanh lá nhạt; chưa trả lời: trắng, viền xám; trùng nhiều trạng thái thì lấy màu đứng trước) kèm vòng tròn % đã làm màu xanh dương, khối "Nộp bài" cuối trang; trang kết quả tông trung tính: thẻ tóm tắt có điểm, nhãn Đạt / Chưa đạt, thanh tỉ lệ và 4 số liệu (tỉ lệ, câu đúng, câu chưa đúng, thời gian làm), dãy số câu để nhảy tới và thẻ xem lại có viền trái màu đúng / sai. **Video và bảng quản trị** (`src/styles-pages.css`): danh sách video là bảng (mục 3.5), không còn banner và thẻ video; thanh lọc là `filter-bar` ở quản trị, `sp-vfilter` ở trang học viên. Bảng `DataTable` / `.table-card`: bỏ sọc, hàng thoáng hơn, rê chuột nền tím nhạt, cột sắp xếp được có icon (`bi-arrow-down-up`, cột đang sắp xếp tô xanh), nhãn trạng thái dạng viên nền nhạt (thay nền đậm), nút thao tác bo góc nền trắng; `SearchBox` có icon kính lúp; phân trang (`Pager`, trang video) hiện tối đa 5 số trang quanh trang hiện tại (`pageWindow`), trang đang chọn nền navy; `Empty` có icon hộp thư trên nền tím nhạt. **Hiệu ứng chung** (`src/styles-effects.css`, áp cho mọi trang): hàng lọc (Row chứa `SearchBox`) và thẻ `.filter-bar` có nền pastel + viền gradient xanh → tím → vàng; ô nhập rê chuột viền tím nhạt, đang gõ viền tím chàm có quầng sáng. **Bảng theo phong cách "Data Table v3"**: tiêu đề cột chữ in hoa nhỏ màu xám tím trên nền `#f4f2ff`; hàng nền trắng chỉ kẻ ngang mảnh; rê chuột nền tím rất nhạt (đổi `--bs-table-bg-state`, không dùng bóng đổ — Bootstrap vẽ nền ô bằng `box-shadow` nên hiệu ứng bóng / chuyển tiếp bóng làm lóe mảng tím ở ô đầu); hàng có ô tích được chọn nền tím nhạt cả hàng (`:has(:checked)`); ô tích vuông bo góc màu tím chàm; mã / tên dạng liên kết màu tím chàm; nhãn trạng thái có chấm màu trước chữ; các hàng hiện mờ dần khi bảng tải / đổi trang / đổi lọc. **Màn hẹp (< 768px)**: `DataTable` (class `table-stack`) đổi mỗi hàng thành một thẻ, mỗi ô ghi tên cột bên trái (`data-label` = tiêu đề cột dạng chữ), ô trống bị ẩn, ô tích / nút thao tác không có nhãn; không còn cuộn ngang. Màn rộng: khung `.table-card` cuộn ngang bên trong khi bảng rộng hơn khung (không được để `overflow: hidden` — cột cuối bị cắt và cả trang tràn ngang); khung là container (`container-type: inline-size`) nên cột phụ `d-xxl-table-cell` / `d-xl-table-cell` ẩn khi **khung bảng** hẹp hơn 1360 / 1000px; khung phải có `position: relative` (chữ ẩn `.visually-hidden` và KaTeX MathML trong ô là `position: absolute`, thiếu khung chứa định vị thì thoát khỏi vùng cuộn và làm trang tràn ngang) (cửa sổ 1400px trừ menu trái 260px chỉ còn ~1140px cho bảng). Nút chính có vệt sáng lướt qua (trừ nút xổ menu); trang Điểm danh: thẻ thống kê nổi khi rê chuột / khi đang lọc, nút lọc đang chọn nền tím chàm, nhóm nút trạng thái bo viên. Khi bật giảm chuyển động: không có vệt sáng.

## 5b. Khung giao diện (D-76)

- **CSS theo khu vực:** `AdminLayout`, `StudentLayout`, `PlayerLayout` gọi `usePortal()` để đặt `<body data-portal="admin|student">`; `styles-shell.css` (nạp sau cùng) chỉ áp trong khu vực đó, kể cả hộp thoại. Trang đăng nhập không đặt nên giữ giao diện riêng. `PlayerLayout` chọn khu vực theo đường dẫn (`/admin/…` là `admin`, còn lại là `student`). `/profile` và `/change-password` dùng `StudentLayout` cho mọi vai trò, nên quản trị cũng thấy màu nút của cổng học viên ở hai trang này.
- **Quản trị:** từ 1200px menu trái đứng cố định; nhỏ hơn là ngăn trượt rộng 280px mở bằng nút trên thanh đầu (`useDrawer`): đóng khi bấm nền, nhấn Esc, chọn mục; phần còn lại của trang `inert` khi ngăn đang mở. Thẻ, hộp thoại bo 10px; nút, ô nhập 7px. Ô bo tròn (`rounded-pill`) giữ nguyên.
- **Cổng học viên:** thanh đầu `#0f1e3d` cao 88px dính trên, nội dung rộng tối đa 1880px, chữ Be Vietnam Pro; nội dung câu hỏi (`.md-content`) vẫn Arial. Từ 760px trở xuống bốn mục là thanh cố định ở đáy; trang làm bài và xem bài giảng (`PlayerLayout`) không có thanh này.
- **Khung báo cáo dùng chung** (`components/report/`): `ReportFrame` có đầu trang, tùy chọn, chọn đoạn dòng (`useRowRange`, `RowMarkButton`), xem trước, Tải ảnh PNG, Chụp ảnh gửi Zalo. Prop `tone`: `navy` (mặc định) hoặc `green` (thanh đầu xanh lá nhạt, nút chụp xanh lá; dùng cho báo cáo điểm danh, D-83). Màn dùng khung tự vẽ bảng và cung cấp hàm vẽ canvas. Trình duyệt không cho chép ảnh thì báo và tải về máy (`useImageCapture`).
- **Báo cáo nhận xét tháng** (`features/attendance/MonthlyCommentReport.tsx`): tông `navy` cho quản trị, `teal` cho học viên. Trên màn hình, bản navy dùng Arial (tiêu đề vẫn là phông tiêu đề chung), bản teal dùng Be Vietnam Pro; ảnh PNG vẽ bằng Be Vietnam Pro. Truyền trung bình do server tính nếu có, để khớp thẻ Điểm tháng.
- **Trang làm bài:** `.player-grid` / `.player-side` (`styles-exam.css`) chia cột theo bề rộng khung chứa, nên trong khung cạnh video và trên điện thoại danh sách câu tự lên trên câu hỏi.
- **Màu nút theo khu vực (D-83):** `styles-shell.css` đặt màu nút cho `body[data-portal="student"]` qua các biến `--sp-btn`, `--sp-btn-hover`, `--sp-outline-text`, `--sp-outline-border`, `--sp-outline-bg`, `--sp-outline-hover-bg`, `--sp-outline-hover-text`. Khu vực cần màu khác thì gán lại biến trên khung chứa, không viết thêm quy tắc `!important`: màn làm bài gán ở `.player-body` và `.player-modal` (`styles-exam.css`), nút "Chọn ảnh từ máy" ở `.answer-upload-actions` (`answerImages.css`). Hộp thoại mới của màn làm bài phải có class `player-modal`, vì hộp thoại gắn thẳng vào body. Nút xanh lá chữ trắng dùng `btn-success btn-strong`.

## 6. Accessibility

- Điều hướng được hoàn toàn bằng bàn phím, focus hiển thị rõ.
- Nhóm lựa chọn dùng `fieldset` / `legend`; option là `input type="radio"` hoặc `checkbox` thật.
- Danh sách câu là các `button` có `aria-label`, ví dụ "Câu 4, chưa trả lời, đã đánh dấu xem lại". Không dùng màu làm tín hiệu duy nhất.
- Lỗi form gắn qua `aria-describedby`; toast và cảnh báo thời gian dùng `role="status"`.
- Độ tương phản tối thiểu WCAG AA.

## 7. i18n

- `react-i18next`; ngôn ngữ mặc định `vi` (hiện chỉ có `i18n/vi.json`; thêm `en.json` khi cần).
- Mọi chuỗi hiển thị nằm trong `i18n/*.json`. Enum từ API được map sang nhãn qua i18n; không hiển thị giá trị thô `SINGLE_CHOICE`.

## 8. Quyết định / Giả định

- **(D-27) Bảng ảnh truyền qua context `MediaUrls`** thay vì sửa chuỗi Markdown ở server: nội dung giữ nguyên `media:<id>` nên trình soạn câu hỏi sửa và lưu lại được mà không dính URL đã ký.
- **Trang xem lại bài của học viên render nội dung lựa chọn bằng `MarkdownView inline`** (trước đây là chữ thuần), để ảnh và định dạng giống lúc làm bài.

- **Backup dùng `sessionStorage`** thay cho `localStorage` như spec gốc §112, để tránh lộ bài trên máy dùng chung. Đánh đổi: đóng hẳn tab thì mất backup, nhưng dữ liệu đã lưu lên server vẫn còn.
- **Bỏ `remainingSeconds` khỏi state** (spec gốc §71), vì đây là giá trị suy ra được.
- **Thêm `serverTime`, `clockOffsetMs`, hàng đợi lưu đơn luồng, `clientSeq`** để xử lý tình trạng request đến sai thứ tự và mở nhiều tab.
- **"Đánh dấu xem lại" được lưu lên server**, vì spec gốc chỉ giữ trong state nên bị mất khi F5.
- **Debounce 500 ms**, nằm trong khoảng 300–700 ms của spec gốc.
- **Route kết quả đổi thành số nhiều** (`/student/results/:attemptId`) và bổ sung các route còn thiếu: `/admin/categories`, `/admin/groups`, `/admin/roles`, `/admin/audit-logs`, `/admin/attempts/:id`, `/profile`, `/change-password`.

**Bổ sung khi triển khai (M7):**

- **Code splitting theo route** bằng `React.lazy`: màn hình quản trị, player và `react-markdown` không nằm trong bundle đăng nhập. Học viên chỉ tải phần của học viên.
- **Tải ngầm trang sau khi đăng nhập** (`app/pageLoaders.ts`, `prefetchPages`): vào khu quản trị / học viên thì lần lượt tải sẵn chunk các trang của khu đó khi trình duyệt rảnh (học viên: phòng thi trước), để chuyển trang không phải chờ tải qua mạng (mỗi request qua Cloudflare + tunnel tốn 100–300 ms). Bỏ qua khi bật tiết kiệm dữ liệu / mạng 2G; lỗi tải ngầm bỏ qua, trang vẫn tải khi mở.
- **Nội dung lựa chọn đáp án render inline** (`MarkdownView inline`). Chế độ này chỉ giữ `strong`, `em`, `del`, `code`, `a`, `br`; đoạn văn thành `span`; khối code bị gỡ thành `code` inline. Lý do: `<label>` không được chứa `div` / `p` / `pre`. Nội dung lựa chọn cần khối code thì đưa lên đề bài.
- **Cột "Nội dung" trong bảng** hiển thị bản rút gọn một dòng (`markdownExcerpt`). Màn soạn đề để văn bản thuần, không render Markdown. Danh sách câu hỏi đưa bản rút gọn qua `MarkdownView inline`. Thống kê câu hỏi vẽ công thức `$…$` bằng `MarkdownView inline` (`mathExcerpt` trong `ResultPages.tsx`); API chỉ trả 200 ký tự đầu, nên công thức bị cắt dở ở cuối thì bỏ và thay bằng dấu "…".
- **Điều hướng sau đăng nhập:**
  - Chủ động đăng xuất (kể cả đăng xuất từ tab khác) → đăng nhập lại luôn về trang chủ theo vai trò.
  - Phiên hết hạn → chỉ quay lại trang đang xem nếu **cùng người dùng** đăng nhập lại (`resolveLoginRedirect`). Tránh việc người dùng sau trên máy dùng chung bị đưa vào trang của người trước.
  - Deep link lúc chưa đăng nhập vẫn được giữ.
- **Backup bài làm trong `sessionStorage`:** chỉ xóa khi chủ động đăng xuất. Phiên hết hạn giữa giờ thi thì giữ lại, để đăng nhập lại không mất câu trả lời chưa lưu. Backup gắn với `attemptId`, và server luôn kiểm tra chủ sở hữu lượt thi.
- **Giờ hiển thị và ô nhập giờ luôn theo giờ Việt Nam** (`Asia/Ho_Chi_Minh`), không theo múi giờ máy. Ô `datetime-local` được hiểu là giờ Việt Nam rồi đổi sang UTC trước khi gửi.
- **Thông báo lỗi lấy theo `code`** trong `i18n/vi.json` (`errors.<CODE>`). Không có bản dịch thì dùng `message` của server.
- **Dev server:** Vite proxy `/api` và `/health` sang `http://localhost:5136`. Cookie refresh vì thế là same-origin, giống môi trường production sau Nginx.
