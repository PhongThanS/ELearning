# 05 — API

## 1. Quy ước chung

- **Base path:** `/api`. Chưa đánh version trên URL. Khi phá vỡ tương thích thì thêm `/api/v2`.
- **JSON:** thuộc tính dạng `camelCase`. Enum dạng `UPPER_SNAKE_CASE` (`JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper)`).
- **Thời gian:** ISO 8601 UTC, **luôn có hậu tố `Z`**, ví dụ `"2026-09-26T03:00:00.000Z"`.
- **Số điểm:** `decimal`, trả về dạng JSON number với tối đa 2 chữ số thập phân.
- **URL dùng danh từ.** Endpoint hành động chỉ dùng cho chuyển trạng thái (`/publish`, `/close`, `/start`, `/submit`…).
- **Mọi endpoint phải định nghĩa:** method, route, yêu cầu xác thực, permission, request, response, lỗi validation, lỗi nghiệp vụ. OpenAPI được sinh từ backend.

## 2. Hợp đồng response (D-13)

**Mọi** response, kể cả lỗi validation mặc định của ASP.NET Core, đều dùng wrapper sau. Cấu hình `InvalidModelStateResponseFactory` và middleware xử lý exception để đảm bảo điều này.

```json
{ "success": true, "data": { }, "message": null, "errors": [], "traceId": "00-4bf9..." }
```

Lỗi validation (400):
```json
{
  "success": false, "data": null, "message": "Dữ liệu không hợp lệ.",
  "errors": [ { "field": "options", "code": "SINGLE_CHOICE_REQUIRES_ONE_CORRECT", "message": "Câu chọn một phải có đúng 1 đáp án đúng." } ],
  "traceId": "00-..."
}
```

Lỗi nghiệp vụ (422):
```json
{
  "success": false, "data": null, "message": "Lượt thi đã hết giờ.",
  "errors": [ { "field": null, "code": "ATTEMPT_EXPIRED", "message": "Lượt thi đã hết giờ." } ],
  "traceId": "00-..."
}
```

- `message` là tiếng Việt, **chỉ dùng để hiển thị**. Frontend quyết định hành vi dựa trên `errors[].code`.
- Lỗi validation có `message` chung nên frontend hiện `errors[0].message` (trừ `INVALID_VALUE`, có thể là tiếng Anh).
- Chuỗi có ký tự NUL (`\u0000`) → 400 `VALIDATION_FAILED`, vì PostgreSQL không lưu được.
- **204** không có body, chỉ dùng cho `logout`.

## 3. HTTP status

| Status | Khi nào |
|---|---|
| 200 | Thành công, kể cả khi `start` trả về lượt đang làm (`resumed: true`) và khi `submit` gọi lại (idempotent) |
| 201 | Tạo mới tài nguyên (kèm header `Location`) |
| 204 | Thành công, không có body |
| 400 | Request sai định dạng, hoặc vi phạm quy tắc của một trường (FluentValidation) |
| 401 | Chưa xác thực, hoặc token hết hạn / không hợp lệ |
| 403 | Đã xác thực nhưng thiếu permission |
| 404 | Không tồn tại, **hoặc tồn tại nhưng thuộc người khác / không có quyền xem** (không để lộ sự tồn tại) |
| 409 | Xung đột trạng thái hoặc dữ liệu: `RowVersion` cũ, trùng `Code`, trạng thái không cho phép thao tác |
| 422 | Vi phạm quy tắc nghiệp vụ (đề chưa mở, hết lượt, hết giờ, publish không hợp lệ…) |
| 429 | Vượt rate limit (kèm header `Retry-After`) |
| 500 | Lỗi không lường trước. Trả `INTERNAL_ERROR` và `traceId`, **không có stack trace** |

**Quy tắc phân biệt 400 và 422:** lỗi có thể xác định chỉ bằng cách nhìn request (thiếu trường, sai độ dài, số option đúng sai) → 400. Lỗi cần trạng thái hệ thống để xác định → 422.

## 4. Danh mục mã lỗi

| Code | HTTP | Ý nghĩa |
|---|---|---|
| `VALIDATION_FAILED` | 400 | Lỗi validation chung (chi tiết nằm trong `errors[]`) |
| `INVALID_VALUE` | 400 | Giá trị không đọc được khi binding (sai kiểu, JSON hỏng) |
| `MEDIA_FILE_REQUIRED` / `MEDIA_TOO_LARGE` / `MEDIA_TYPE_NOT_ALLOWED` | 400 | Upload ảnh: thiếu file, quá dung lượng, sai loại. Ảnh đề: `Media:MaxBytes`, PNG / JPEG / GIF / WebP. Ảnh bài làm (D-80): 10 MB, chỉ JPEG / PNG |
| `MEDIA_NOT_FOUND` | 400 / 404 | Nội dung câu hỏi tham chiếu ảnh không tồn tại (400); URL ảnh sai chữ ký, hết hạn hoặc không có ảnh (404) |
| `METHOD_NOT_ALLOWED` | 405 | Phương thức HTTP không được hỗ trợ trên route |
| `UNAUTHENTICATED` | 401 | Thiếu token hoặc chưa đăng nhập |
| `INVALID_CREDENTIALS` | 401 | Sai tài khoản hoặc mật khẩu (thông báo chung, không nói sai phần nào) |
| `ACCOUNT_LOCKED` | 401 | Tài khoản tạm khóa do đăng nhập sai nhiều lần |
| `ACCOUNT_DISABLED` | 401 | Tài khoản đã bị vô hiệu hóa |
| `TOKEN_INVALID` | 401 | Access / refresh token không hợp lệ hoặc hết hạn |
| `REGISTRATION_DISABLED` | 403 | Đang tắt chức năng tự đăng ký |
| `FORBIDDEN` | 403 | Thiếu permission |
| `NOT_FOUND` | 404 | Chung. Có thêm biến thể `EXAM_NOT_FOUND`, `ATTEMPT_NOT_FOUND`, `QUESTION_NOT_FOUND`, `CLASSROOM_NOT_FOUND`, `USER_NOT_FOUND`, `QUESTION_REPORT_NOT_FOUND` |
| `CONCURRENCY_CONFLICT` | 409 | Dữ liệu đã bị người khác sửa |
| `DUPLICATE_CODE` | 409 | Trùng `Code` (hoặc bất kỳ unique index nào: PostgreSQL SQLSTATE `23505`) |
| `SIMILAR_PAIR_NOT_FOUND` | 404 | Cặp câu giống nhau không còn: một câu đã bị xóa hoặc vừa sửa nội dung (D-105) |
| `PAIR_ALREADY_RESOLVED` | 409 | Cặp đã có người xử lý: một câu đã bị tắt, hai câu đã cùng nhóm biến thể, hoặc đã đánh dấu "không trùng" và còn hiệu lực (D-105) |
| `VARIANT_GROUP_MERGE_REQUIRED` | 409 | Hai câu ở hai nhóm biến thể khác nhau; gọi lại với `merge = true` để gộp (D-105) |
| `QUESTION_IN_USE` | 409 | Xóa câu hỏi đang nằm trong version đề; gọi lại với `?force=true` để xóa (D-36) |
| `CATEGORY_HAS_QUESTIONS` | 409 | Xóa chuyên đề còn câu hỏi / đề / video; gọi lại với `?force=true` (D-36) |
| `CATEGORY_HAS_CHILDREN` | 409 / 400 | Xóa chuyên đề còn chuyên đề con (409); thêm / sửa / import câu vào chuyên đề có con (400) (D-32) |
| `CLASSROOM_IN_USE` | 409 | Xóa lớp còn gán cho đề, video hoặc đã có buổi điểm danh |
| `PRACTICE_SECTION_NOT_FOUND` / `PRACTICE_SECTION_EXAM_NOT_FOUND` | 404 | Mục Phòng luyện không tồn tại / đề không còn trong mục (D-49) |
| `PRACTICE_SECTION_NAME_EXISTS` | 409 | Trùng tên mục Phòng luyện |
| `PRACTICE_SECTION_LIMIT` / `INVALID_PRACTICE_SECTION` | 422 | Quá 100 mục / quá 500 đề trong một mục hoặc dữ liệu mục sai |
| `PRACTICE_SECTION_PARENT_INVALID` / `PRACTICE_SECTION_HAS_CHILDREN` | 422 | Mục cha không phải mục gốc / xóa mục còn mục con (D-52) |
| `PRACTICE_ROOM_EXAM_NOT_ALLOWED` | 422 | Thêm vào mục đề không tồn tại hoặc còn nháp (cả lô không được thêm) |
| `ATTEMPT_NOT_IN_PROGRESS` | 409 | Lượt thi đã nộp hoặc đã hủy |
| `VERSION_IMMUTABLE` | 409 | Sửa version không còn ở DRAFT |
| `EXAM_NOT_DRAFT` | 409 | Thao tác chỉ cho phép khi đề ở DRAFT |
| `EXAM_HAS_ATTEMPTS` | 409 | Xóa đề đã có học sinh làm; gọi lại `DELETE /api/exams/{id}?force=true` để xóa kèm toàn bộ kết quả |
| `EXAM_HAS_ACTIVE_ATTEMPTS` | 409 | Đề đang có học sinh làm bài: phải bắt nộp bài trước khi xóa (force cũng không bỏ qua) |
| `DRAFT_VERSION_EXISTS` | 409 | Đã có version DRAFT |
| `RETAKE_POLICY_LOCKED` | 409 | Đổi `RetakeScoringPolicy` khi đề đã có lượt thi |
| `EXAM_KIND_LOCKED` | 409 | Đổi `kind` (đề tính điểm / đề luyện) khi đề không còn ở DRAFT (D-33) |
| `EXAM_NOT_AVAILABLE` | 422 | Đề chưa mở, đã đóng hoặc ngoài khung giờ |
| `MAX_ATTEMPTS_EXCEEDED` | 422 | Hết lượt |
| `ATTEMPT_EXPIRED` | 422 | Hết giờ (đã qua ân hạn); lượt thi đã được tự nộp |
| `INVALID_OPTION` | 422 | Mã option không thuộc câu hỏi |
| `INVALID_ANSWER_SHAPE` | 422 / 400 | Câu trả lời không khớp loại câu hỏi (422); tải ảnh bài làm lên câu không phải tự luận (400, D-80) |
| `INVALID_NUMBER_FORMAT` | 422 / 400 | Câu điền số sai định dạng (422); `score` khi ghi điểm kèm ảnh không phải là số (400, D-95) |
| `SCORE_INVALID` | 400 | Điểm ngoài 0,01–100 hoặc quá 2 chữ số thập phân (D-82) |
| `QUESTION_SET_NOT_FOUND` | 400 | Quy tắc pool chọn ngân hàng nhỏ không tồn tại (D-81) |
| `INSUFFICIENT_VARIANT_GROUPS` | 400 | Ma trận bốc cố định đủ câu nhưng không đủ câu khác nhóm biến thể; không thêm câu nào (D-106) |
| `VARIANT_GROUP_TOO_LARGE` | 400 | Nhóm biến thể sẽ vượt 100 câu (D-105) |
| `INSUFFICIENT_POOL_CANDIDATES` | 400 | Ngân hàng nhỏ (D-81) hoặc ma trận không đủ câu để bốc |
| `PUBLISH_VALIDATION_FAILED` | 422 | Không publish được; `errors[]` liệt kê toàn bộ lỗi |
| `NO_ASSIGNMENTS` | 422 | Đề `ASSIGNED` đã phát hành phải còn ít nhất một lớp, nhóm hoặc người được gán (D-78); cũng là một lỗi trong `errors[]` khi `validate` / `publish` |
| `INVALID_STATE_TRANSITION` | 422 | Chuyển trạng thái không hợp lệ |
| `RESULT_NOT_AVAILABLE` | 422 | Chưa đến lúc được xem điểm / xem lại bài |
| `HINT_LIMIT_REACHED` | 422 | Đã mở đủ số câu gợi ý cho phép của lượt thi (D-62) |
| `TOO_MANY_ANSWER_IMAGES` | 400 | Câu tự luận đã đủ 10 ảnh (D-80), hoặc gửi quá 10 ảnh đã chữa (D-95) |
| `ESSAY_NOT_GRADED` | 422 | Chấm tay câu của đề không chấm tự luận, hoặc câu đã hủy (D-80) |
| `NOT_ESSAY_QUESTION` / `ANSWER_EMPTY` | 422 | Chấm tay câu không phải tự luận / câu học viên bỏ trống |
| `GRADING_FILE_INVALID` | 400 | File điểm nạp lên sai định dạng, quá lớn hoặc không có bài nào (D-95) |
| `GRADING_FILE_WRONG_EXAM` | 400 | File điểm là của đề khác (D-95) |
| `GRADING_PACKAGE_EMPTY` | 422 | Không có bài nào để tải về, hoặc phần yêu cầu không còn (D-95) |
| `GRADE_CHANGED` | 409 | Bài đã được chấm hoặc chấm lại sau lúc xem trước (D-95), hoặc sau lúc màn chấm tự lưu tải điểm (D-96); không ghi gì |
| `EMAIL_NOT_ENABLED` / `EMAIL_NO_RECIPIENT` / `EMAIL_RESEND_NOT_ALLOWED` | 422 | Gửi lại email bài nộp khi email đang tắt hoặc sai cấu hình / lớp chưa có giáo viên chủ nhiệm / không có dòng nào gửi lỗi hay bị bỏ qua (D-80) |
| `PRACTICE_NOT_AVAILABLE` | 422 | Bài chưa được xem lại, hoặc câu không làm sai (D-64) |
| `PRACTICE_TOPIC_UNKNOWN` | 422 | Câu sai không có tag lẫn chuyên đề (D-64) |
| `PRACTICE_NO_QUESTIONS` | 422 | Ngân hàng không còn câu cùng dạng dùng được (D-64) |
| `USERNAME_TAKEN` / `EMAIL_TAKEN` | 409 | Tên đăng nhập / email đã được dùng |
| `SYSTEM_ROLE_IMMUTABLE` | 409 | Sửa quyền của vai trò ADMIN hoặc vô hiệu hóa vai trò hệ thống |
| `QUESTION_CATEGORY_MISMATCH` | 422 | Đề có chuyên đề: thêm câu / quy tắc ngẫu nhiên / ma trận của chuyên đề khác (D-30) |
| `EXAM_CATEGORY_MISMATCH` | 422 | Đổi chuyên đề của đề khi đề còn câu / quy tắc thuộc chuyên đề khác (D-30) |
| `INVALID_CURRENT_PASSWORD` | 422 | Mật khẩu hiện tại không đúng khi đổi mật khẩu |
| `CANNOT_MODIFY_SELF` | 422 | Tự vô hiệu hóa / tự gỡ ADMIN / tự ẩn danh hóa |
| `USER_ANONYMIZED` | 422 | Thao tác trên user đã bị ẩn danh hóa |
| `COMMENT_TOO_LONG` | 400 | Nhận xét khi chấm tay quá dài (D-80) |
| `QUESTION_REPORT_NOT_ALLOWED` / `QUESTION_REPORT_CLOSED` | 422 | Báo câu lỗi khi chưa nộp hoặc lượt đã hủy / báo lỗi đã được xử lý (D-46, mục 6.8c) |
| `ZALO_ALREADY_SENT` | 409 | Báo cáo của buổi đã gửi, chưa có `force` (D-45, mục 6.8b2) |
| `ZALO_NOT_CONFIGURED` / `ZALO_NO_RECIPIENTS` | 422 | Chưa cấu hình gửi Zalo / không có người nhận hợp lệ (D-45) |
| `PAYROLL_LOCKED` | 403 | Thiếu hoặc hết hạn token mở khóa trang lương, trang Kế toán (D-67, D-85, mục 6.8d, 6.8e) |
| `PAYROLL_PASSWORD_INCORRECT` / `_LOCKED_OUT` / `_ALREADY_SET` / `_NOT_SET` | 422 | Mật khẩu cấp 2: sai, tạm khóa, đã đặt, chưa đặt (D-67) |
| `PASSWORD_CHANGE_REQUIRED` | 403 | Tài khoản phải đổi mật khẩu trước khi dùng chức năng khác |
| `CSRF_CHECK_FAILED` | 403 | Refresh/logout thiếu header `X-Requested-With` hoặc sai `Origin` |
| `RATE_LIMITED` | 429 | Gửi quá nhiều request |
| `INTERNAL_ERROR` | 500 | Lỗi hệ thống |

