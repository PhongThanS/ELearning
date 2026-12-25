# 08 — Kiểm thử

## 1. Chiến lược

| Tầng | Công cụ | Phạm vi |
|---|---|---|
| Unit (backend) | xUnit, AwesomeAssertions, NSubstitute, `FakeTimeProvider` | Domain, grader, chuẩn hóa, parse số, validator, chuyển trạng thái, chính sách hiển thị |
| Integration | xUnit, PostgreSQL thật (Testcontainers hoặc server có sẵn), EF Core migration thật | Schema, transaction, khóa dòng, unique index có điều kiện, job tự nộp, chấm lại |
| API | `WebApplicationFactory` + Testcontainers | Hợp đồng HTTP, status, mã lỗi, phân quyền, DTO không lộ đáp án |
| Frontend | Vitest, React Testing Library, MSW | Form, route guard, editor câu hỏi, exam player, autosave, timer |
| E2E | Playwright | Luồng đầy đủ của admin và học viên |
| Load | k6 (`load-tests/`) | Chỉ tiêu phi chức năng ở `01-tong-quan.md` mục 6 |

**Quy tắc:**
- Test integration và API chạy trên **PostgreSQL thật**, **không** dùng EF InMemory hay SQLite. Partial index, `SELECT … FOR UPDATE`, `ILIKE`, mã lỗi trùng khóa và cột `RowVersion` chỉ hoạt động đúng trên PostgreSQL.
- Mọi test phụ thuộc thời gian đều dùng `FakeTimeProvider`. Cấm `DateTime.UtcNow` trong code nghiệp vụ.
- Mỗi bug được sửa phải kèm một test tái hiện bug đó.

## 2. Unit test — chấm điểm (bắt buộc)

| Loại | Các ca |
|---|---|
| SINGLE_CHOICE | Đúng; sai; không trả lời; chọn 2 option (dữ liệu hỏng → sai); câu bị hủy → điểm tối đa |
| MULTIPLE_CHOICE | Đúng tập; thiếu 1; thừa 1; khác thứ tự; chọn rỗng; chọn tất cả khi đáp án là tập con |
| TRUE_FALSE | Chọn TRUE khi đáp án TRUE; chọn FALSE khi đáp án TRUE; không trả lời |
| FILL_IN TEXT | Khớp chính xác; khác hoa thường; khoảng trắng thừa / tab / NBSP; **NFC khớp NFD**; khớp đáp án chấp nhận thứ 2; sai; rỗng; `CaseSensitive = true` mà khác hoa thường → sai; `IgnoreAccent = true`: "Hà Nội" khớp "ha noi", **"Đà Nẵng" khớp "da nang"** |
| FILL_IN NUMBER | Khớp chính xác; trong sai số; đúng biên sai số; ngoài sai số; `"3,5"` = `3.5`; `"-0,25"`; số âm |
| Parse số | `"3,5"` → 3.5 (**không phải 35**); `"1,000.5"` → lỗi; `"1e3"` → lỗi; `" 42 "` → 42; `"+7"` → 7; `"abc"` → lỗi; `""` → chưa trả lời |
| ESSAY | `NONE`: 0 trên 0, kể cả khi hủy câu; `MANUAL`: có chữ hoặc ảnh thì chờ chấm, bỏ trống thì 0 điểm, hủy câu thì trọn điểm (`02-nghiep-vu.md` mục 2.3) |
| Tổng kết | Tổng điểm; phần trăm làm tròn `AwayFromZero`; `Passed` đúng tại biên (= ngưỡng thì đạt); `PassPercentage` null → `Passed` null; câu bị hủy được tính vào `CorrectCount` |

## 3. Unit test — nghiệp vụ

- **Publish:** kiểm tra từng lỗi ở `02-nghiep-vu.md` mục 4.5; trả về đủ danh sách lỗi; `AFTER_SUBMIT` + `MaxAttempts > 1` → lỗi; nhiều câu thiếu điểm → một lỗi `SCORE_MISSING` (D-82).
- **Chuyển trạng thái:** mọi chuyển trạng thái hợp lệ và không hợp lệ của Exam, ExamVersion, Attempt.
- **Tính `ExpiredAt`:** không có `EndAt`; `EndAt` cắt ngắn thời gian; gia hạn vượt `EndAt`.
- **Ân hạn:** lưu đáp án tại `ExpiredAt + 29s` → chấp nhận; tại `+31s` → `ATTEMPT_EXPIRED`.
- **Khả dụng:** trước `StartAt`, sau `EndAt`, `CLOSED`, hết lượt, `ExtraAttempts`, lượt `CANCELLED` không được tính, `ASSIGNED` mà không được gán.
- **Chính sách hiển thị:** từng tổ hợp `ScoreVisibility` × `ReviewPolicy` × thời điểm.
- **Điểm chính thức:** `HIGHEST` và `LATEST`; hai lượt bằng điểm; lượt `CANCELLED` bị loại.
- **Validator câu hỏi:** mọi quy tắc ở `02-nghiep-vu.md` mục 1.1.

## 4. Integration / API test (bắt buộc)

**Luồng chính:**
1. Đăng ký, đăng nhập, refresh (xoay vòng), logout.
2. Tạo câu hỏi đủ các loại (4 loại chấm tự động và tự luận).
3. Tạo đề, thêm câu, publish.
4. Học viên start, lưu đáp án, submit, xem kết quả.

**Bảo mật và phân quyền:**
- Học viên gọi API admin → 403.
- Học viên xem lượt thi của người khác → 404.
- Học viên xem đề `ASSIGNED` không được gán → 404.
- **JSON** của `GET /student/attempts/{id}` và `POST /start` **không chứa** `isCorrect`, `acceptedAnswers`, `correctAnswerNumber`, `numericTolerance`, `explanation`, `theoryBasis` (duyệt đệ quy mọi khóa).
- Kết quả với `ReviewPolicy = NEVER` → không có `questions`.
- Dùng lại refresh token đã xoay vòng → 401, cả family bị thu hồi.
- Đăng nhập sai 5 lần → `ACCOUNT_LOCKED`.
- Vô hiệu hóa user → request tiếp theo (sau khi xóa cache) trả 401.
- Vượt rate limit login → 429.
- **IP và giao thức sau proxy (D-103):** API chỉ tin Nginx (`ReverseProxyTests`: IP lưu trong phiên, cờ `Secure` của cookie). Nginx chỉ tin `TUNNEL_IP`: `bash deploy/nginx/test/run.sh` chạy Nginx thật với cấu hình trong repo, gồm ca giả header, ca 1000 khách qua tunnel không bị tính chung giới hạn, và ca viết sai `TUNNEL_IP` (cảnh báo, trang vẫn chạy; script cập nhật dừng sớm).