Mã lỗi dùng chung là hằng số trong `ELearning.Shared.ErrorCodes`. Mã lỗi validation của từng trường (`CODE_REQUIRED`, `PARENT_INVALID`…) và một số mã nghiệp vụ riêng của một chức năng (`QUESTION_IN_USE`, `CATEGORY_HAS_QUESTIONS`, `POOL_TOO_LARGE`, `IMPORT_*`…) được khai báo ngay tại validator / service. Frontend map mã sang thông điệp ở `i18n/vi.json` (`errors.<CODE>`); mã chưa có bản dịch thì hiện `message` của server.

## 5. Phân trang, sắp xếp, lọc

- Request: `?page=1&pageSize=20&sortBy=createdAt&sortDir=desc&keyword=...`
- `page ≥ 1`. `pageSize` từ 1 đến **100**; giá trị lớn hơn bị ép về 100.
- `sortBy` chỉ nhận các giá trị trong **whitelist** của từng endpoint; giá trị lạ → 400.
- Response:
```json
{ "items": [], "page": 1, "pageSize": 20, "totalCount": 150, "totalPages": 8 }
```
- Không endpoint nào được trả danh sách không giới hạn.
- Tìm kiếm không phân biệt hoa thường, dùng tham số hóa (`ILIKE @kw`; ký tự `%`, `_`, `\` trong từ khóa được escape bằng `\` — `Application/Common/Like.cs`).

## 6. Endpoint

Ký hiệu cột "Quyền": `—` = không cần đăng nhập; `Auth` = đã đăng nhập; `Student` = policy `StudentOnly`; còn lại là permission code.

### 6.1 Xác thực
| Method | Route | Quyền | Ghi chú |
|---|---|---|---|
| GET | `/api/auth/registration-status` | — | `{ allowSelfRegistration }`: trang đăng nhập dùng để ẩn / hiện liên kết đăng ký |
| POST | `/api/auth/register` | — | Chỉ khi đang bật tự đăng ký (nếu không: 403 `REGISTRATION_DISABLED`); gán role `STUDENT` |
| POST | `/api/auth/login` | — | Body `{ userName, password, rememberMe? }` (`rememberMe`: D-108). Trả access token; set cookie refresh token |
| POST | `/api/auth/refresh` | cookie | Xoay vòng refresh token; yêu cầu header `X-Requested-With: XMLHttpRequest` |
| POST | `/api/auth/logout` | cookie | Thu hồi refresh token hiện tại; 204 |
| GET | `/api/auth/me` | Auth | User, roles, **permissions**, `mustChangePassword` |
| POST | `/api/auth/change-password` | Auth | Thu hồi mọi refresh token khác |
| POST | `/api/auth/forgot-password` | — | Luôn trả 200 (không để lộ email có tồn tại). Gửi email là tính năng sau MVP; MVP: admin đặt lại mật khẩu |

Response của login và refresh:
```json
{ "accessToken": "eyJ...", "expiresAt": "2026-09-26T03:15:00.000Z",
  "user": { "id": "...", "userName": "student01", "fullName": "Nguyễn Văn A",
            "roles": ["STUDENT"], "permissions": [], "mustChangePassword": false } }
```
Refresh token **không nằm trong body**; nó được set qua `Set-Cookie` (xem `07-bao-mat.md`).

### 6.2 Người dùng, nhóm, vai trò
| Method | Route | Quyền |
|---|---|---|
| GET | `/api/users` (lọc `keyword`, `roleCode`, `groupId`, `isActive`) | `User.View` |
| GET | `/api/users/{id}` | `User.View` |
| POST | `/api/users` | `User.Create` |
| GET | `/api/users/import/template` → file `.xlsx` (sheet `TaiKhoan`, `HuongDan`, `VaiTro`, `Lop`) | `User.Create` |
| POST | `/api/users/import?dryRun=` (multipart, trường `file`) → `UserImportResult { dryRun, imported, totalRows, validRows, importedCount, rows[{ rowNumber, userName, fullName, roles, classes, temporaryPassword, issues[{ field, code, message }] }] }`. `temporaryPassword` chỉ có sau import thật, với dòng để trống mật khẩu. Lỗi file: 400 `IMPORT_FILE_REQUIRED` / `IMPORT_FILE_INVALID` / `IMPORT_COLUMNS_MISSING` / `IMPORT_EMPTY`. Quy tắc: `02` mục 5.3 | `User.Create` (+ `Class.Manage` nếu xếp lớp) |
| PUT | `/api/users/{id}` | `User.Update` |
| PATCH | `/api/users/{id}/status` `{ isActive, reason }` | `User.Update` |
| POST | `/api/users/bulk-status` `{ userIds, isActive, reason? }` → `{ changed, unchanged, skipped }` (D-40): khóa / mở khóa hàng loạt, tối đa 1000 id; rỗng hoặc quá 1000 → 400 `VALIDATION_FAILED`. `skipped` = tài khoản của chính mình, không tồn tại, hoặc đã ẩn danh hóa khi mở khóa | `User.Update` |
| PUT | `/api/users/{id}/roles` `{ roleIds }` | `Role.Assign` |
| PUT | `/api/users/{id}/contact` `{ studentPhone, parentName, parentPhone }` → `UserDetailDto` (D-43): rỗng = xóa; SĐT sai → 400 `PHONE_INVALID` | `User.Update` |
| POST | `/api/users/{id}/reset-password` → trả mật khẩu tạm, bật `MustChangePassword` | `User.ResetPassword` |
| POST | `/api/users/{id}/anonymize` `{ reason }` | `User.Anonymize` |
| GET | `/api/users/{id}/exams`, `/api/users/{id}/history` (đề và lịch sử thi của một học viên, cùng DTO như `/api/student/exams` và `/api/student/history`; riêng `history` ở đây hiện điểm bất kể `ScoreVisibility` / `ReviewPolicy`, hiện mọi lượt của đề luyện; mỗi dòng có `durationSeconds`) | `User.View` |
| GET | `/api/users/registration-setting` → `{ allowSelfRegistration }` | `User.View` |
| PATCH | `/api/users/registration-setting` `{ allowSelfRegistration }` (bật / tắt tự đăng ký lúc chạy, lưu ở `SystemSettings`, audit `REGISTRATION_POLICY_CHANGED`) | `User.Update` |
| GET/POST | `/api/groups` | `Group.View` / `Group.Manage` |
| GET/PUT | `/api/groups/{id}` | `Group.View` / `Group.Manage` |
| DELETE | `/api/groups/{id}` → 204; xóa kèm thành viên và các dòng gán đề của nhóm (D-36) | `Group.Manage` |
| PATCH | `/api/groups/{id}/status` | `Group.Manage` |
| GET | `/api/groups/{id}/members` | `Group.View` |
| POST | `/api/groups/{id}/members` `{ userIds }` | `Group.Manage` |
| DELETE | `/api/groups/{id}/members/{userId}` | `Group.Manage` |
| GET/POST | `/api/classes` (lọc `keyword`, `schoolYear`, `isActive`; sort `code`, `name`, `schoolYear`, `createdAt`) | `Class.View` / `Class.Manage` |
| GET/PUT | `/api/classes/{id}` (PUT kèm `rowVersion`; mã lớp không đổi) | `Class.View` / `Class.Manage` |
| PATCH | `/api/classes/{id}/status` `{ isActive }` | `Class.Manage` |
| DELETE | `/api/classes/{id}` → 204; còn gán cho đề, video hoặc đã có buổi điểm danh → 409 `CLASSROOM_IN_USE` | `Class.Manage` |
| GET | `/api/classes/{id}/students` | `Class.View` |
| POST | `/api/classes/{id}/students` `{ userIds }` (chỉ role `STUDENT`, tối đa 500) | `Class.Manage` |
| DELETE | `/api/classes/{id}/students/{userId}` | `Class.Manage` |
| GET | `/api/classes/{id}/students/{userId}/progress` → `StudentClassProgressDto` (tiến độ làm các đề được gán cho lớp của một học viên) | `Class.View` |
| GET | `/api/classes/{id}/score-report?month=yyyy-MM` (bỏ trống = tháng hiện tại; sai định dạng → 400) → `ClassScoreReportDto { classroomId, classroomCode, classroomName, year, month, classAverage10, students[{ userId, userName, fullName, countedExams, totalScore10, average10, items[{ examId, examCode, examName, attemptId, submittedAt, submittedDate, totalScore, maxScore, score10, pendingManual }] }] }`, học viên xếp `average10` cao → thấp (`02` mục 5.1a) | `Class.View` |
| GET | `/api/classes/{id}/score-report/export?month=yyyy-MM` → file `.xlsx` (sheet "Chi tiết", "Xếp hạng") | `Class.View` |
| GET | `/api/live-rooms` → các lớp có phòng Zoom của học viên đang đăng nhập (D-109) | Auth |
| GET / PUT / DELETE | `/api/live-rooms/{classroomId}`; PUT `{ link, passcode? }` (sai link → 400 `ZOOM_LINK_INVALID`) → `{ hasRoom, meetingNumber, joinUrl, canManage, embedded, passcode }`; `passcode` chỉ trả cho người quản lý phòng | Auth, theo lớp (`02` 5.2f) |
| POST | `/api/live-rooms/{classroomId}/join` → `{ signature, meetingNumber, passcode, userName }`; chưa có phòng → 404 `LIVE_ROOM_NOT_FOUND`; chưa khai báo ứng dụng Zoom → 422 `ZOOM_NOT_CONFIGURED` | Auth, theo lớp |
| GET / PUT / DELETE | `/api/admin/zoom-setting`; PUT `{ clientId, clientSecret? }` (bỏ trống bí mật = giữ mã cũ khi Client ID không đổi) → `{ connected, clientId, fromServer, secretUnreadable, updatedAt }`; không bao giờ trả bí mật (D-110) | `Role.Manage` |
| POST | `/api/admin/zoom-setting/check` → `{ result: VALID \| INVALID \| UNREACHABLE }` | `Role.Manage` |
| GET | `/api/roles`, `/api/permissions` | `Role.View` |
| POST/PUT | `/api/roles`, `/api/roles/{id}` | `Role.Manage` (không sửa được role `IsSystem`) |
| PUT | `/api/roles/{id}/permissions` `{ permissionIds }` | `Role.Manage` |

### 6.3 Danh mục và câu hỏi
| Method | Route | Quyền |
|---|---|---|
| GET | `/api/question-categories` (có `isActive`, `parentId`, `rootOnly`, phân trang; DTO có `parentId`, `parentName`, `childCount`, `totalQuestionCount` — D-32) | `Category.View` |
| GET/POST/PUT | `/api/question-categories[/{id}]` (POST/PUT nhận `parentId`; PUT bỏ trống `parentId` = chuyển thành chuyên đề gốc; lỗi `PARENT_INVALID`) | `Category.View` / `Category.Manage` |
| PATCH | `/api/question-categories/{id}/status` | `Category.Manage` |
| DELETE | `/api/question-categories/{id}?force=` → 204. Còn chuyên đề con → 409 `CATEGORY_HAS_CHILDREN`; còn câu hỏi / đề / video mà không có `force=true` → 409 `CATEGORY_HAS_QUESTIONS`; `force=true` xóa cả câu hỏi trực thuộc, đề và video chỉ mất chuyên đề (`02` mục 10, D-36) | `Category.Manage` |
| GET | `/api/questions` (lọc `categoryId`, `uncategorized=true` (câu chưa có chuyên đề), `questionType`, `keyword`, `isActive`, `difficulty`, `tag` (so khớp tag đã chuẩn hóa chữ thường), `questionSetId` (D-81); sort `code`, `createdAt`, `updatedAt`) | `Question.View` |
| GET | `/api/question-sets?keyword=&page=&pageSize=` → `PagedResult` của `{ id, name, sourceFileName, questionCount, createdAt, createdByName }`, mới nhất trước (D-81). `keyword` tìm theo tên và tên file; `questionCount` = số câu đang bật; chỉ trả ngân hàng nhỏ còn ít nhất một câu đang bật | `Question.View` |
| GET | `/api/questions/tags` → `string[]`: các tag đang gắn trên câu hỏi, không trùng, xếp A→Z, tối đa 500 (dùng cho ô lọc tag ở danh sách câu hỏi) | `Question.View` |
| GET | `/api/questions/{id}` | `Question.View` |
| POST | `/api/questions` | `Question.Create` |
| PUT | `/api/questions/{id}` (kèm `rowVersion`) | `Question.Update` |
| PATCH | `/api/questions/{id}/status` | `Question.Update` |
| PATCH | `/api/questions/{id}/classification` | `Question.Update` — sửa nhanh trên danh sách: body `{ categoryId, difficulty, tags? }` (null = bỏ; `tags` không gửi / null = giữ nguyên tag, mảng = thay toàn bộ tag, lỗi `TAGS_TOO_MANY` / `TAG_TOO_LONG`), chỉ đổi chuyên đề / độ khó / tag, không đổi nội dung, đáp án, mã; chuyên đề phải đang bật và không có chuyên đề con (`CATEGORY_INVALID` / `CATEGORY_HAS_CHILDREN`) |
| POST | `/api/questions/{id}/clone` | `Question.Create` |
| POST | `/api/questions/duplicate-check` (body như tạo câu hỏi) → `DuplicateCheckResult { ready, total, matches[] }` (D-104, `02` mục 1.7). Không lưu gì. Nội dung chưa hợp lệ → `matches` rỗng, lỗi để API lưu báo | `Question.Create` |
| POST | `/api/questions/{id}/duplicate-check` (body như sửa câu hỏi, không cần `rowVersion`) → như trên, bỏ qua chính câu `{id}`. Không có câu → 404 `QUESTION_NOT_FOUND` | `Question.Update` |
| GET | `/api/questions/similar-pairs?status=&kind=&minSimilarity=&categoryId=&questionType=&questionSetId=&keyword=&page=&pageSize=` → `PagedResult` của `{ id, kind, similarity, imageCheck, left, right }` (D-105, `02` mục 1.8) | `Question.View` |
| GET | `/api/questions/similar-pairs/status` → `{ totalQuestions, processedQuestions, openPairs }`: tiến độ dò, chỉ tính câu đang bật; `openPairs` = tổng số của danh sách mặc định | `Question.View` |
| GET | `/api/questions/similar-pairs/{pairId}` → `{ id, kind, similarity, imageCheck, left, right }`, mỗi bên `{ question: QuestionDetail, createdByName, usage: { draftExams: [{ id, name }] (tối đa 10), draftExamCount, publishedExamCount } }`. `usage` không tính đề luyện cá nhân | `Question.View` |
| POST | `/api/questions/similar-pairs/{pairId}/deactivate` `{ questionId, leftRowVersion, rightRowVersion }` → 204: tắt một câu của cặp | `Question.Update` |
| POST | `/api/questions/similar-pairs/{pairId}/not-duplicate` `{ leftRowVersion, rightRowVersion }` → 204 | `Question.Update` |
| DELETE | `/api/questions/similar-pairs/{pairId}/not-duplicate` → 204: bỏ quyết định; cặp chưa có quyết định cũng trả 204 | `Question.Update` |
| POST | `/api/questions/variant-groups` `{ questionIds: [a, b], merge? }` → `{ groupId, size }`. Đã cùng nhóm thì không đổi gì | `Question.Update` |
| GET | `/api/questions/{id}/variant-group` → `{ groupId, size, questions[] }`; câu không có nhóm: `groupId` null, danh sách rỗng | `Question.View` |
| DELETE | `/api/questions/{id}/variant-group` → 204: bỏ câu khỏi nhóm | `Question.Update` |
| DELETE | `/api/questions/{id}?force=` → 204. Câu đang nằm trong version đề mà không có `force=true` → 409 `QUESTION_IN_USE`; `force=true` xóa câu, snapshot trong đề giữ nguyên (`02` mục 10, D-36) | `Question.Update` |
| GET | `/api/questions/import/template` → file `.xlsx` | `Question.Create` |
| POST | `/api/media` (multipart, trường `file`) → 201 `{ id, contentType, sizeBytes, url, markdown }`. PNG / JPEG / GIF / WebP nhận diện theo nội dung file, tối đa `Media:MaxBytes` (2 MB); cùng nội dung trả lại ảnh cũ. Lỗi 400 `MEDIA_FILE_REQUIRED` / `MEDIA_TOO_LARGE` / `MEDIA_TYPE_NOT_ALLOWED` | `Question.Create` |
| GET | `/api/media/{id}?exp=&sig=` → file ảnh. URL do server ký (HMAC, hết hạn sau 6–12 giờ), không cần đăng nhập, không rate limit; sai chữ ký / hết hạn / không có → 404 `MEDIA_NOT_FOUND` | — |
| POST | `/api/questions/import-markdown` `{ markdown, categoryId (không bắt buộc, D-53: thiếu → câu hỏi không có chuyên đề, mã `Q000123`), dryRun, forExam?, questionCategoryIds? (D-56: Guid? theo thứ tự câu, chỉ dùng khi không có `categoryId`; null = Chưa phân loại; sai số câu → `fileIssues` `QUESTION_CATEGORIES_MISMATCH`), fileName? (tên file để đặt tên ngân hàng nhỏ, D-81), pendingImageHashes? (D-104: `{ "pending-…": "<SHA-256 dạng hex>" }` của ảnh chưa tải lên, chỉ dùng khi `dryRun`; giá trị sai định dạng coi như không gửi) }` (mã câu hỏi sinh dạng `<mã chuyên đề>-<mức 2 số>-<6 số>`, `02` mục 1.5) → `ExamMarkdownImportResult { dryRun, imported, exam{ title, code, durationMinutes, categoryCode, description, instructions }, categoryId, totalQuestions, validQuestions, totalScore, questions[{ index, line, label, part, questionId, code, question (body tạo câu hỏi, có đáp án), topicCode, score, issues[{ line, field, code, message }], duplicates[], duplicateTotal }], fileIssues[], missingImages[], questionSetId, duplicateCheckReady, duplicateCount }`. `score` = `@score`, null khi file không ghi; `totalScore` = tổng các `score` có ghi (D-82); `questionSetId` chỉ có khi `imported`. Định dạng file: `02` mục 1.5 (D-29) | `Question.Create` |
| POST | `/api/questions/import-markdown/docx-images` (multipart `file`, `.docx` ≤ 30 MB; `?withText=true` tùy chọn) → `DocxImageResult { images[{ name, contentType, dataBase64, part, question, bytes }], skipped[{ name, part, question, reason }], mathTypeFormulas, aiText }`: lấy hình từ file đề Word gốc, đặt tên `hinh-p<phần>-c<câu>.png` (`02` mục 1.5); `mathTypeFormulas` = số công thức OLE (MathType / Equation 3.0) trong file; `aiText` = văn bản như `docx-for-ai` khi `withText=true` (null nếu không yêu cầu / không đọc được) — giao diện bước 2 dùng để đối chiếu công thức mà chỉ tải file Word lên một lần. Không lưu gì; file hỏng → 400 `IMPORT_FILE_INVALID` | `Question.Create` |
| POST | `/api/questions/import-markdown/docx-for-ai` (multipart `file`, `.docx` ≤ 30 MB) → `DocxAiTextResult { text, formulas, unreadFormulas, pictures }`: chuyển đề Word thành văn bản cho AI đọc — chữ theo thứ tự, nhãn Word tự đánh ("Câu 13:") in ra, công thức MathType (OLE Equation.*) / công thức Word (OMML) đổi sang LaTeX `$…$` (không đọc được → `[?]`), bảng thành dòng `\| … \|`, hình thành `![hình](hinh-p<phần>-c<câu>.png)` đúng tên như `docx-images`. Giao diện dùng để tải `<tên>-cho-AI.md` và để đối chiếu công thức của file `.md` với file Word (`02` mục 1.5). Không lưu gì; file hỏng → 400 `IMPORT_FILE_INVALID` | `Question.Create` |
| POST | `/api/questions/import?dryRun=` (multipart, trường `file`) → `QuestionImportResult { dryRun, imported, totalRows, validRows, importedCount, rows[{ rowNumber, code, questionType, contentPreview, issues[{ field, code, message }], duplicates[], duplicateTotal }], duplicateCheckReady, duplicateCount }`. Lỗi file: 400 `IMPORT_FILE_REQUIRED` / `IMPORT_FILE_INVALID` / `IMPORT_COLUMNS_MISSING` / `IMPORT_EMPTY` | `Question.Create` |

**Câu giống (D-104):** `matches[]` và `duplicates[]` cùng kiểu `{ source, questionId, code, isActive, fileIndex, kind, imageCheck }`, không có nội dung câu.
- `source`: `BANK` (có `questionId`, `code`, `isActive`) hoặc `FILE` (chỉ có `fileIndex`: số thứ tự câu với Markdown, số dòng với Excel).
- `kind`: `ANSWER_CONFLICT`, `EXACT`, `CASE_ONLY`, `SAME_FORM`. `imageCheck`: `NONE`, `SAME`, `UNKNOWN`, `DIFFERENT` (chỉ gặp ở `SAME_FORM`, vì khác hình thì không phải câu trùng).
- Tối đa 5 câu mỗi danh sách; `total` / `duplicateTotal` là tổng số.
- `duplicateCount` = số câu của file có ít nhất một câu `EXACT`, `ANSWER_CONFLICT` hoặc `CASE_ONLY`.
- `ready` / `duplicateCheckReady` = false: kho chưa tính xong dữ liệu so trùng. Lần nhập thật (`dryRun = false`) không so: `duplicateCheckReady` là null, `duplicates` rỗng.

**Rà câu trùng (D-105):**
- `left`, `right` của danh sách và `questions[]` của nhóm: `{ id, code, contentPreview, questionType, categoryName, isActive }`.
- `kind` thêm `SIMILAR`. Thứ tự: `ANSWER_CONFLICT`, `EXACT`, `CASE_ONLY`, `SAME_FORM`, `SIMILAR`, rồi `similarity` giảm dần.
- `status`: `OPEN` (mặc định), `NOT_DUPLICATE`, `SAME_GROUP`. `minSimilarity` chỉ lọc loại `SIMILAR`; bỏ trống là 80 với `OPEN`, không giới hạn với hai trạng thái kia.
- `rowVersion` của một trong hai câu đã cũ → 409 `CONCURRENCY_CONFLICT`. Cặp không còn → 404 `SIMILAR_PAIR_NOT_FOUND`.
- `QuestionDetail` thêm `variantGroupId`, `variantGroupSize` (null khi câu không có nhóm).

Ảnh (`/api/media`) không có `DELETE` (D-16). Câu hỏi và chuyên đề có `DELETE` với cơ chế xác nhận `force` (D-36).

**Ảnh trong nội dung (D-27):** nội dung Markdown chứa `![mô tả](media:<id>)`. Mọi DTO trả nội dung có thêm `media: { "<id>": "<url đã ký>" }`, chỉ gồm ảnh của các trường có trong DTO đó: `QuestionDetail`, `VersionDetail`, `ExamPreview`, `Attempt` (đề + lựa chọn), `StudentResult` (thêm giải thích khi `reviewAvailable`), `AdminAttemptDetail`, `ManualGradingItem`. Lưu câu hỏi có ảnh không tồn tại → 400 `MEDIA_NOT_FOUND`.

Ví dụ tạo câu hỏi:
```json
{
  "categoryId": "...", "code": "Q001", "content": "Thủ đô Việt Nam là?", "contentFormat": "PLAIN",
  "questionType": "SINGLE_CHOICE", "explanation": null, "theoryBasis": null,
  "options": [
    { "optionCode": "A", "content": "Hà Nội", "isCorrect": true },
    { "optionCode": "B", "content": "Huế", "isCorrect": false }
  ]
}
```
```json
{ "code": "Q002", "content": "Thủ đô Việt Nam?", "questionType": "FILL_IN", "answerDataType": "TEXT",
  "acceptedAnswers": ["Hà Nội", "Thành phố Hà Nội"], "caseSensitive": false, "ignoreAccent": true }
```
```json
{ "code": "Q003", "content": "2 + 2 = ?", "questionType": "FILL_IN", "answerDataType": "NUMBER",
  "correctAnswerNumber": 4, "numericTolerance": 0 }
```
Câu hỏi không có điểm (D-82). Client cũ gửi `defaultScore` thì bị bỏ qua, không lỗi.

### 6.4 Đề thi và version
| Method | Route | Quyền |
|---|---|---|
| GET | `/api/exams` (lọc `status`, `keyword`, `categoryId`, `kind`; mỗi dòng có `categoryId`, `categoryName`) | `Exam.View` |
| GET | `/api/exams/{id}` (gồm version PUBLISHED / DRAFT hiện tại) | `Exam.View` |
| POST | `/api/exams` (tạo đề DRAFT kèm version 1 DRAFT; `categoryId?` = chuyên đề của đề, D-30, phải đang hoạt động; `kind?` = `GRADED` mặc định / `PRACTICE` đề luyện, D-33 — PUT cũng nhận `kind`; DTO đề, đề của học viên và lượt thi có `kind`) | `Exam.Create` |
| PUT | `/api/exams/{id}` (các trường của `Exams`, kèm `rowVersion`). Đề không còn ở DRAFT: đổi `kind` → 409 `EXAM_KIND_LOCKED`, đổi `code` → 409 `EXAM_NOT_DRAFT` | `Exam.Update` |
| DELETE | `/api/exams/{id}?force=` → 204, ở mọi trạng thái của đề. Còn lượt đang làm → 409 `EXAM_HAS_ACTIVE_ATTEMPTS`; đã có lượt thi mà không có `force=true` → 409 `EXAM_HAS_ATTEMPTS`; `force=true` xóa vĩnh viễn cả lượt thi và kết quả (`02` mục 10) | `Exam.Delete` |
| POST | `/api/exams/delete-check` `{ examIds }` (≤ 100) → `[{ id, code, name, status, attemptCount, studentCount, activeAttemptCount }]` — kiểm tra trước khi xóa nhiều đề (D-54) | `Exam.Delete` |
| POST | `/api/exams/bulk-delete` `{ examIds, force }` → `{ deleted, deletedAttempts }`. Có lượt đang làm → 409 `EXAM_HAS_ACTIVE_ATTEMPTS` (không xóa đề nào); đã có lượt thi mà `force = false` → 409 `EXAM_HAS_ATTEMPTS`; `examIds` rỗng / > 100 → 400 | `Exam.Delete` |
| POST | `/api/exams/{id}/clone` `{ code?, name? }` (**clone thành một đề mới**, lấy version mới nhất) | `Exam.Create` |
| POST | `/api/exams/{id}/close` `{ forceSubmitInProgress }` | `Exam.Close` |
| POST | `/api/exams/{id}/reopen` | `Exam.Close` |
| PATCH | `/api/exams/{id}/review-policy` `{ reviewPolicy }` → `ExamDetail`. Đổi `ReviewPolicy` của **mọi version** của đề, kể cả đã publish (D-37) | `Exam.Update` |
| GET | `/api/exams/{id}/preview` (xem trước version đang PUBLISHED của đề) | `Exam.View` |
| GET | `/api/exams/{id}/versions` | `Exam.View` |
| POST | `/api/exams/{id}/versions` `{ copyFromVersionId? }` (tạo version DRAFT mới) | `Exam.Update` |
| GET | `/api/exams/{id}/versions/{versionId}` | `Exam.View` |
| PUT | `/api/exams/{id}/versions/{versionId}` (cấu hình version, chỉ khi DRAFT; gồm `shuffleQuestions`, `shuffleOptions`, mặc định `false`; `hintsEnabled` mặc định `true`, `maxHints` 1–500 hoặc `null`; `essayGradingMode` = `NONE` \| `MANUAL`, không gửi thì giữ nguyên, đề luyện cá nhân luôn là `NONE`, D-80, D-93 — `POST /api/exams` cũng nhận, không gửi thì là `MANUAL` với cả đề tính điểm và đề luyện) | `Exam.Update` |
| DELETE | `/api/exams/{id}/versions/{versionId}` (chỉ khi DRAFT) | `Exam.Update` |
| POST | `/api/exams/{id}/versions/{versionId}/content-revisions` `{ questions: [{ examQuestionId, content, options: [{ optionCode, content }] }] }` → 201 `VersionDetail` của **bản nháp mới** (D-79). `content` luôn gửi đủ; phương án không gửi thì giữ chữ cũ; câu không đổi chữ thì bỏ qua. Không phải version đang dùng → 422 `INVALID_STATE_TRANSITION`; đã có bản nháp → 409 `DRAFT_VERSION_EXISTS`; đề có xáo hoặc câu bốc ngẫu nhiên, chữ trống, sai mã phương án, câu của version khác, không câu nào đổi chữ → 400 `VALIDATION_FAILED` | `Exam.Update` |
| GET | `/api/exams/{id}/versions/{versionId}/preview` (hiển thị đúng như học viên thấy) | `Exam.View` |
| POST | `/api/exams/{id}/versions/{versionId}/validate` (kiểm tra thử, không publish) | `Exam.Update` |
| POST | `/api/exams/{id}/versions/{versionId}/publish` | `Exam.Publish` |
| GET | `/api/exams/{id}/assignments` (mỗi lớp trong `classrooms[]` có `reviewPolicy`, `closeAt`, null = theo đề; mỗi người trong `users[]` có `classCodes`: mã các lớp đang hoạt động, `reviewPolicy`, `closeAt`, `note`; lớp và người có `rowVersion` của **dòng gán**; cả đề có `lastCloseAt`: giờ đóng cuối, null = còn dòng không giới hạn, và `inProgressCount`: số lượt đang làm ở mọi version, D-78) | `Exam.View` |
| PUT | `/api/exams/{id}/assignments` `{ groupIds, userIds, classroomIds, accessMode? }` (thay toàn bộ danh sách, tối đa 1000 dòng; dòng vẫn còn trong danh sách giữ cài đặt riêng). Danh sách rỗng với đề `ASSIGNED` đã phát hành → 422 `NO_ASSIGNMENTS`. Giao diện chỉ dùng lúc vừa tạo đề | `Exam.Assign` |
| POST, DELETE | `/api/exams/{id}/assignments/classrooms/{classroomId}`, `…/assignments/users/{userId}` → như `GET assignments` (D-78). Gán / bỏ gán **một** dòng. Gán dòng đã có → 200, giữ cài đặt; bỏ dòng không còn → 200; lớp / người không tồn tại → 404; bỏ dòng cuối của đề `ASSIGNED` đã phát hành → 422 `NO_ASSIGNMENTS` | `Exam.Assign` |
| PATCH | `/api/exams/{id}/assignments/classrooms/{classroomId}` `{ closeAt, reviewPolicy, rowVersion }`, `…/assignments/users/{userId}` `{ closeAt, reviewPolicy, note, rowVersion }` → như `GET assignments` (D-78). Gửi đủ mọi trường, null = xóa cài đặt riêng; `note` tối đa 500 ký tự. Giờ ngoài khoảng cho phép → 400 `VALIDATION_FAILED` trường `closeAt`; dòng chưa gán → 404; `rowVersion` cũ → 409 `CONCURRENCY_CONFLICT`. Không đổi `rowVersion` của đề | `Exam.Update` |
| PATCH | `/api/exams/{id}/assignments/access-mode` `{ accessMode }` → như `GET assignments` (D-78). Không đụng danh sách gán; chuyển sang `ASSIGNED` khi đề đã phát hành mà chưa gán ai → 422 `NO_ASSIGNMENTS`. Đổi `rowVersion` của đề | `Exam.Assign` |
| PATCH | `/api/exams/{id}/classrooms/{classroomId}/review-policy` `{ reviewPolicy }` → như `GET assignments`. Chính sách xem lại bài và đáp án riêng cho lớp (D-65); `null` = theo đề. Lớp chưa được gán đề → 404 `CLASSROOM_NOT_FOUND` | `Exam.Update` |
| POST | `/api/exams/{id}/versions/{versionId}/pool-rules` `{ categoryIds?, difficulties?, tags?, questionType?, drawCount, scorePerQuestion, questionSetId? }` (D-61, D-81) → `VersionDetail` (có `poolRules[]`, mỗi quy tắc có `tags[]`, `questionSetId`, `questionSetName`). `tags`: câu mang một trong các tag, tối đa 10; trường cũ `tag` (một tag) vẫn nhận và gộp vào `tags`. Lỗi: `POOL_TOO_LARGE`, `TAGS_TOO_MANY`, `TAG_TOO_LONG`; 400 `QUESTION_SET_NOT_FOUND` (trường `questionSetId`); 400 `INSUFFICIENT_POOL_CANDIDATES` (trường `drawCount`, chỉ khi có `questionSetId`); 422 `INVALID_EXAM` khi `drawCount` hoặc `scorePerQuestion` ngoài khoảng cho phép; 422 `QUESTION_CATEGORY_MISMATCH` (D-30) | `Exam.Update` |
| POST | `/api/exams/{id}/versions/{versionId}/pool-rules/{ruleId}/refresh` (snapshot lại câu ứng viên) | `Exam.Update` |
| DELETE | `/api/exams/{id}/versions/{versionId}/pool-rules/{ruleId}` | `Exam.Update` |
| GET | `/api/exams/{id}/versions/{versionId}/matrix-stats` (số câu đang có trong ngân hàng theo từng mức độ, theo bộ lọc chuyên đề / tag / loại câu — để nhập ma trận) | `Exam.View` |
| POST | `/api/exams/{id}/versions/{versionId}/matrix-draw` (tạo đề theo ma trận: số câu mỗi mức `level1Count`…`level10Count`, theo chuyên đề / tag / loại câu, `mode` = bốc cố định ngay hoặc tạo quy tắc ngẫu nhiên; `02` mục 4.8). `scorePerQuestion` null: chế độ `STATIC` thêm câu chưa có điểm, chế độ `POOL` → 400 `SCORE_REQUIRED_FOR_POOL` (D-82). Chi tiết body: `MatrixDrawRequest` trong OpenAPI | `Exam.Update` |
| GET | `/api/admin/essay-grading?keyword=&page=&pageSize=` → `{ examCount, submissionCount, pendingCount, gradedCount, seesAllClasses, exams: Paged<{ examId, code, name, endAt, submissionCount, essayQuestionCount, gradedCount }> }` (D-90, cách đếm ở `02` mục 2.3). `keyword` tìm theo mã, tên đề và chỉ lọc `exams`. Đề còn bài chờ xếp trước, rồi theo tên. `seesAllClasses` luôn là `true` từ D-92, giữ lại cho trình duyệt còn bản giao diện cũ | `Attempt.Grade` |
| GET | `/api/admin/essay-grading/pending-count` → số nguyên, bằng `pendingCount` ở trên (số đỏ trên menu, D-90, D-92) | `Attempt.Grade` |
| GET | `/api/admin/essay-grading/{examId}/students?status=PENDING\|GRADED\|ALL&keyword=&page=&pageSize=` → `{ examId, code, name, endAt, essayQuestionCount, submissionCount, pendingCount, gradedCount, students: Paged<{ userId, userName, fullName, submittedAt, attemptCount, questionCount, gradedQuestionCount }> }` (D-90). Mặc định `PENDING`; `keyword` tìm theo họ tên, tên đăng nhập; các số tổng không đổi theo bộ lọc. Chờ chấm xếp trước, rồi ai nộp trước đứng trước. `submittedAt` là lần nộp gần nhất trong các lượt có làm tự luận; `attemptCount`, `questionCount` cũng chỉ tính lượt và câu cần chấm. Đề không tồn tại → 404 `EXAM_NOT_FOUND`; đề chưa có bài tự luận → danh sách rỗng (D-92) | `Attempt.Grade` |
| GET | `/api/admin/exams/{examId}/manual-grading?status=PENDING\|GRADED\|ALL&examQuestionId=&userId=&page=` → câu tự luận cần / đã chấm của các phiên bản `MANUAL`, có `answerText`, `images[]`, `gradedImages[]` (D-95), `explanation` (đáp án mẫu), `manualScore`, `manualComment`. `userId` (D-90): chỉ bài của một học sinh. Không có câu nào → danh sách rỗng | `Attempt.Grade` |
| POST | `/api/admin/attempts/{attemptId}/questions/{attemptQuestionId}/manual-grade` `{ score, comment, autosave?, expectedGradedAt? }` → `{ attemptId, totalScore, maxScore, percentage, passed, pendingManualCount, manualGradedAt }` (D-80, D-96). `autosave = true` (màn chấm luôn gửi): trùng điểm và nhận xét đang có thì trả kết quả hiện tại, không ghi gì; `expectedGradedAt` (nguyên chuỗi `manualGradedAt` nhận lần trước; **không gửi = lúc đó chưa chấm**) khác giờ chấm hiện tại → 409 `GRADE_CHANGED`. Không gửi `autosave` thì ghi đè như trước. Điểm từ 0 đến điểm tối đa, tối đa 2 chữ số thập phân, sai → 422 `INVALID_ATTEMPT`; `comment` tối đa 2000 ký tự, quá → 400 `COMMENT_TOO_LONG`. Lỗi khác: `ESSAY_NOT_GRADED`, `NOT_ESSAY_QUESTION`, `ANSWER_EMPTY`, `RESULT_NOT_AVAILABLE` (lượt chưa nộp hoặc đã hủy). Lượt không tồn tại → 404 `ATTEMPT_NOT_FOUND`, xét trước các lỗi trên | `Attempt.Grade` |
| POST | `/api/admin/attempts/{attemptId}/questions/{attemptQuestionId}/manual-grade/with-images` (multipart, D-95) → như `manual-grade`. Trường: `score` (nhận `.` hoặc `,`), `comment` (trống thì giữ nhận xét đang có, khác `manual-grade`), `expectedGradedAt` (nguyên chuỗi `item.currentGradedAt` của bước xem trước; **không gửi = lúc đó chưa chấm**), `images` và `pages` lặp lại, cùng thứ tự và số lượng. Tối đa 10 ảnh JPEG / PNG, 10 MB mỗi ảnh, tổng 30 MB; trang 1–10, không trùng. Lỗi: 409 `GRADE_CHANGED`; 400 `MEDIA_*`, `TOO_MANY_ANSWER_IMAGES`, `INVALID_NUMBER_FORMAT`, `VALIDATION_FAILED`; và mọi lỗi của `manual-grade` | `Attempt.Grade` |
| GET | `/api/admin/essay-grading/{examId}/package/summary?status=PENDING\|ALL` → `{ itemCount, imageCount, imageBytes, partCount, questionsWithoutAnswerCount, guide }` (D-95). `itemCount` đếm câu của lượt thi, không phải học sinh; `guide` là nội dung `HUONG-DAN.md` | `Attempt.Grade` |
| GET | `/api/admin/essay-grading/{examId}/package?status=&part=` → file zip của một phần, `part` từ 1 (D-95, `02` mục 2.3a). Hết bài hoặc phần không còn → 422 `GRADING_PACKAGE_EMPTY` | `Attempt.Grade` |
| POST | `/api/admin/essay-grading/{examId}/import/preview` `{ files: [{ name, content }], imageNames: [] }` → `{ rows: [{ code, status, fileName, line, item, score, comment, gradedImages: [{ name, page }], errors, warnings }], unmatchedImages, ignoredFiles }` (D-95). **Không ghi dữ liệu**, chỉ nhận chữ và tên ảnh. `status`: `READY`, `ALREADY_GRADED`, `EMPTY`, `ERROR`. `item` (null khi không xác định được bài) có học sinh, `maxScore`, `currentScore`, `currentGradedAt`, ảnh gốc. Tối đa 50 file `.md`, tổng 1 MB, 500 bài, 1000 tên ảnh. Lỗi cả file: `GRADING_FILE_INVALID`, `GRADING_FILE_WRONG_EXAM` | `Attempt.Grade` |
| POST | `/api/admin/attempts/{attemptId}/submission-email/resend` → `{ emailStatus, queuedCount }` (D-80, `02` mục 2.4). Người đã nhận không nhận lại. Gửi lại được cho bài của mọi lớp, thư vẫn chỉ tới chủ nhiệm (D-92). Lỗi: `EMAIL_*` ở mục 4; lượt không tồn tại → 404 `ATTEMPT_NOT_FOUND` | `Attempt.Grade` |
| GET | `/api/exams/{id}/user-overrides?page=&pageSize=` (học viên đang được cấp thêm lượt, `extraAttempts > 0`, mới nhất trước) | `Exam.View` |
| PUT | `/api/exams/{id}/user-overrides/{userId}` `{ extraAttempts, note }` | `Attempt.Manage` |

**Phạm vi của `Attempt.Grade` (D-92):** mọi endpoint cần quyền này trả và nhận bài của mọi học sinh, ở cả đề tính điểm và đề luyện (D-93), không theo lớp chủ nhiệm. Thiếu quyền → 403 (`02` mục 2.3).

**Địa chỉ theo tên (D-91):** danh sách đề, `ExamDetail` và danh sách đề trong mục Phòng luyện (6.4a) có `slug` (`string?`), null khi đề chưa từng phát hành. Chỉ để đọc; không request nào nhận `slug` (`02` mục 4.9).

### 6.4a Quản lý Phòng luyện (D-49)

Mọi endpoint cần quyền `PracticeRoom.Manage` (không cần `Exam.View`); chỉ trả metadata của đề, không có câu hỏi / đáp án.

| Method + path | Ghi chú |
|---|---|
| GET `/api/practice-room/sections` | Mọi mục theo thứ tự (tối đa 100, gồm mục con): `{ id, name, description, isActive, sortOrder, examCount, rowVersion, parentId }` |
| POST `/api/practice-room/sections` `{ name, description?, isActive }` | 201; mục mới xếp cuối |
| PUT `/api/practice-room/sections/{id}` `{ name, description?, isActive, rowVersion }` | Đổi tên, mô tả, ẩn / hiện |
| DELETE `/api/practice-room/sections/{id}` | 204; không xóa đề |
| PUT `/api/practice-room/sections/order` `{ sectionIds, parentId? }` | Thứ tự mới của **mọi mục cùng cấp**: các mục gốc (`parentId` null) hoặc mọi mục con của một mục gốc; thiếu / thừa → 409 `CONCURRENCY_CONFLICT`. Mục trong danh sách có thêm `parentId`; `POST` nhận `parentId` để tạo mục con (mục cha phải là mục gốc, nếu không → 422 `PRACTICE_SECTION_PARENT_INVALID`); xóa mục còn mục con → 422 `PRACTICE_SECTION_HAS_CHILDREN`. Danh sách cho học viên (`GET /api/student/practice-room`) cũng có `parentId` |
| GET `/api/practice-room/sections/{id}/exams?keyword=&page=&pageSize=` | Đề trong mục theo thứ tự |
| GET `/api/practice-room/sections/{id}/candidates?keyword=&kind=&status=&categoryId=&hideAdded=&unplaced=&page=&pageSize=` | Đề đã publish để chọn, mới tạo trước |
| POST `/api/practice-room/sections/{id}/exams` `{ examIds }` | 1–100 đề, xếp lên đầu mục (D-87), đề đã có thì bỏ qua → `{ changed, examCount }` |
| POST `/api/practice-room/sections/{id}/exams/remove` `{ examIds }` | 1–100 đề → `{ changed, examCount }` |
| PUT `/api/practice-room/sections/{id}/exams/{examId}/position` `{ position }` | Vị trí từ 1 (ngoài khoảng thì về đầu / cuối); 204 |

Mỗi dòng đề: `{ examId, code, name, kind, status, accessMode, assignmentCount, categoryName, startAt, endAt, added, position, otherSections[] }`.

### 6.5 Câu hỏi trong version (chỉ khi version là DRAFT)
| Method | Route | Quyền |
|---|---|---|
| GET | `/api/exams/{id}/versions/{versionId}/questions` (kèm cờ `sourceChanged`) | `Exam.View` |
| POST | `/api/exams/{id}/versions/{versionId}/questions` `{ questionIds: [...], score? }` **hoặc** `{ items: [{ questionId, score? }] }` (điểm từng câu, giữ thứ tự gửi lên), tối đa 500 câu. Không có `score` = chưa có điểm (D-82). Lỗi 400: `SCORE_INVALID` (`score` hoặc `items[i].score`), `QUESTION_IDS_REQUIRED` khi rỗng cả hai, `VALIDATION_FAILED` khi gửi cả hai dạng hoặc `items` trùng câu | `Exam.Update` |
| PATCH | `/api/exams/{id}/versions/{versionId}/questions/{examQuestionId}` `{ score }` (0,01–100, tối đa 2 chữ số thập phân; sai → 422 `INVALID_EXAM`) | `Exam.Update` |
| PUT | `/api/exams/{id}/versions/{versionId}/scores` `{ questions?: [{ examQuestionId, score }], poolRules?: [{ poolRuleId, scorePerQuestion }] }` → `VersionDetail` (cân đối điểm, D-82). Lưu tất cả hoặc không; câu / quy tắc không gửi thì giữ nguyên; đổi điểm quy tắc thì mọi câu ứng viên đổi theo. 400 `SCORE_INVALID` (trường `questions[i].score`, `poolRules[i].scorePerQuestion`); 400 `VALIDATION_FAILED` khi rỗng cả hai, trùng, không thuộc phiên bản, hoặc là câu ứng viên của pool; 409 `VERSION_IMMUTABLE` khi đã publish; 409 `CONCURRENCY_CONFLICT` chỉ khi hai request chạy chồng nhau. Body không có `rowVersion`: lưu từ trang mở trước khi người khác lưu thì ghi đè, không báo | `Exam.Update` |
| DELETE | `/api/exams/{id}/versions/{versionId}/questions/{examQuestionId}` | `Exam.Update` |
| PUT | `/api/exams/{id}/versions/{versionId}/questions/order` `{ examQuestionIds: [...] }` (thứ tự đầy đủ) | `Exam.Update` |
| POST | `/api/exams/{id}/versions/{versionId}/questions/sync` `{ examQuestionIds?: [...] }` (đồng bộ từ ngân hàng) | `Exam.Update` |

`VersionDetail` có `missingScoreCount`: số câu cố định chưa có điểm (câu có `score = 0`; không tính câu tự luận của phiên bản `NONE`). `validate` và `publish` báo các câu này bằng một lỗi `SCORE_MISSING`, trường `questions`.

**Nhóm biến thể trong đề (D-106, `02` mục 4.8):** câu của `VersionDetail` có `variantGroupId` (bản chụp). Quy tắc pool có `distinctCandidateCount` (số câu khác nhóm còn dùng được, đã trừ nhóm của câu cố định) và `variantGroupsChanged` (chỉ ở bản nháp: nhóm trong kho đã khác bản chụp). `poolVariantShortage` là số câu còn thiếu khi xếp mọi quy tắc cùng lúc, không gồm phần thiếu câu ứng viên. `validate` và `publish` báo `POOL_VARIANT_SHORTAGE`, trường `poolRules[<id>]` hoặc `poolRules`. Không trường nào trong số này có ở DTO của học viên.

`{examQuestionId}` là Id của dòng `ExamQuestions`, **không phải** Id câu hỏi trong ngân hàng.

### 6.6 Sửa đáp án / chấm lại (D-11)
| Method | Route | Quyền |
|---|---|---|
| POST | `/api/exams/{id}/versions/{versionId}/questions/{examQuestionId}/answer-key` `{ correctOptionCodes? , acceptedAnswers?, correctAnswerNumber?, numericTolerance?, reason }` | `Exam.Regrade` |
| POST | `/api/exams/{id}/versions/{versionId}/questions/{examQuestionId}/void` `{ reason }` | `Exam.Regrade` |
| GET | `/api/exams/{id}/answer-key-corrections` | `Exam.View` |

Response: số lượt đã chấm lại, và số học viên có điểm hoặc trạng thái đạt/không đạt thay đổi. Câu đã hủy → 422 `INVALID_STATE_TRANSITION` khi hủy lần nữa.

### 6.7 Học viên
| Method | Route | Quyền |
|---|---|---|
| GET | `/api/student/categories` (chuyên đề đang hoạt động, tối đa 100, để lọc đề / video) | Student |
| GET | `/api/student/classes` (lớp đang hoạt động của tôi, D-28) | Student |
| GET | `/api/student/attendance/classes/{classId}/history?month=yyyy-MM` (điểm danh + điểm BTVN tháng của chính tôi, thứ hạng ĐTB trong lớp; lớp tôi không học → 404; không trả SĐT phụ huynh). Là trang mặc định của học viên sau khi đăng nhập | Student |
| GET | `/api/student/category-scores` (bảng điểm theo chuyên đề ở trang "Thông tin": mỗi đề một điểm chính thức, chỉ điểm được phép xem, bỏ lượt hủy / còn chờ chấm) → `[{ categoryId, categoryName, parentName, examCount, averagePercentage, bestPercentage }]` (`categoryId` null = đề chưa gắn chuyên đề) | Student |
| GET | `/api/student/practice-room` (các mục Phòng luyện đang hiện, theo thứ tự, D-49; `examCount` chỉ đếm đề học viên thấy được; `doneCount` = số đề trong đó học viên đã nộp ít nhất một lượt, D-75) → `[{ id, name, description, examCount, parentId, doneCount }]` | Student |
| GET | `/api/student/exams` (`classroomId` tùy chọn: chỉ đề gán cho lớp đó, học viên phải thuộc lớp; `sectionId` tùy chọn: đề trong mục Phòng luyện đang hiện, theo thứ tự của mục; `inPracticeRoom=true`: đề nằm trong ít nhất một mục đang hiện; `kind=GRADED\|PRACTICE`; `assigned=true`: mọi đề chấm điểm cộng đề luyện được gán cho học viên (D-86); `keyword` tìm theo mã, tên đề và tên chuyên đề; luôn chỉ trong số đề học viên được thấy). Mỗi đề có thêm `categoryName`, `officialMaxScore` (null khi `officialScore` bị ẩn), `assignedByName`, `assignedAt` (chỉ từ dòng gán áp dụng cho học viên, lấy dòng mới nhất, D-86); `latestAttemptId` tính cả lượt hệ thống tự nộp. Thứ tự: giờ mở mới nhất trước, rồi tên, rồi `id` nên chia trang không trùng, không sót (D-76) | Student |
| GET | `/api/student/exams/{examId}` (`endAt` ở đây và ở danh sách là giờ đóng của **chính học viên đó**, D-78). Có `slug` (null nếu đề không có địa chỉ theo tên) | Student |
| GET | `/api/student/exams/by-slug/{slug}` → như `GET /api/student/exams/{examId}`, tra theo địa chỉ theo tên, không phân biệt hoa / thường (D-91). Slug không tồn tại, quá dài hoặc có ký tự lạ, đề nháp, đề không được làm: cùng một 404 `EXAM_NOT_FOUND` | Student |
| POST | `/api/student/exams/{examId}/start` (chỉ nhận mã đề, không nhận slug) | Student |
| GET | `/api/student/attempts/{attemptId}` | Student (chủ sở hữu) |
| PUT | `/api/student/attempts/{attemptId}/answers` | Student (chủ sở hữu) |
| POST | `/api/student/attempts/{attemptId}/events` | Student (chủ sở hữu) |
| POST | `/api/student/attempts/{attemptId}/questions/{questionId}/images` (multipart `file`; JPEG / PNG ≤ 10 MB, D-80) → 201, danh sách ảnh của câu `[{ id, url, sizeBytes, order }]`. Thân request quá 10 MB + 64 KB bị chặn trước khi tới service: 400 `INVALID_VALUE` (qua Nginx quá 11 MB: 413). Lỗi: `TOO_MANY_ANSWER_IMAGES`, `MEDIA_*`, `INVALID_ANSWER_SHAPE` (không phải tự luận), `ATTEMPT_NOT_IN_PROGRESS`, `ATTEMPT_EXPIRED` | Student (chủ sở hữu) |
| DELETE | `/api/student/attempts/{attemptId}/questions/{questionId}/images/{imageId}` → danh sách ảnh còn lại | Student (chủ sở hữu) |
| PUT | `/api/student/attempts/{attemptId}/questions/{questionId}/images/order` `{ imageIds }` (đúng và đủ ảnh của câu) → danh sách ảnh | Student (chủ sở hữu) |
| GET | `/api/attempt-images/{id}?exp=&sig=` (ảnh bài làm; URL lấy từ `images[].url`, hạn 1–2 giờ; sai chữ ký, hết hạn → 404) | Chữ ký trong URL |
| GET | `/api/student/results/{attemptId}/submission-file` → file `.md` bài làm của mình, **không có đáp án, đúng / sai, điểm từng câu** (D-80). Lượt đang làm hoặc đã hủy → 422 `RESULT_NOT_AVAILABLE`. *Lệch chưa xử lý (12/2026):* code mới chặn lượt đang làm; lượt đã hủy vẫn tải được qua API, giao diện thì đã ẩn nút | Student (chủ sở hữu) |
| POST | `/api/student/attempts/{attemptId}/question-times` | Student (chủ sở hữu). Body `{ items: [{ questionId, seconds }] }` (1–200 câu, giây ≥ 0, cộng dồn) → `{ updated }`. Lượt đã nộp → `updated = 0`. Review / chi tiết lượt thi admin trả thêm `timeSpentSeconds`, `slowThresholdSeconds` mỗi câu (02 mục 6.8) |
| POST | `/api/student/attempts/{attemptId}/submit` | Student (chủ sở hữu) |
| GET | `/api/student/attempts/{attemptId}/result` | Student (chủ sở hữu) |
| POST | `/api/student/attempts/{attemptId}/questions/{questionId}/hint` (D-63; đề luyện, chỉ khi đang làm bài; đã nộp → 409 `ATTEMPT_NOT_IN_PROGRESS`) → `{ theoryBasis, hintsUsed, hintLimit, media }`. Lỗi: `HINT_LIMIT_REACHED` | Student (chủ sở hữu) |
| POST | `/api/student/attempts/{attemptId}/questions/{questionId}/practice` (D-64; tạo đề luyện 5 câu cùng dạng với câu sai, chỉ khi bài đang được xem lại) → `{ examId, name, questionCount, reused }`, không chứa câu hỏi hay đáp án; làm đề bằng `exams/{examId}/start`. Lỗi: `PRACTICE_NOT_AVAILABLE`, `PRACTICE_TOPIC_UNKNOWN`, `PRACTICE_NO_QUESTIONS` | Student (chủ sở hữu) |
| POST | `/api/student/attempts/{attemptId}/practice` (D-68; một đề gồm 5 câu tương tự cho mỗi câu sai của lượt thi, chỉ khi bài đang được xem lại) → `{ examId, name, questionCount, reused }`. Lỗi: `PRACTICE_NOT_AVAILABLE` (chưa được xem lại, hoặc không có câu sai), `PRACTICE_NO_QUESTIONS` | Student (chủ sở hữu) |
| GET | `/api/student/history` (phân trang; `kind`; `month=yyyy-MM`: chỉ lượt **nộp** trong tháng theo giờ Việt Nam, đề luyện lấy lượt cuối của tháng đó, sai định dạng → 400, D-76; `correctCount` / `totalQuestion` chỉ có khi `scoreVisible`, D-75) | Student |
| GET | `/api/student/classes/{classId}/month-summary?month=yyyy-MM` (D-75; thẻ "Điểm tháng" ở trang Thông tin: `monthScore`, `finalScore`, `assessmentAverage`, `homeworkAverage`, `rank`, `studentCount` của chính tôi theo bảng điểm lớp D-74, và `top` 3 lớp chỉ gồm `{ rank, fullName, monthScore }`; lớp không phải của tôi → 404, tháng sai → 400) | Student |
| GET | `/api/student/leaderboard?month=yyyy-MM` (D-75; bảng xếp hạng tháng ở Phòng luyện: top 5 trong các bạn cùng lớp đang hoạt động theo điểm TB thang 10 của các bài được xem điểm trong tháng, rồi số đề đã nộp (D-84); `me` = dòng của tôi) | Student |

**Danh sách đề của học viên** — mỗi phần tử:
```json
{ "examId": "...", "code": "CS-BASIC", "name": "C# Basic", "startAt": "...", "endAt": "...",
  "durationMinutes": 60, "questionCount": 10, "maxAttempts": 2, "usedAttempts": 1,
  "remainingAttempts": 1, "inProgressAttemptId": null, "officialScore": 8.5,
  "availability": "AVAILABLE" }
```
`availability` nhận một trong: `NOT_STARTED`, `AVAILABLE`, `IN_PROGRESS`, `NO_ATTEMPTS_LEFT`, `ENDED`, `CLOSED`.

**Start / lấy lượt thi** — DTO an toàn cho học viên:
```json
{
  "attemptId": "...", "examId": "...", "examName": "C# Basic", "attemptNumber": 1,
  "status": "IN_PROGRESS", "resumed": false,
  "startedAt": "2026-09-26T02:00:00.000Z", "expiredAt": "2026-09-26T03:00:00.000Z",
  "serverTime": "2026-09-26T02:00:00.120Z",
  "questions": [
    { "id": "<attemptQuestionId>", "order": 1, "content": "2 + 2 = ?", "contentFormat": "PLAIN",
      "type": "SINGLE_CHOICE", "answerDataType": null, "score": 1,
      "options": [ { "code": "A", "content": "3" }, { "code": "B", "content": "4" } ],
      "answer": { "selectedOptions": ["B"], "answerText": null, "isMarkedForReview": false, "clientSeq": 17 },
      "hintAvailable": true }
  ]
}
```

Đề luyện có gợi ý (D-63): response có thêm `hintLimit` (null = không giới hạn), `hintsUsed`; mỗi câu có `hintAvailable` (còn gợi ý chưa mở). Câu đã mở có `theoryBasis`.

**Tuyệt đối không có trong DTO khi lượt thi còn `IN_PROGRESS`:**
- `isCorrect` (của option hoặc câu).
- `acceptedAnswers`, `correctAnswerNumber`, `numericTolerance`.
- `explanation`.
- `theoryBasis` (D-48), trừ câu học viên đã bấm mở gợi ý ở đề luyện (D-63).
- `sourceQuestionId`, `examQuestionId`.
- Điểm đã chấm của từng câu hoặc tổng điểm.

`id` của câu là `AttemptQuestions.Id`. Câu tự luận có `images[]`; `PUT /answers` vẫn nhận `answerText` cho câu tự luận nhưng giao diện không còn ô gõ (D-89); `score` của câu tự luận là 0 khi đề không chấm tay (D-80).

**Lưu đáp án** — một câu hoặc một lô:
```json
{ "answers": [
    { "questionId": "...", "clientSeq": 18, "selectedOptions": ["A","C"], "isMarkedForReview": false },
    { "questionId": "...", "clientSeq": 19, "answerText": "3,5" }
] }
```
- Tối đa 50 phần tử mỗi request.
- Response gồm `serverTime`, `expiredAt` và kết quả từng phần tử `{ questionId, applied, clientSeq }`. `applied = false` khi `clientSeq` không mới hơn giá trị đang lưu.
- Để xóa câu trả lời: gửi `selectedOptions: []` hoặc `answerText: ""`.

**Sự kiện:** `{ "events": [ { "type": "VISIBILITY_HIDDEN", "clientTime": "..." } ] }`, tối đa 50 sự kiện mỗi request.

**Nộp bài:** body rỗng. Trả về `StudentResultDto`, đã áp dụng chính sách hiển thị (D-09):
```json
{ "attemptId": "...", "status": "SUBMITTED", "submittedAt": "...", "durationSeconds": 2710,
  "scoreVisible": true, "totalScore": 8.5, "maxScore": 10, "percentage": 85.00,
  "correctCount": 8, "totalQuestion": 10, "passed": true,
  "reviewAvailable": false, "reviewAvailableAt": "2026-09-30T10:00:00.000Z", "questions": null }
```
- Khi `scoreVisible = false`: `totalScore`, `maxScore`, `percentage`, `correctCount`, `passed` là `null`; `totalQuestion` vẫn có.
- Đề chấm tay (D-80), kể cả đề luyện (D-93): còn câu chờ chấm thì `pendingManualGrading = true`, `scoreVisible = false` và `questions` là `null`. `autoScore` / `autoMaxScore` là điểm phần tự động chấm, có ngay sau khi nộp nếu chính sách cho xem điểm.
- Khi `reviewAvailable = true`: `questions` gồm, cho từng câu, câu trả lời đã chọn, đáp án đúng, `isCorrect`, `score`, `explanation`, `theoryBasis` (D-48; luôn `null` với đề tính điểm, D-58), `manualComment` và `gradedImages`.
- `gradedImages` (D-95): `[{ id, url, sizeBytes, order }]`, `order` là số trang, chỉ gồm ảnh đang dùng; chưa có thì là mảng rỗng. Có ở `questions` của kết quả, danh sách câu chấm tay và chi tiết lượt thi của quản trị. Response khi đang làm bài không có trường này; khi còn câu chờ chấm hoặc chưa được xem lại thì `questions` là `null` nên cũng không có. URL dùng chung `GET /api/attempt-images/{id}`.

### 6.8 Admin: lượt thi, kết quả, báo cáo
| Method | Route | Quyền |
|---|---|---|
| GET | `/api/admin/exams/{examId}/attempts` (lọc `status`, `userId`, `keyword`; mỗi dòng có `emailStatus`, `emailErrorCode` của email bài nộp, null = chưa có, D-80. `emailStatus`: `PENDING`, `SENDING`, `SENT`, `FAILED`, `SKIPPED`; nhãn của các mã lỗi ở `i18n/vi.json`, khối `submissionEmail.reason`) | `Attempt.View` |
| GET | `/api/admin/exams/{examId}/results` (`official=true` chỉ lấy điểm chính thức; lượt còn câu tự luận chờ chấm chưa phải điểm chính thức, D-80; mỗi dòng có `pendingManualCount`) | `Result.View` |
| GET | `/api/admin/exams/{examId}/results/export?official=` → file `.xlsx` | `Result.Export` |
| GET | `/api/admin/exams/{examId}/results/matrix?versionId=&sortBy=totalScore\|userName&sortDir=&page=&pageSize=` → `{ versionId, versionNumber, versions: [{ versionId, versionNumber, resultCount }], questions: [{ examQuestionId, order, type, isVoided, contentPreview, attemptCount, correctCount, averageTimeSeconds }], rows: Paged<{ attemptId, userId, userName, fullName, attemptNumber, submittedAt, durationSeconds, totalScore, maxScore, cells }> }` (D-76). Bảng học sinh × câu của các lượt **chính thức**. Không gửi `versionId` thì lấy phiên bản đang phát hành, không có thì phiên bản mới nhất không phải nháp; mặc định điểm cao trước. `cells` cùng thứ tự `questions`, mỗi ô `{ state: CORRECT\|WRONG\|BLANK\|ESSAY, timeSpentSeconds, score }`, null = lượt không có câu đó. `score` chỉ có ở câu tự luận của đề chấm tay; câu tự luận được một phần điểm là `ESSAY` (D-80). `correctCount` là null với câu đã hủy và câu tự luận của đề không chấm tay. Tổng theo câu tính trên mọi lượt, không chỉ trang đang xem. `sortBy` khác → 400 `SORT_INVALID`; phiên bản không thuộc đề → 404 | `Result.View` |
| GET | `/api/admin/attempts/{attemptId}` (chi tiết, đáp án, sự kiện; mỗi câu có `questionOrder` = thứ tự gốc trong phiên bản, `order` = thứ tự trong lượt thi; câu tự luận có `images[]`, `manualScore`, `manualComment`, D-80) | `Attempt.View` |
| POST | `/api/admin/attempts/{attemptId}/extend` `{ minutes, reason }` | `Attempt.Manage` |
| POST | `/api/admin/attempts/{attemptId}/force-submit` `{ reason }` | `Attempt.Manage` |
| POST | `/api/admin/attempts/{attemptId}/cancel` `{ reason }` | `Attempt.Manage` |
| GET | `/api/admin/dashboard` | `Report.View` |
| GET | `/api/admin/reports/question-statistics?examId=&versionId=` | `Report.View` |
| GET | `/api/admin/audit-logs` (lọc `userId`, `action`, `entityName`, `entityId`, `from`, `to`) | `Audit.View` |

**Thống kê câu hỏi** (MVP): số lượt trả lời, số đúng, số sai, số bỏ trống, tỉ lệ đúng, điểm trung bình, và phân bố lựa chọn đối với câu trắc nghiệm.

### 6.8a Kho video bài giảng
| Method | Route | Quyền |
|---|---|---|
| GET | `/api/videos` (lọc `categoryId`, `classroomId`, `keyword`, `isActive`) | `Video.View` |
| GET | `/api/videos/{id}` | `Video.View` |
| POST | `/api/videos` `{ title, videoUrl, documentUrl?, homeworkUrl?, practiceExamIds?, description?, categoryId?, classroomIds?, durationMinutes?, displayOrder }` (`classroomIds` rỗng = bài chung; tối đa 200; lớp không tồn tại → 400 `CLASSROOM_NOT_FOUND`) | `Video.Manage` |
| GET | `/api/videos/import/template` → file .xlsx mẫu (sheet Video, HuongDan, Lop, ChuyenDe, DeLuyen) (D-44) | `Video.Manage` |
| POST | `/api/videos/import?dryRun=` multipart `file` (.xlsx ≤ 5 MB, ≤ 200 dòng) → `{ dryRun, imported, totalRows, validRows, importedCount, rows: [{ rowNumber, title, videoUrl, categoryName, classes, practiceExamNames, issues }] }` (D-44). Có dòng lỗi thì không thêm video nào | `Video.Manage` |
| PUT | `/api/videos/{id}` `{ …như POST, isActive, rowVersion }` | `Video.Manage` |
| PATCH | `/api/videos/{id}/status` `{ isActive }` | `Video.Manage` |
| GET | `/api/videos/youtube-info?url=` → `YoutubeVideoInfo { videoId, title, authorName, thumbnailUrl }`: server hỏi YouTube oEmbed (chỉ dựng URL từ mã video 11 ký tự, nhớ 1 giờ, timeout 5 giây) để tự điền tiêu đề. Không phải link YouTube → 400 `INVALID_YOUTUBE_URL`; video riêng tư / đã xoá / không kết nối được YouTube → 422 `YOUTUBE_INFO_UNAVAILABLE` | `Video.Manage` |
| DELETE | `/api/videos/{id}` | `Video.Manage` |
| GET | `/api/student/videos` (bài đang bật: bài chung + bài gắn với bất kỳ lớp đang hoạt động nào học viên tham gia; lọc `keyword`, `categoryId`, `classroomId`, `month=yyyy-MM` theo ngày tạo bài giờ Việt Nam, sai định dạng thì bỏ qua — D-75; `/api/videos` cũng nhận `month`) | Học viên |
| GET | `/api/student/videos/{id}` (một bài giảng, cho trang xem toàn màn hình; bài đã tắt, của lớp khác hoặc của lớp đã ngừng hoạt động → 404 `VIDEO_NOT_FOUND`) | Học viên |
| POST | `/api/student/videos/{id}/practice` body `{ examId, restart }` → `{ examId, examCode, examName, alreadyAttempted, attemptCount, ready }`: "Luyện đề" ở video (D-38). `ready = false` + `alreadyAttempted` = hỏi làm lại; `restart = true` hủy lượt cũ của chính học viên. Đề không gắn với video này → 404 `PRACTICE_EXAM_NOT_SET`; đề chưa mở → 422 `PRACTICE_EXAM_NOT_OPEN` | Học viên |

`VideoLessonDto { id, title, videoUrl, documentUrl, youtubeVideoId, thumbnailUrl, description, categoryId, categoryName,
classrooms: [{ id, code, name }], durationMinutes, displayOrder, isActive, createdAt, updatedAt, rowVersion, practiceExams: [{ id, code, name }], homeworkUrl }`
(`classrooms` rỗng = bài chung). Lọc `classroomId` trả các bài có gắn lớp đó.
`documentUrl` (tài liệu PDF đi kèm, không bắt buộc) phải là link `https://drive.google.com` / `https://docs.google.com`,
sai → 400 `INVALID_DOCUMENT_URL`; gửi rỗng là bỏ tài liệu.
`homeworkUrl` (bài tập về nhà, D-39) cùng quy tắc link, sai → 400 `INVALID_HOMEWORK_URL`; gửi rỗng là gỡ bài tập. Đây chỉ là link để học viên mở xem: không có endpoint nộp hay chấm bài tập về nhà.

### 6.8b Điểm danh & BTVN (D-31)

Mọi route cần `Attendance.Take`; lớp không do mình chủ nhiệm (và không có `Attendance.ManageAll`) → 404 `CLASSROOM_NOT_FOUND`. `{date}` dạng `yyyy-MM-dd`.

| Method | Route | Ghi chú |
|---|---|---|
| GET | `/api/attendance/classes?keyword=` | Lớp đang hoạt động được điểm danh (tối đa 100): `{ id, code, name, schoolYear, isActive, studentCount, homeroomTeacherName }` |
| GET | `/api/attendance/classes/{classId}/sessions/{date}` | `AttendanceSessionDto { classroomId, classroomCode, classroomName, sessionDate, saved, topic, nextHomework, homeworkDeadline, parentNote, updatedAt, updatedByName, students: [{ studentId, userName, fullName, parentName, parentPhone, status, homeworkStatus, homeworkScore, note, inClass, studentPhone, level, assessmentScore, needsAttention }], levelComments: [5 phần tử, loại 1..5], combinesComments }`. `combinesComments` = buổi in cả nhận xét riêng lẫn nhận xét nhóm (D-77). Ngày tương lai → 400 |
| PUT | `/api/attendance/classes/{classId}/sessions/{date}` `{ topic, nextHomework, homeworkDeadline, parentNote, levelComments?, records: [{ studentId, status, homeworkStatus, homeworkScore, note, level, assessmentScore }] }` | Lưu tự động: `topic` / `nextHomework` / `homeworkDeadline` (≤ 200 ký tự, 400 `DEADLINE_TOO_LONG`) / `parentNote` (≤ 1000, 400 `PARENT_NOTE_TOO_LONG`) luôn ghi; `levelComments` (đúng 5 phần tử, mỗi cái ≤ 5000 ký tự; `note` cũng ≤ 5000) bỏ qua = giữ nguyên (400 `LEVEL_COMMENTS_INVALID` khi sai số phần tử, `LEVEL_COMMENT_TOO_LONG` khi quá dài); `level` 1–5 hoặc null (400 `LEVEL_INVALID`); `records` chỉ cần học sinh vừa đổi (≤ 500). → `{ updatedAt, savedRecords }`. Điểm sai → 400 `SCORE_INVALID`; học sinh không thuộc lớp → 400 (`records`) |
| POST | `/api/attendance/classes/{classId}/sessions/{date}/reset` | Làm mới buổi → `AttendanceSessionDto` |
| GET | `/api/attendance/classes/{classId}/sessions/{date}/export` | File .xlsx (buổi + tổng hợp tháng) |
| PUT | `/api/attendance/classes/{classId}/students/{studentId}/contact` `{ fullName?, studentPhone, parentName, parentPhone }` | → `{ studentId, parentName, parentPhone, studentPhone, fullName }`; `fullName` (bỏ qua = giữ nguyên): giáo viên của lớp / quản trị đổi họ tên học sinh, rỗng → 400 `FULLNAME_REQUIRED`, ghi audit `USER_UPDATED`. Học sinh không có API tự đổi họ tên (chỉ `PUT /api/users/{id}` cần `User.Update`). SĐT sai → 400 `PHONE_INVALID`; học sinh không trong lớp / lớp không phụ trách → 404 |
| GET | `/api/attendance/classes/{classId}/students/{studentId}/history?month=yyyy-MM` | `{ studentId, userName, fullName, parentName, parentPhone, classroomName, year, month, averageScore, classRank, rankedCount, items: [{ sessionDate, topic, status, homeworkStatus, homeworkScore, note, assessmentScore }] }`. `note` là nhận xét đã ghép theo D-77: buổi mới gồm nhận xét riêng và nhận xét nhóm, mỗi phần một dòng |
| GET | `/api/attendance/classes/{classId}/homework-report?month=yyyy-MM` | `HomeworkReportDto { classroomId, classroomCode, classroomName, teacherName, teacherUserName, year, month, classAverage, sessions[{ sessionDate, topic }], students[{ userId, userName, fullName, parentName, parentPhone, rank, scores[] (thẳng hàng với sessions, null = KP), submittedCount, totalHomework, homeworkAverage, finalScore, total, grade (EXCELLENT / GOOD / PASS / WEAK / PENDING) }] }`, xếp `total` cao → thấp (`02` mục 5.2c) |
| PUT | `/api/attendance/classes/{classId}/homework-report/{year}/{month}/students/{studentId}` `{ finalScore }` | 0–10, tối đa 2 chữ số thập phân; null = xóa → `HomeworkReportDto` (cả bảng, đã tính lại hạng); học viên không thuộc lớp → 404 |
| GET | `/api/attendance/classes/{classId}/homework-report/export?month=yyyy-MM` | File `.xlsx` (sheet "Tổng hợp") |
| GET | `/api/attendance/classes/{classId}/gradebook?month=yyyy-MM` | `ClassGradebookDto { classroomId, classroomCode, classroomName, year, month, sessions: [{ sessionDate, topic }], students: [{ userId, userName, fullName, order, cells: [{ status, assessmentScore, homeworkScore } \| null], sessionAverage, finalScore, monthScore, rank, absences }], classAverage }`. Bảng điểm lớp theo tháng (D-74, `02` mục 5.2d). KT tháng sửa qua `PUT …/homework-report/{year}/{month}/students/{studentId}` |

`homeworkScore` chỉ đến từ request lưu buổi này; không endpoint nào ghi nó từ lượt thi hay đề luyện. `nextHomework` chỉ có trong `AttendanceSessionDto`, không có trong lịch sử học sinh và mọi API học viên (`02` mục 5.2).

### 6.8b2 Gửi tin Zalo cho phụ huynh (D-45)

Mọi route cần `Zalo.Send`; lớp không do mình chủ nhiệm (và không có `Attendance.ManageAll`) → 404 `CLASSROOM_NOT_FOUND`. Gửi thật là bất đồng bộ: tạo đợt chỉ đưa tin vào hàng đợi, job nền gửi dần.

`ZaloBroadcastRequest { kind: DAILY_REPORT | ANNOUNCEMENT, sessionDate?: yyyy-MM-dd (báo cáo), content?: string (thông báo, ≤ 200 ký tự), deadline?, attention? (≤ 200), studentIds?: uuid[] (trống = cả lớp), force?: bool }`.

| Method | Route | Mô tả |
|---|---|---|
| GET | `/api/zalo/status` | `{ enabled, provider, sandboxMode, missingTemplates: [] }` — `enabled = false` khi `Zalo:Provider = Disabled` |
| POST | `/api/zalo/classes/{classId}/preview` `ZaloBroadcastRequest` | `{ kind, sendableCount, alreadySent, recipients: [{ studentId, studentName, parentName, parentPhone, skipReason, data }] }`; `data` là các tham số điền mẫu (null nếu bị bỏ qua); `skipReason`: `NO_PHONE` / `INVALID_PHONE` / `NOT_MARKED` / `DUPLICATE_PHONE` / `NOT_SELECTED`. Buổi chưa điểm danh → danh sách rỗng |
| POST | `/api/zalo/classes/{classId}/broadcasts` `ZaloBroadcastRequest` | **201** `{ broadcast, skipped: [...] }`; `broadcast = { id, kind, sessionDate, content, createdAt, createdByName, total, pending, sent, failed, cancelled }`. Lỗi: 400 (thiếu `sessionDate` / `content`, quá dài); 409 `ZALO_ALREADY_SENT` (báo cáo buổi này đã gửi, trừ khi `force = true`); 422 `ZALO_NOT_CONFIGURED` (provider tắt hoặc thiếu mẫu ZNS), 422 `ZALO_NO_RECIPIENTS` |
| GET | `/api/zalo/classes/{classId}/broadcasts` | 30 đợt gần nhất của lớp, mới nhất trước: `[broadcast]` |
| GET | `/api/zalo/classes/{classId}/broadcasts/{id}` | `{ broadcast, messages: [{ id, studentId, studentName, recipientName, phone, status, attempts, sentAt, errorCode, errorMessage }] }`; đợt không thuộc lớp → 404 |
| POST | `/api/zalo/classes/{classId}/broadcasts/{id}/retry` | Đưa các tin `FAILED` về `PENDING` → `broadcast`; không có tin lỗi → 422 `ZALO_NO_RECIPIENTS` |
| POST | `/api/zalo/classes/{classId}/broadcasts/{id}/cancel` | Hủy các tin `PENDING` → `broadcast`; không còn tin chờ → 422 `ZALO_NO_RECIPIENTS`; job vừa nhận tin lúc đó → 409 |

### 6.8c Câu hỏi bị báo lỗi (D-46)

Học viên (policy `StudentOnly`; lượt của người khác → 404 `ATTEMPT_NOT_FOUND`):

| Method | Route | Ghi chú |
|---|---|---|
| GET | `/api/student/attempts/{attemptId}/question-reports` | `[{ id, questionOrder, reason, note, status, createdAt, resolutionNote }]` — các câu mình đã báo trong lượt |
| POST | `/api/student/attempts/{attemptId}/question-reports` `{ questionOrder, reason, note? }` | 200 báo lỗi (tạo mới hoặc cập nhật nếu còn `OPEN`). 422 `QUESTION_REPORT_NOT_ALLOWED` (chưa nộp / đã hủy), 422 `QUESTION_REPORT_CLOSED` (đã xử lý), 400 `QUESTION_ORDER_INVALID` / `NOTE_REQUIRED` (lý do `OTHER` không có mô tả) / `NOTE_TOO_LONG` |

Người xử lý (quyền `QuestionReport.Manage`):

| Method | Route | Ghi chú |
|---|---|---|
| GET | `/api/question-reports?status=&examId=&keyword=&page=&pageSize=` | Phân trang, **mỗi dòng một câu** trong snapshot đề: `{ examQuestionId, examId, examVersionId, examCode, examName, versionNumber, questionOrder, contentPreview, questionType, sourceQuestionId, isVoided, reportCount, openCount, lastReportedAt, reasons[], resolvedCount }`. `resolvedCount` = số báo lỗi đã kết luận "Đã sửa" (hết chờ mà bằng 0 thì câu không lỗi). `status` lọc theo báo lỗi ở trạng thái đó; sắp theo số lượt báo giảm dần |
| GET | `/api/question-reports/open-count` | Số câu có báo lỗi `OPEN` (huy hiệu trên menu) |
| GET | `/api/question-reports/{examQuestionId}` | `{ summary, content, contentFormat, answerDataType, score, options: [{ code, content, isCorrect }], acceptedAnswers, correctAnswerNumber, explanation, theoryBasis, reports: [{ id, attemptId, userId, userName, fullName, questionOrder, reason, note, status, createdAt, resolvedAt, resolvedByName, resolutionNote }], media }`. Có đáp án: chỉ cho người có quyền |
| POST | `/api/question-reports/{examQuestionId}/resolve` `{ status: RESOLVED \| REJECTED \| OPEN, note? }` | `{ changed }`. RESOLVED / REJECTED đóng mọi báo lỗi `OPEN` của câu; `OPEN` mở lại các báo lỗi đã đóng. Không đổi đề hay điểm (sửa đáp án / hủy câu ở mục 6.6) |

### 6.8d Chấm công, lương giáo viên, thời khóa biểu (D-57)

| Method | Route | Quyền / ghi chú |
|---|---|---|
| GET | `/api/payroll/lock` | `Payroll.Manage` hoặc `Accounting.Manage` (D-85) → `{ hasPassword }` (D-67) |
| POST | `/api/payroll/lock/setup` `{ loginPassword, newPassword }` | `Payroll.Manage` hoặc `Accounting.Manage` → `{ token, expiresAt }`. Lỗi: `INVALID_CURRENT_PASSWORD`, `PAYROLL_PASSWORD_ALREADY_SET` (422), `PAYROLL_PASSWORD_SAME_AS_LOGIN` (400) |
| POST | `/api/payroll/lock/unlock` `{ password }` | `Payroll.Manage` hoặc `Accounting.Manage` → `{ token, expiresAt }`. 422 `PAYROLL_PASSWORD_INCORRECT` / `PAYROLL_PASSWORD_LOCKED_OUT` / `PAYROLL_PASSWORD_NOT_SET` |
| PUT | `/api/payroll/lock/password` `{ currentPassword, newPassword }` | `Payroll.Manage` hoặc `Accounting.Manage` → token mới; token cũ hết hiệu lực |
| GET / DELETE | `/api/payroll/lock/users`, `/api/payroll/lock/users/{userId}` | `Payroll.Manage` + đã mở khóa: người khác đã đặt mật khẩu cấp 2 / đặt lại cho người quên (không tự đặt lại được → 404) |
| GET | `/api/payroll/months/{year}/{month}` | `Payroll.Manage` → `{ year, month, days, teachers: [{ id, userName, fullName, roles, isActive, mainRate, tcRate, title, note, hasCustomRate, baseSalary }], cells: [{ teacherId, date, sheet, value }], adjustments: [{ teacherId, substituteShifts, bonus, note }], defaults }` |
| PUT | `/api/payroll/months/{year}/{month}/cells` `{ cells: [{ teacherId, date, sheet, value }] }` (≤ 2000; `value` trống = xóa ô) | `Payroll.Manage` → `{ saved, cells }` (đã chuẩn hóa). 400 `VALUE_INVALID` / `DATE_OUT_OF_PERIOD` / `TEACHER_INVALID` / `SHEET_INVALID` |
| PUT | `/api/payroll/months/{year}/{month}/teachers/{teacherId}` `{ substituteShifts, bonus, note }` | `Payroll.Manage` |
| DELETE | `/api/payroll/months/{year}/{month}` | `Payroll.Manage`: xóa chấm công + dạy thay + thưởng của tháng → số dòng đã xóa |
| GET | `/api/payroll/months/{year}/{month}/summary` | `Payroll.Manage` → `{ rows: [Payslip], totalMainShifts, totalTcShifts, totalSubstituteShifts, totalPayroll }` |
| GET | `/api/payroll/months/{year}/{month}/export` | `Payroll.Manage`: file .xlsx (Tổng hợp + 3 sheet chấm công) |
| PUT | `/api/payroll/rates/{teacherId}` `{ mainRate, tcRate, baseSalary, title, note }` (`baseSalary` = lương cứng / tháng, 0 – 100.000.000; không gửi = 0) | `Payroll.Manage` |
| PUT | `/api/payroll/defaults` `{ mainRate, tcRate, applyToAll }` | `Payroll.Manage` |
| GET | `/api/payroll/me/{year}/{month}` | Đăng nhập; chỉ giáo viên / trợ giảng (khác → 403) → `{ payslip, days: [{ date, thcs, thpt, tc }], canEdit }`; `canEdit` = có vai trò Trợ giảng |
| PUT | `/api/payroll/me/{year}/{month}/cells` | Chỉ trợ giảng (khác → 403). `{ cells: [{ date, sheet, value }] }`, luật giá trị như `/months/.../cells`; luôn ghi vào dòng của chính người đăng nhập (`teacherId` gửi lên bị bỏ qua) |
| PUT | `/api/payroll/me/{year}/{month}/note` | Chỉ trợ giảng (khác → 403). `{ note }` (≤ 500 ký tự) → ghi chú tháng của mình; giữ nguyên dạy thay / thưởng → `TimesheetAdjustmentDto` |
| GET | `/api/timetable?week=yyyy-MM-dd`, `/api/timetable/staff` | `Timetable.Manage` → `{ weekStart, shifts, slots, layout }` của tuần chứa `week` (mặc định tuần hiện tại, múi giờ nghiệp vụ); danh sách giáo viên / trợ giảng |
| POST / PUT / DELETE | `/api/timetable/slots`, `/api/timetable/slots/{id}` | `Timetable.Manage`; body có `weekStart` (Thứ 2, sai → 400 `WEEK_INVALID`), kiểm trùng trong cùng tuần. 409 `ROOM_CONFLICT` / `STAFF_CONFLICT`; 400 `STAFF_DUPLICATE` / `STAFF_INVALID` / `STAFF_ROLE_INVALID` (đứng lớp phải là Giáo viên, trợ giảng phải là Trợ giảng) / `SHIFT_INVALID` |
| PUT | `/api/timetable/shifts` `{ shifts: [{ code, label, time }] }` | `Timetable.Manage`; 0–10 khung giờ; `?fromWeek=`: khung bị bỏ thì các lớp xếp vào khung đó từ tuần `fromWeek` trở đi bị xóa (không truyền = mọi tuần) |
| PUT | `/api/timetable/layout` `{ days, thcsRooms, thptRooms }` | `Timetable.Manage`; `?fromWeek=`: thứ / phòng bị bỏ thì các lớp ở đó từ tuần `fromWeek` trở đi bị xóa. `GET /api/timetable` trả thêm `layout` |
| DELETE | `/api/timetable/slots?week=…&level=THCS` | `Timetable.Manage`; xóa hết lớp đã xếp của khối trong tuần (không truyền `level` = mọi khối), trả số lớp đã xóa |
| POST | `/api/timetable/copy-week` `{ fromWeek, toWeek, level }` | `Timetable.Manage`; chép lịch khối từ tuần này sang tuần kia, thay lịch khối đó ở tuần đích, trả số lớp đã chép. 400 `WEEK_INVALID` / `WEEK_SAME` / `WEEK_EMPTY`; 409 `COPY_CONFLICT` |
| GET | `/api/timetable/me` | `?week=`; đăng nhập: các ca mình đứng lớp / trợ giảng |

`POST /api/timetable/start-week?week=` (`Timetable.Manage`, D-88): tuần này / tuần sau còn trống thì chép lịch tuần gần nhất, trả về số lớp đã chép (0 = không làm gì). Tuần đã xóa lịch, kể cả hết lớp do bỏ thứ, phòng hoặc khung giờ, thì trả 0.

Mọi endpoint `Payroll.Manage` ở bảng trên (trừ `/lock`, `/lock/setup`, `/lock/unlock`, `/lock/password`) đòi header `X-Payroll-Unlock: <token>`; thiếu, hết hạn (30 phút) hoặc mật khẩu đã đổi → 403 `PAYROLL_LOCKED` (D-67). `/me` không cần.

`Payslip = { teacherId, userName, fullName, title, thcsShifts, thptShifts, substituteShifts, tcShifts, leaveDays, mainRate, tcRate, thcsAmount, thptAmount, tcAmount, bonus, total, note, baseSalary }`.

### 6.8d2 Cần chú ý và Tổng quan theo tháng (D-73)

| Method | Endpoint | Ghi chú |
|---|---|---|
| PUT | `/api/attendance/classes/{classId}/students/{studentId}/attention` `{ flagged }` | Quyền như điểm danh (`Attendance.Take`, lớp ngoài phạm vi → 404). Buổi điểm danh trả thêm `needsAttention` cho từng học sinh |
| GET | `/api/admin/dashboard/insights?year&month` | `ReportView`. `{ activeStudents, activeClasses, totalExams, totalQuestions, watchlist: [{ studentId, fullName, userName, classroomId, classCode, assessmentAverage, homeworkAverage, monthlyScore, absences, sessions, flaggedAt }], topByClass: [{ classroomId, classCode, top: [{ studentId, fullName, userName, average }] }], newStudents: [{ studentId, fullName, userName, classCodes, studentPhone, parentName, parentPhone, createdAt }] }`. Mặc định tháng hiện tại |

### 6.8e Kế toán: học phí và sổ thu – chi (D-72)

Mọi endpoint `/api/accounting` cần thêm header `X-Payroll-Unlock` (D-85), thiếu hoặc hết hạn → 403 `PAYROLL_LOCKED`. Bốn endpoint `/api/payroll/lock`, `lock/setup`, `lock/unlock`, `lock/password` nhận người có `Payroll.Manage` hoặc `Accounting.Manage`.

Mọi endpoint cần `Accounting.Manage`. Tháng = `year` + `month`. Số tiền là `decimal` (VNĐ, không lẻ).

| Method | Endpoint | Ghi chú |
|---|---|---|
| GET | `/api/accounting/overview?year&month` | `{ levels, summary: { due, collected, outstanding, expense, ledgerIncome, studentCount, debtorCount }, classes: [{ code, name, studentCount, paidCount, due, collected }], students: [{ id, fullName, userName, classCodes, discountLevel, fee, feeOverridden, isPaid, owedMonths, note, paidDate, method, paymentNote }], ledger: [...] }`. `note` là ghi chú chung của học viên; `paidDate`, `method`, `paymentNote` là của tháng đang xem. Học viên đang hoạt động của các lớp đang hoạt động; tổng tiền tính theo học viên (học nhiều lớp chỉ đóng một lần) |
| GET | `/api/accounting/export?year&month` | File `ke-toan-{yyyy}-{MM}.xlsx`: "Học phí theo lớp", "Học viên", "Sổ thu – chi" của tháng, cùng số với `overview`; không gồm lương (D-72). Tháng sai → 400 `PERIOD_INVALID`; có audit `ACCOUNTING_EXPORTED` (D-76) |
| GET | `/api/accounting/students/{id}/history?year&month` | `{ studentId, fullName, userName, classCodes, discountLevel, note, parentName, parentPhone, levels, months: [{ year, month, fee, feeOverride, isPaid, paidDate, method, note }] }` từ tháng 9 đến tháng đang xem |
| PUT | `/api/accounting/students/{id}/profile?year&month` `{ discountLevel 0-3, note? }` | Trả lại lịch sử |
| PATCH | `/api/accounting/students/{id}/parent` `{ parentName?, parentPhone? }` | Liên hệ phụ huynh trong `StudentContacts` (D-97) → `{ studentId, parentName, parentPhone }`. Trường không gửi hoặc `null` = **giữ nguyên**, chuỗi rỗng = xóa (khác `PUT /api/users/{id}/contact`, ở đó rỗng hoặc `null` đều là xóa). Lỗi 400: `PHONE_INVALID`, `PARENT_NAME_TOO_LONG` (> 200). Học viên không thuộc lớp đang hoạt động → 404. Không đổi gì thì không ghi; có audit `STUDENT_CONTACT_UPDATED`, SĐT chỉ còn ba số cuối |
| PUT | `/api/accounting/students/{id}/payments/{year}/{month}?viewYear&viewMonth` `{ isPaid, feeOverride?, paidDate?, method?, note? }` | Ghi thu / chưa thu và học phí sửa tay; `isPaid=false` xóa ngày thu, hình thức, giữ `note`. **Ghi đè cả bản ghi**: chỉ sửa số tiền hay trạng thái thì vẫn gửi lại `paidDate`, `method`, `paymentNote` (vào `note`) lấy từ `overview`. Trả lại lịch sử đến `viewYear/viewMonth` |
| PUT | `/api/accounting/levels` `{ level1, level2, level3 }` | 0 – 100.000.000 đ mỗi mức |
| POST | `/api/accounting/ledger` `{ date, kind: INCOME \| EXPENSE, content, amount > 0 }` | Chỉ thêm phiếu; có audit `LEDGER_ENTRY_CREATED` |

Học viên không có quyền → 403; học viên không thuộc lớp đang hoạt động nào → 404.

### 6.9 Hệ thống
| Method | Route | Quyền |
|---|---|---|
| GET | `/health/live` | — (tiến trình còn sống) |
| GET | `/health/ready` | — (kiểm tra kết nối PostgreSQL) |
| GET | `/health/alerts` | — (cảnh báo tối thiểu: `database`, `error-rate`, `attempt-backlog`, `expiration-worker`; 503 khi có lỗi; **Nginx chặn từ bên ngoài**, xem `09-van-hanh.md` mục 7.1) |
| GET | `/openapi/v1.json`, `/swagger` | Chỉ ở Development / Staging |

## 7. Ma trận phân quyền theo vai trò mặc định

Kiểm tra quyền luôn dựa trên **permission**. Bảng dưới chỉ thể hiện seed mặc định.

| Nhóm chức năng | ADMIN | STUDENT |
|---|---|---|
| Xác thực, hồ sơ, đổi mật khẩu | Có | Có |
| Người dùng / nhóm / vai trò | Có | Không |
| Danh mục / câu hỏi | Có | Không |
| Quản lý đề, version, publish, gán đề | Có | Không |
| Sửa đáp án / chấm lại | Có | Không |
| Quản lý Phòng luyện (`PracticeRoom.Manage`, D-49) | Có | Không |
| Câu hỏi bị báo lỗi (`QuestionReport.Manage`, D-46) | Có | Không |
| Chấm công & lương, thời khóa biểu (`Payroll.Manage`, `Timetable.Manage`, D-57) | Có | Không |
| Kế toán (`Accounting.Manage`, D-72) | Có | Không |
| Danh sách đề được thi, start, lưu đáp án, nộp bài | Không | Có (chỉ đề được phép) |
| Kết quả của chính mình | Không | Có (theo chính sách hiển thị) |
| Tất cả kết quả, export, thao tác trên lượt thi | Có | Không |
| Báo cáo, dashboard, audit log | Có | Không |

Vai trò `TEACHER` (seed): `Attendance.Take` — điểm danh lớp mình chủ nhiệm (D-31) — và `Zalo.Send` — gửi tin Zalo cho phụ huynh lớp đó (D-45), cả hai chỉ được cấp một lần khi permission được tạo; thêm `Attempt.Grade` — chấm tự luận của học sinh mọi lớp (D-90, D-92, cấp một lần bằng migration). ADMIN có thêm `Attendance.ManageAll`, mở rộng hai quyền đầu ra mọi lớp. Vai trò `TEACHING_ASSISTANT` (seed, D-42) không có quyền mặc định. Giáo viên và trợ giảng xem phiếu lương, lịch dạy của mình qua các endpoint `/me` (kiểm tra theo vai trò); trợ giảng còn tự chấm công và ghi chú dòng của mình.

ADMIN không thi thay học viên. Muốn thử đề thì dùng `preview`.

## 8. Quyết định / Giả định

- **(D-27) Upload ảnh cần `Question.Create`**, không cần `Question.Update`: tải ảnh là tạo nội dung mới, còn gắn ảnh vào câu hỏi vẫn phải qua quyền tạo / sửa câu hỏi.
- **(D-27) `GET /api/media/{id}` không đăng nhập mà dùng chữ ký trong URL**, vì thẻ `<img>` không gửi được access token đang giữ trong bộ nhớ (D-15). Chữ ký chỉ được sinh cho ảnh nằm trong DTO mà người gọi đã được phép xem.

- **D-13:** spec gốc lẫn lộn giữa `ApiResponse` và ProblemDetails; chốt dùng `ApiResponse` cho mọi response và thêm `traceId`.
- **Thêm 429** vào bảng status, vì spec gốc có rate limit nhưng không có mã lỗi tương ứng.
- **404 cho tài nguyên của người khác** thay vì 403, để không để lộ Id.
- **`DELETE /api/questions/{id}`** ban đầu bị bỏ (D-16), sau đó được thêm lại cùng `DELETE` chuyên đề và nhóm, có bước xác nhận `force` (D-36). `PATCH /status` vẫn là cách tắt câu hỏi mà không xóa.
- **Danh sách endpoint ở mục 6 được đối chiếu với các controller** (11/2026). Hợp đồng chi tiết của từng request / response lấy từ OpenAPI (`/openapi/v1.json`, có ở môi trường không phải Production).
- **`POST /api/exams/{id}/clone`** được chốt là clone thành đề mới. Tạo version mới dùng `POST /versions`.
- **`/api/auth/refresh-token` đổi tên thành `/api/auth/refresh`.**
- **Câu điền số gửi dạng chuỗi (`answerText`)**, không gửi JSON number, để server kiểm soát định dạng và giữ chuỗi gốc (D-12).
- **Quên mật khẩu qua email là tính năng sau MVP**; trong MVP, admin đặt lại mật khẩu cho user.
- **Giới hạn 50 phần tử mỗi batch** (câu trả lời, sự kiện) là giả định *(cần xác nhận)*.