**Tính toàn vẹn:**
- Lượt thi đã nộp không nhận thêm câu trả lời → 409 `ATTEMPT_NOT_IN_PROGRESS`.
- Lượt thi hết giờ không nhận câu trả lời, và được tự nộp.
- Hết lượt → `MAX_ATTEMPTS_EXCEEDED`.
- **Gọi `start` song song** 10 request → chỉ tạo đúng 1 lượt; mọi response trả cùng `attemptId`.
- **Gọi `submit` song song** 10 request → đúng 1 `ExamResults`; mọi response giống nhau.
- **Lưu đáp án và submit chạy đồng thời** → câu trả lời hoặc có trong kết quả, hoặc bị từ chối; không có trạng thái lửng.
- **Lưu đáp án sai thứ tự:** gửi `clientSeq = 20` rồi `clientSeq = 19` → giữ bản 20.
- Sửa version đã publish → 409 `VERSION_IMMUTABLE`.
- Publish V2 khi đang có lượt thi trên V1 → lượt V1 nộp bình thường và được chấm theo V1.
- **Sửa câu hỏi trong ngân hàng sau khi thi** → kết quả cũ không đổi, xem lại bài vẫn hiện nội dung cũ.
- Hai admin cùng sửa một đề → người sau nhận 409 `CONCURRENCY_CONFLICT`.
- **Job tự nộp:** tạo lượt thi, tua `FakeTimeProvider` quá `ExpiredAt + grace`, chạy một vòng worker → `AUTO_SUBMITTED`, có kết quả. Chạy 2 worker song song → không chấm trùng.
- **Chấm lại:** sửa đáp án → điểm đổi, `ExamResultHistory` có bản ghi, `GradingRevision = 2`, câu trả lời của học viên không đổi. Hủy câu → mọi người được điểm tối đa câu đó.
- **Đóng đề** với `forceSubmitInProgress = true` → mọi lượt đang làm được nộp.
- **Chấm tay tự luận (D-80):** `NONE` và `MANUAL` cho tổng điểm khác nhau; chờ chấm thì API học viên không có điểm; chấm xong có điểm; sửa đáp án câu khác giữ nguyên điểm chấm tay.
- **Quyền chấm tự luận (D-90, D-92):** người có `Attempt.Grade` mà không chủ nhiệm lớp nào vẫn thấy, chấm và gửi lại email được bài của lớp khác, em chưa có lớp và lớp đã ngừng; mọi người có quyền nhận cùng số liệu; thư chỉ tới chủ nhiệm; Điểm danh và Zalo của lớp khác vẫn 404. Số học sinh nộp = chưa chấm + đã chấm, số đỏ bằng ô Chưa chấm; nộp nhiều lượt tính một bài; bỏ trống, lượt hủy, câu hủy, phiên bản `NONE` không tính. Thiếu `Attempt.Grade` → 403, kể cả chủ nhiệm.
- **Số đỏ trên menu (D-92)** (frontend, `pendingBadge.test.tsx`): menu đang có số cũ mà có bài mới thì mở trang Chấm tự luận là số khớp ô "Chưa chấm", không cần F5; quay lại tab thì hỏi ngay; lỗi một lần rồi hiện lại; không có quyền thì không gọi API.
- **Đề luyện chấm tự luận (D-93):** tạo mới là `MANUAL`; sửa, đổi loại đề, tạo phiên bản, nhân bản không đổi chế độ; bài vào hàng chờ; JSON của học viên khi đang làm và khi chờ chấm không có trường đáp án; đề luyện cá nhân vẫn `NONE`; không sinh email.
- **Chuyển đổi đề luyện cũ (D-94)** (test migration trên PostgreSQL): kết quả bằng SQL trùng với `GradingEngine` + `AttemptScore.Calculate`; dữ liệu ngoài phạm vi không đổi dòng nào; quay lại khớp từng dòng, kể cả sau khi đã chấm vài bài, có lượt nộp mới hoặc sửa đáp án; chuyển lại thì giữ điểm đã chấm; xóa đề và dọn tài khoản vẫn chạy.
- **Chữa bài bên ngoài (D-95):** gói đúng số bài, không có thông tin học sinh; file điểm sai thì báo đúng dòng, xem trước không ghi gì; ghi kèm ảnh cho cùng tổng điểm với chấm tay; hai người xác nhận cùng lúc thì chỉ một người thắng, còn lại 409; lỗi thì không để lại điểm hay file; thay ảnh giữ dòng và file cũ; JSON của học viên không có `gradedImages` khi đang làm, còn câu chờ chấm hoặc không được xem lại; xóa đề và dọn tài khoản xóa cả ảnh đã bị thay.
- **Địa chỉ đề theo tên (D-91):** bảng đổi tên ở `02` mục 4.9 (unit); trùng tên thêm `-2`, `-3`, kể cả hai request phát hành cùng lúc; sửa tên, đóng, mở lại, phát hành phiên bản mới không đổi slug; đề không được giao, đề nháp và slug lạ cùng trả 404 `EXAM_NOT_FOUND`; link mã dài vẫn mở và làm được; JSON của `by-slug` không có trường đáp án; chạy seed lần hai không đổi slug nào.
- **Ảnh bài làm (D-80):** hai request song song không vượt 10 ảnh; sau khi nộp không đổi được; người khác → 404; URL sai chữ ký / hết hạn → 404; dọn tài khoản (D-41) xóa cả file.
- **Email bài nộp (D-80):** chạy với máy chủ SMTP giả trong tiến trình test (`FakeSmtpServer`), không bao giờ gửi ra ngoài. Không gửi trùng; người không có `Attempt.View` nhận thư giống nhau ở hai đề chỉ khác đáp án đúng; log không có bí mật.
- **Bảng học sinh × câu (D-76)** (`ResultMatrixTests`, `ResultMatrixScaleTests`): dùng lượt chính thức; dòng tổng tính trên mọi trang; đề xáo câu vẫn theo cột gốc; câu không bốc trúng để trống; đúng quyền.
- **Danh sách đề và lịch sử của học viên (D-76)** (`StudentExamListTests`): người giao và ngày giao chỉ lấy từ dòng gán áp dụng cho chính học viên, dòng mới nhất thắng dù gán trực tiếp hay qua lớp (D-86); lọc `kind`; phân trang không sót đề; lọc tháng theo giờ Việt Nam.
- **Excel kế toán (D-76)** (`AccountingTests`): mỗi tab một sheet, tổng khớp màn hình.
- **Phụ huynh ở popup học phí (D-97)** (`AccountingTests`, `accounting.test.tsx`): dùng chung dữ liệu với trang Người dùng, không đụng SĐT học sinh; hai ô lưu liền nhau không ghi đè nhau; gõ thêm vào ô khi lần lưu trước chưa xong thì không mất chữ; chưa mở khóa hoặc là học viên → 403; danh sách tháng không có hai trường này; audit không có SĐT đầy đủ.
- **Ghép nhận xét (D-77)** (unit, `AttendanceCommentsTests`): buổi đúng ngày mốc tính là buổi mới; nhận xét riêng đứng trước nhận xét nhóm.
- **Giờ đóng và quyền xem lại theo lớp / học viên (D-78)** (`AssignmentSettingsTests`, `AssignmentScheduleTests`): dòng gán trực tiếp có đặt riêng thì thắng dòng lớp; học viên nhiều lớp thì **giờ đóng** theo lớp muộn nhất, còn **quyền xem lại** chỉ cần một lớp mở; với `AFTER_EXAM_END`, đáp án chỉ mở khi mọi lớp đã đóng và không còn lượt đang làm; lượt đang làm giữ hạn cũ; hai admin sửa cùng lúc không ghi đè nhau.
- **Sửa chữ của đề đang phát hành (D-79)** (`ContentRevisionTests`, `ContentEditSafetyTests`): tạo đúng một bản nháp, phiên bản cũ và câu trong ngân hàng không đổi; phiên bản có xáo câu hoặc bốc ngẫu nhiên thì bị từ chối. Sửa đáp án song song: `AnswerKeyConcurrencyTests`.
- **Ngân hàng nhỏ (D-81)** (`QuestionSetPoolTests`): file 200 câu, mỗi học viên 10 câu ngẫu nhiên; chỉ lấy câu của file, kể cả sau khi làm mới; tự luận chỉ được bốc khi quy tắc ghi rõ loại; bốc quá số câu có thì bị từ chối; học viên không xem được danh sách.
- **Thang điểm theo đề (D-82)** (`ExamScoringTests`, `QuestionScorelessBankTests`): 50 câu × 0,2 = 10; thiếu điểm chặn publish; lưu điểm tất cả hoặc không câu nào; hai lần sửa song song không trộn vào nhau; ngân hàng câu hỏi bỏ qua điểm gửi lên và không trả điểm. Migration của D-81, D-82: `QuestionSetsAndExamScoresMigrationTests`.
- **DateTime:** mọi thời gian trong JSON đều kết thúc bằng `Z` (test duyệt response).
- **Migration:** áp dụng từ DB rỗng thành công; script idempotent chạy được hai lần.

## 5. Frontend test

- Form đăng nhập: validation, lỗi `INVALID_CREDENTIALS`, `ACCOUNT_LOCKED`.
- Route guard: chưa đăng nhập → `/login`; thiếu permission → trang 403; `mustChangePassword` → `/change-password`.
- `QuestionEditor`: đổi loại câu; quy tắc số option đúng; đáp án chấp nhận; câu điền số.
- Exam builder: thêm / xóa / sắp xếp câu; hiển thị lỗi publish.
- **Exam player:**
  - Chuyển câu; đánh dấu xem lại.
  - Autosave có debounce; hàng đợi chỉ gửi một request tại một thời điểm.
  - Mất mạng → "Chưa lưu" → có mạng → gửi lại.
  - Khôi phục từ `sessionStorage` khi backup có `clientSeq` lớn hơn.
  - Đồng hồ chạy, chọn đáp án, tự lưu, đánh dấu xem lại: số lần dựng Markdown bằng 0; chuyển câu thì dựng đúng một lần (CS-304, `playerRendering.test.tsx`).
- **Ảnh bài làm:** chỉ có ảnh vẫn là đã trả lời; đang tải thì chưa nộp được; lỗi thì thử lại hoặc nộp không kèm ảnh.
- **Timer:** tính từ `clockOffsetMs` (giả lập đồng hồ máy lệch 10 phút vẫn hiển thị đúng); hết giờ thì gọi submit.
- Hộp thoại nộp bài ghi số câu chưa trả lời, đang đánh dấu và chưa lưu.
- **Lưu lỗi và nộp bài (D-98)** (`saveAndSubmit.test.tsx`, đồng hồ giả lập và server giả ở `src/test/fakeServer.ts`): lịch thử lại trong 10 phút; câu bị từ chối không chặn câu khác; không có hai request lưu cùng chạy; còn câu chưa lưu thì không nộp; hết giờ thì nộp chậm nhất 25 giây sau hạn, kể cả khi đồng hồ máy lệch 10 phút; chỉ kết thúc một lần.
- **Phiên đăng nhập khi máy chủ lỗi** (`session.test.ts`, `sessionRestore.test.tsx`): mất mạng, 5xx, 429 không đăng xuất; 401 / 403 thì đăng xuất.
- Trang kết quả: điểm bị ẩn; xem lại bài.
- **Tab Sửa nội dung (D-79)** (`editContent.test.tsx`): sửa đáp án hỏi lý do một lần; sửa chữ tạo bản nháp; lỗi giữa chừng không gửi lại câu đã lưu; rời trang khi chưa lưu thì hỏi lại.
- **Cân đối điểm (D-82)** (`scoreBalance.test.ts`, `scoreBalanceCard.test.tsx`): 10 điểm chia 30 câu ra đúng tổng 10; chỉ lưu khi bấm Áp dụng.
- **Nhập file `.md` (D-81)** (`importDraw.test.ts`, `markdownImportPage.test.tsx`): ba lựa chọn khi nhập; bốc quá số câu hoặc thiếu điểm thì khóa nút; không có quyền tạo đề thì chỉ nhập vào kho.
- **Cổng học viên (D-75, D-76, D-83)** (`studentPages.test.tsx`, `studentBadges.test.tsx`): Các đề được giao, lịch sử hai khung, Điểm tháng, màu nhãn.
- **Tự lưu điểm tự luận (D-96)** (`gradeAutosave.test.tsx`, `resultPages.test.tsx`): đếm số request của một câu (một lần lưu điểm, một lần lưu nhận xét, không tải lại danh sách); chưa có điểm hoặc điểm sai thì không gửi; không gửi chồng; lỗi mạng không tự gửi lại; 409 không ghi đè; rời trang không mất nội dung; thẻ đứng yên khi lọc "Chờ chấm". Phía API (`ManualEssayGradingTests`): trùng thì không ghi audit, giờ chấm trả về dùng được cho lần sau, 4 request cùng lúc chỉ một thành công.
- **Tự lưu chấm công** (`autosaveError.test.tsx`): sửa lại ô khi đang lưu; lưu lỗi thì giữ số vừa gõ và thử lại được; rời trang vẫn gửi số cuối.

## 6. E2E (Playwright)

**Học viên:**
```text
Đăng nhập → thấy đề được gán → Bắt đầu → trả lời vài câu (đủ 4 loại)
→ tải lại trang → câu trả lời còn nguyên → mất mạng giả lập → trả lời → có mạng → đã lưu
→ Nộp bài → thấy kết quả theo chính sách
```

**Admin:**
```text
Đăng nhập → tạo danh mục → tạo 4 loại câu hỏi → tạo đề → thêm câu → cấu hình
→ gán nhóm → xem trước → publish → (học viên thi) → xem kết quả → export Excel
→ sửa đáp án một câu → điểm học viên được cập nhật
```

**Hết giờ:** đề 1 phút, bắt đầu và không làm gì → lượt thi tự nộp, trang kết quả hiển thị.

## 7. Load test (k6)

| Kịch bản | Mô tả | Ngưỡng đạt |
|---|---|---|
| `exam-start-burst` | 500 VU đăng nhập rồi `start` trong vòng 60 giây | p95 start < 1s; không lỗi 5xx; mỗi VU đúng 1 lượt thi |
| `exam-steady` | 500 VU, mỗi VU lưu đáp án mỗi 5–15 giây trong 30 phút | p95 lưu đáp án < 300 ms; lỗi < 0.1% |
| `exam-submit-wave` | 500 VU nộp bài trong 2 phút | p95 submit < 2s |
| `expiry-sweep` | 500 lượt hết giờ cùng lúc | Job xử lý hết trong < 5 phút |

- Chạy trên môi trường staging có cấu hình giống production, trước mỗi release lớn và trước kỳ thi quy mô lớn đầu tiên.
- Ghi kết quả vào `docs/` hoặc artifact CI.
- Kịch bản nằm ở `load-tests/` (cách chạy, biến môi trường: `load-tests/README.md`); chạy bằng `load-tests/run.sh <kịch bản|all>`, tóm tắt lưu ở `load-tests/results/`.
- Ngoài ngưỡng độ trễ, mọi kịch bản còn có ngưỡng về tính đúng: không có 5xx, không có lượt thi sai (start lần hai trả lượt khác, lưu đáp án không được áp dụng, nộp lại ra kết quả khác, thiếu / thừa lượt), mọi `check` đạt.
- CI (`docker.yml`) chạy cả 4 kịch bản ở chế độ `SMOKE=1` (10 VU, thời gian ngắn, bỏ ngưỡng độ trễ) trên stack Docker Compose, để kịch bản luôn khớp với API.

## 7a. Gửi tin Zalo (D-45)

- **Unit** (`ZaloDomainTests`): chuẩn hóa số điện thoại (`0912…`, `+84…`, số bàn, sai định dạng); soạn tham số mẫu (ánh xạ tên tham số, trường trống → "-", cắt độ dài, gọn khoảng trắng, dấu phẩy thập phân); chuyển trạng thái tin (`PENDING → SENDING → SENT | FAILED`, gửi lại, hủy).
- **API** (`ZaloBroadcastTests`, cần PostgreSQL; `FakeZaloSender` thay `IZaloSender`, test tự gọi `IZaloDispatchService` thay cho job nền): quyền `Zalo.Send` của TEACHER và học viên bị 403; giáo viên chỉ thấy lớp mình (404); báo cáo buổi học tạo đúng một tin cho mỗi học sinh đủ điều kiện và đúng dữ liệu điền mẫu; lý do bỏ qua; gửi lại cùng buổi → 409 `ZALO_ALREADY_SENT`, `force` thì được; tin lỗi không tự gửi lại, "gửi lại" gửi đúng một lần; thông báo chung chỉ một tin cho số dùng chung; hủy tin chờ; thông báo rỗng → 400, lớp không SĐT → 422.
- **Chưa có:** test gọi ZNS thật (cần OA, mẫu đã duyệt, tính phí) — `ZnsZaloSender` và `ZaloTokenProvider` chỉ kiểm bằng thử tay ở chế độ `Mode = development` (`09` mục 7b); test D-41 / ẩn danh hóa với dữ liệu Zalo.

## 8. Quyết định / Giả định

- **(M1, D-35) Nguồn PostgreSQL cho test** (`tests/ELearning.TestSupport/SqlServerTestDatabase.cs` — tên class còn giữ từ bản SQL Server, bên trong đã là PostgreSQL):
  - Nếu có biến môi trường `ELEARNING_TEST_POSTGRES` (connection string tới một PostgreSQL server, ví dụ `Host=localhost;Port=5432;Username=postgres;Password=…`): tạo database tạm `elearning_test_<guid>` trên server đó, áp migration, xóa (`DROP DATABASE … WITH (FORCE)`) khi xong.
  - Nếu không có: khởi động `postgres:17-alpine` bằng Testcontainers (cần Docker, như trên CI).
  - Biến cũ `ELEARNING_TEST_SQL` không còn được đọc.

- **Bắt buộc database thật cho integration test.** Spec gốc cho phép "database kiểm thử" chung chung; chốt chạy trên đúng hệ quản trị của production vì các cơ chế quan trọng (khóa dòng, partial index) không có ở InMemory / SQLite.
- **E2E (Playwright)** có 3 kịch bản ở `frontend/elearning-web/e2e/` (`admin-exam`, `student-exam`, `timeout`), chạy bằng `npm run e2e`. Script `e2e/scripts/start-api.mjs` build API, tạo lại database `ELearningE2E` rồi chạy API ở cổng 5236. **Phải đặt `E2E_SQL`** là connection string PostgreSQL (không kèm `Database`): giá trị mặc định trong script vẫn là chuỗi SQL Server và không chạy được. E2E chưa nằm trong CI.
- **Thêm load test k6** (spec gốc không có) cùng các ca kiểm thử tương tranh (start / submit / lưu đáp án song song).
- **(M9) Dữ liệu load test tạo qua API admin**, không ghi thẳng vào database: nhóm `LOADTEST` với học viên `lt.hv.0001…` (dùng lại giữa các lần chạy) và một đề mới mỗi lần chạy (1 lượt, gán cho nhóm). Nhờ vậy kịch bản cũng kiểm tra luôn API admin và không phụ thuộc schema.
- **(M9) `expiry-sweep` dùng `EndAt`** để mọi lượt có cùng `ExpiredAt` (D-05), và đo `max(SubmittedAt) − EndAt` theo giờ server, gồm cả ân hạn 30 giây và chu kỳ quét 60 giây.
- **(M9) `exam-start-burst` mặc định start tuần tự hai lần** (như F5); start song song trong cùng một người (`DOUBLE_START=1`) là tùy chọn vì đã có integration test cho tranh chấp này.
- **(M9) Không chạy load test trên production** vì kịch bản tạo học viên, câu hỏi và đề. Trên staging, các đề `LT-…` và học viên `lt.hv.…` có thể tắt sau khi chạy (không xóa cứng, D-16).
- **Thêm ca kiểm thử cho NFC, dấu thập phân kiểu Việt, `đ`, và hậu tố `Z`** của thời gian, là các lỗi dễ gặp ở `10-bay-ky-thuat.md`.
