# 07 — Bảo mật

## 1. Yêu cầu bắt buộc

- HTTPS ở mọi môi trường ngoài máy dev; bật HSTS ở production.
- Mật khẩu và refresh token phải được băm.
- Mọi endpoint cần bảo vệ đều có `[Authorize]` kèm policy. Mặc định là **từ chối**: dùng `FallbackPolicy = RequireAuthenticatedUser`, endpoint công khai phải khai báo `[AllowAnonymous]` rõ ràng.
- Validation ở server cho mọi input.
- Không tin client về: điểm, timer, role, trạng thái nộp bài.
- Không trả đáp án đúng cho học viên trước khi chính sách cho phép.
- Không để lộ stack trace; thông báo đăng nhập sai luôn chung chung.
- Có rate limit; có audit các thao tác quan trọng.

## 2. Mật khẩu

- Băm bằng `PasswordHasher<User>` của ASP.NET Core (PBKDF2). Khi `VerifyHashedPassword` trả về `SuccessRehashNeeded` thì băm lại.
- **Cấm** dùng `SHA256(password)`, `MD5(password)`, `Base64(password)` hoặc bất kỳ cách lưu có thể đảo ngược nào.
- Chính sách mật khẩu: tối thiểu 8 ký tự, tối đa 128, không được trùng username. Không bắt buộc ký tự đặc biệt *(cần xác nhận)*.
- **Khóa tài khoản:** sai 5 lần liên tiếp thì khóa 15 phút (`AccessFailedCount`, `LockoutEnd`). Đăng nhập thành công thì reset bộ đếm.
- Admin đặt lại mật khẩu: sinh mật khẩu tạm ngẫu nhiên, bật `MustChangePassword`, đổi `SecurityStamp`, thu hồi mọi refresh token.

### 2.1 Mật khẩu cấp 2 của trang Chấm công & lương và trang Kế toán (D-67, D-85)

- Hai trang dùng chung một mật khẩu và một phiên mở khóa: nhập một lần thì vào được cả hai, nếu có quyền của trang đó. Mật khẩu cấp 2 không thay quyền `Payroll.Manage` / `Accounting.Manage`.
- Đặt, nhập và đổi mật khẩu của mình: người có `Payroll.Manage` **hoặc** `Accounting.Manage`. Đặt lại cho người khác: phải có `Payroll.Manage` và đã mở khóa.
- Mỗi người một mật khẩu riêng, băm như mật khẩu đăng nhập, khác mật khẩu đăng nhập. Đặt lần đầu phải nhập lại mật khẩu đăng nhập.
- Backend kiểm tra ở mọi endpoint lương của quản trị và mọi endpoint `/api/accounting`; thiếu hoặc hết hạn → 403 `PAYROLL_LOCKED`. Phiếu lương của mình (`/me`) và thời khóa biểu không cần. Token mở khóa là JWT audience riêng `payroll-unlock` (không thay được access token), gắn user + `Stamp` của mật khẩu, sống 30 phút.
- Sai `Auth:LockoutMaxFailedAttempts` lần thì khóa `Auth:LockoutMinutes` phút; lượt thử được đếm bằng một câu UPDATE nguyên tử.
- Đặt / đổi / đặt lại / mở khóa / nhập sai đều ghi audit (`PAYROLL_*`), không ghi mật khẩu.
- **Khóa lại ở trình duyệt:** chuyển thẳng giữa hai trang thì không khóa. Rời sang trang khác hoặc bấm nút khóa thì bỏ token sau 1 giây, để ô chấm công, học phí vừa gõ kịp tự lưu. Còn lần lưu chưa xong thì chờ lưu xong, tối đa 10 giây tính từ lúc rời trang hoặc bấm khóa. Rời trang rồi mở lại một trong hai trang trước khi khóa xong thì không phải nhập lại mật khẩu cấp 2; đã bấm nút khóa thì vẫn khóa dù mở lại trang. Thời hạn 30 phút của token ở server không đổi (`PayrollGate.tsx`).
- **Đăng xuất, hết phiên hoặc đổi người trong cùng tab:** bỏ token ngay, không chờ. Số chấm công đã gõ mà chưa gửi thì bỏ, để không ghi bằng phiên của người sau; lần lưu đã gửi đi trước đó vẫn được server xử lý cho người trước (`services/userSession.ts`, `useCellAutosave.ts`).
- **Giới hạn đã biết:** audit log của thao tác đổi đơn giá vẫn chứa số tiền (ai có quyền xem audit thì thấy); người chưa đặt mật khẩu cấp 2 thì người biết mật khẩu đăng nhập của họ đặt được.

## 3. Token (D-15)

### 3.1 Access token
- JWT ký bằng **HS256** với khóa ngẫu nhiên ≥ 256 bit, lấy từ secret store. Khi có nhiều dịch vụ cần xác minh token thì chuyển sang RS256.
- Hiệu lực **15 phút**. Claims: `sub`, `name`, `role` (chỉ để phục vụ UX), `sstamp` (SecurityStamp), `jti`.
- Kiểm tra `iss`, `aud`, `exp`, `nbf`; `ClockSkew = 30s`.
- Frontend giữ access token trong bộ nhớ.

### 3.2 Refresh token
- Là 32 byte ngẫu nhiên (`RandomNumberGenerator`), mã hóa base64url. **DB chỉ lưu SHA-256 hex.**
- Hiệu lực tối đa 7 ngày (`RefreshTokenDays`), nhưng một lần đăng nhập chỉ dùng được tối đa `SessionMaxHours` giờ (mặc định 12) kể từ lúc nhập mật khẩu: token mới khi xoay vòng giữ nguyên mốc hết hạn, không gia hạn trượt (D-34). Tích **"Ghi nhớ đăng nhập"** thì mốc đó là `RememberMeDays` ngày (mặc định 30) thay cho `SessionMaxHours` (D-108); đổi mật khẩu trong phiên này giữ nguyên mốc. Trình duyệt chỉ nhớ ô tích, không lưu mật khẩu.
- Gửi qua cookie `elearning_rt` với các thuộc tính: `HttpOnly; Secure; SameSite=Strict; Path=/api/auth`. `Secure` chỉ có khi khách vào bằng HTTPS (D-103).
- **Xoay vòng:** mỗi lần refresh thì thu hồi token cũ (`ROTATED`, ghi `ReplacedByTokenId`) và cấp token mới cùng `FamilyId`.
- **Phát hiện dùng lại:** nếu một token đã bị thu hồi mà vẫn được gửi lên, thu hồi **cả family** (`REUSE_DETECTED`), ghi audit `REFRESH_TOKEN_REUSE`, buộc đăng nhập lại.
- Thu hồi mọi token của user khi: đổi mật khẩu, admin đặt lại mật khẩu, vô hiệu hóa tài khoản, đổi vai trò.

### 3.3 CSRF
- Endpoint `/api/auth/refresh` và `/api/auth/logout` xác thực bằng cookie. Hai endpoint này được bảo vệ bằng:
  - `SameSite=Strict`.
  - Header bắt buộc `X-Requested-With: XMLHttpRequest`.
  - Kiểm tra `Origin` phải nằm trong danh sách cho phép.
- Các API còn lại xác thực bằng header `Authorization`, nên không bị CSRF.

### 3.4 Thu hồi tức thời
Mỗi request, middleware kiểm tra user từ cache 5 phút:
- `IsActive = true`.
- `sstamp` trong token trùng `SecurityStamp` hiện tại.

Nhờ đó, vô hiệu hóa tài khoản hoặc đổi quyền có hiệu lực tối đa sau 5 phút (xóa cache ngay khi đổi thì hiệu lực tức thì), thay vì phải chờ tới 15 phút.

## 4. Phân quyền (D-14)

- Mỗi permission là một policy (`[Authorize(Policy = Permissions.ExamPublish)]`), được đăng ký tự động từ danh sách hằng số.
- Permission của user được tra ở server (join `UserRoles`, `RolePermissions`) và cache bằng `IMemoryCache` 5 phút, key theo `UserId`. Xóa cache khi đổi vai trò hoặc permission.
- **Không nhét permission vào JWT**, vì token sẽ to và quyền đổi không có hiệu lực ngay.
- Frontend lấy danh sách permission từ `/api/auth/me`, chỉ để ẩn/hiện UI.
- Policy `StudentOnly`: có role `STUDENT` và tài khoản đang hoạt động.
- **Kiểm tra quyền sở hữu** (lượt thi thuộc về ai) nằm ở application service, không nằm ở attribute. Tài nguyên của người khác → 404.
- **Địa chỉ đề theo tên (D-91)** đoán được, khác mã dài, nên không được coi là bí mật: tra theo slug đi qua đúng bộ lọc quyền như tra theo mã. Slug không tồn tại, đề nháp và đề không được giao trả cùng mã lỗi, cùng thông báo. Chấp nhận: đuôi `-2` cho biết có đề khác cùng tên.
- Vai trò `TEACHER` (D-31): seed cấp `Attendance.Take` một lần khi permission được tạo; phạm vi lớp kiểm ở `AttendanceService` theo `Classrooms.HomeroomTeacherId` (lớp khác → 404). `Attempt.Grade` cũng được cấp sẵn nhưng **không** giới hạn theo lớp (D-92), xem mục 4.2. Quản lý đề của riêng giáo viên (theo `CreatedBy`) để sau; thiết kế hiện tại không cản trở việc này.

### 4.1 Danh sách permission

```text
User.View  User.Create  User.Update  User.ResetPassword  User.Anonymize
Group.View  Group.Manage
Class.View  Class.Manage
Role.View  Role.Manage  Role.Assign
Category.View  Category.Manage
Question.View  Question.Create  Question.Update
Exam.View  Exam.Create  Exam.Update  Exam.Delete  Exam.Publish  Exam.Close  Exam.Assign  Exam.Regrade
Attempt.View  Attempt.Manage  Attempt.Grade (chấm tay tự luận của học sinh mọi lớp, D-92)
Result.View  Result.Export
Report.View
Audit.View
Video.View  Video.Manage
Attendance.Take (lớp mình chủ nhiệm)  Attendance.ManageAll (mọi lớp, cần kèm Attendance.Take)
Zalo.Send (gửi tin Zalo cho phụ huynh lớp mình chủ nhiệm; Attendance.ManageAll mở rộng ra mọi lớp)
QuestionReport.Manage (xem và xử lý câu hỏi bị học sinh báo lỗi, D-46; mặc định chỉ ADMIN)
Payroll.Manage (chấm công, đơn giá, bảng lương giáo viên, D-57)  Timetable.Manage (xếp thời khóa biểu, D-57) — mặc định chỉ ADMIN; giáo viên / trợ giảng chỉ xem phiếu lương và lịch dạy của mình qua `/me`
PracticeRoom.Manage (quản lý mục và đề của Phòng luyện, D-49; mặc định chỉ ADMIN)
Accounting.Manage (kế toán: học phí và sổ thu – chi, D-72; mặc định chỉ ADMIN)
```

Nguồn chuẩn: `ELearning.Domain/Identity/Permissions.cs`. Vai trò hệ thống: `ADMIN` (mọi permission), `TEACHER` (mặc định `Attendance.Take`, `Zalo.Send` và `Attempt.Grade`), `STUDENT` (không có permission, dùng policy `StudentOnly`), `TEACHING_ASSISTANT` — Trợ giảng (D-42, không có permission mặc định, quản trị tự phân quyền).

So với spec gốc:
- Bỏ `User.Delete` và `Question.Delete` (D-16). Xóa câu hỏi hiện dùng `Question.Update`, xóa chuyên đề dùng `Category.Manage`, xóa nhóm dùng `Group.Manage` (D-36).
- Bỏ `Exam.Result`, vì tên khó hiểu; thay bằng `Result.View` và `Result.Export`.

### 4.2 Phạm vi của `Attempt.Grade` (D-92)

- Gồm bài tự luận của **mọi** học sinh, không theo lớp chủ nhiệm. Quy tắc đầy đủ: `02` mục 2.3.
- Vì quyền không còn giới hạn theo lớp, ai được cấp sẽ thấy họ tên, tên đăng nhập và ảnh bài làm của học sinh toàn hệ thống: chỉ cấp cho người thật sự chấm bài.
- Chặn bằng policy `Attempt.Grade` ở **mọi** endpoint: tổng quan, số đếm, danh sách học sinh, danh sách câu, chấm điểm (kể cả kèm ảnh), tải gói bài, xem trước file điểm, gửi lại email. Thiếu quyền → 403, kể cả khi là chủ nhiệm. Mỗi lần chấm ghi audit người chấm, điểm cũ và mới.
- Người có quyền này xem được **đáp án mẫu của câu tự luận** khi chấm, không thấy đáp án các loại câu khác. Xem cả bài làm vẫn cần `Attempt.View`.
- Khi lùi phiên bản, phạm vi của quyền này đổi theo bản đang chạy: xem `09` mục 5.6.

## 5. Rate limit

Dùng `Microsoft.AspNetCore.RateLimiting`. Request chưa đăng nhập tính theo IP, request đã đăng nhập tính theo `UserId`. Mỗi request chỉ chịu **một** dòng trong bảng: endpoint có policy riêng không tính vào `default` hay `anonymous`.

| Policy | Áp dụng | Giới hạn *(cần xác nhận)* |
|---|---|---|
| `auth-login` | `/api/auth/login`, `/register`, `/forgot-password` | 600 request / phút / IP |
| `auth-refresh` | `/api/auth/refresh` | 1200 request / phút / IP |
| `attempt-write` | lưu đáp án, sự kiện, thời gian từng câu, thêm / xóa / sắp thứ tự ảnh bài làm | 60 request / phút / user (token bucket, cho phép dồn 20) |
| `attempt-action` | start, submit, mở gợi ý, tạo đề luyện từ câu sai, "Luyện đề" ở video, báo câu hỏi lỗi | 10 request / phút / user |
| `default` | mọi endpoint khác, đã đăng nhập | 300 request / phút / user |
| `anonymous` | mọi endpoint khác khi chưa đăng nhập; `attempt-write` và `attempt-action` khi token đã hết hạn | 3000 request / phút / IP |

- Vượt giới hạn → 429 `RATE_LIMITED`, kèm `Retry-After`.
- Giới hạn theo IP phải đủ cho **cả phòng thi dùng chung một IP NAT** đăng nhập cùng lúc (chỉ tiêu 500 lượt start / 60 giây ở `01-tong-quan.md` mục 6). Nếu một điểm thi có nhiều học viên hơn sau cùng một IP, tăng cả ba mức theo IP: `RateLimits:AuthLoginPerMinute`, `RateLimits:AuthRefreshPerMinute` và `RateLimits:AnonymousPerMinute`.
- Khi chạy sau Nginx: cấu hình `ForwardedHeaders` với `KnownProxies` / `KnownNetworks` để lấy đúng IP thật. **Không** tin header `X-Forwarded-For` từ nguồn bất kỳ.
- Sau Cloudflare Tunnel (D-103): Nginx chỉ nhận IP (`CF-Connecting-IP`) và giao thức (`X-Forwarded-Proto`) của khách từ địa chỉ `TUNNEL_IP`. Server đi qua Tunnel mà chưa đặt biến này thì mọi khách dùng chung một IP: các mức theo IP ở bảng trên tính cho cả hệ thống, IP trong audit log sai và cookie phiên thiếu `Secure`. Cách đặt: `09-van-hanh.md` mục 5.10.

## 6. Chống lộ đáp án

- DTO của học viên là các class **riêng**, không có trường đáp án. Không dùng chung DTO với admin, không dùng thuộc tính `[JsonIgnore]` có điều kiện.
- Map DTO tường minh, không dùng AutoMapper, để không vô tình kéo theo trường nhạy cảm.
- Query của học viên chỉ `Select` các cột được phép; không tải `IsCorrect` hay đáp án chấp nhận lên bộ nhớ khi không cần.
- Mọi endpoint của học viên phải có **test** khẳng định JSON trả về không chứa các khóa: `isCorrect`, `acceptedAnswers`, `correctAnswerNumber`, `numericTolerance`, `explanation`, `theoryBasis`. Riêng endpoint kết quả chỉ được chứa các khóa này khi chính sách hiển thị cho phép.
- Preview của admin dùng endpoint khác, có permission `Exam.View`.

## 7. Input và nội dung

- Nội dung câu hỏi hỗ trợ Markdown, render **không có HTML thô**. Server không cần sanitize HTML, nhưng phải:
  - Giới hạn độ dài.
  - Loại bỏ ký tự điều khiển (trừ `\n`, `\t`).
  - Chuẩn hóa NFC.
- Nếu sau này cho phép HTML: sanitize ở server theo whitelist tag (ví dụ `HtmlSanitizer`), sanitize thêm ở client, loại bỏ script và thuộc tính sự kiện.
- **Content Security Policy** (qua Nginx):
  ```text
  default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline';
  img-src 'self' data: https://img.youtube.com https://i.ytimg.com https://drive.google.com https://lh3.googleusercontent.com;
  font-src 'self' data:; connect-src 'self'; media-src 'self' https: data: blob:;
  frame-src 'self' https://www.youtube-nocookie.com https://www.youtube.com https://drive.google.com https://docs.google.com;
  object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'
  ```
  Nguồn ngoài (YouTube, Google Drive / Docs) chỉ phục vụ kho video bài giảng: ảnh bìa, khung phát và tài liệu đi kèm. Nguồn chuẩn: `deploy/nginx/snippets/security-headers.conf`.
  Khung xem tệp Drive / Docs được nạp **không kèm cookie** (iframe `credentialless`, component `DriveFrame`): trình duyệt đã đăng nhập Google bị chuyển hướng qua trang đăng nhập ngoài `frame-src` nên không xem được. Chọn cách này thay vì mở thêm `accounts.google.com` trong CSP; tệp phải chia sẻ "bất kỳ ai có đường liên kết".
- Header bổ sung: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy` (camera, micro, chia sẻ màn hình chỉ cho chính trang này — D-109; tắt vị trí, thanh toán), `Cross-Origin-Opener-Policy: same-origin`.
- **Khung Zoom `/zoom/` (D-109)** dùng header riêng `deploy/nginx/snippets/security-headers-zoom.conf`: cho mã từ zoom.us, `unsafe-eval`, và chỉ cho chính trang này nhúng. Khung cùng origin nên **không** được đặt thêm mã nào khác vào `/zoom/`; access token không gửi vào khung, chỉ gửi chữ ký của một phòng. `Zoom:ClientSecret` chỉ ở server; nhập trên giao diện thì được mã hóa trong `SystemSettings` (D-110).
- SQL: chỉ dùng truy vấn tham số hóa (EF Core, Dapper với tham số). Không nối chuỗi từ input.
- **Upload ảnh (D-27):**
  - Chỉ PNG / JPEG / GIF / WebP, nhận diện theo **chữ ký file** (magic bytes), không tin phần mở rộng hay `Content-Type` của client. **Không nhận SVG** (chứa được script).
  - Tối đa 2 MB (`Media:MaxBytes`); tên file lưu là SHA-256, không dùng tên client gửi làm đường dẫn; ghi file tạm rồi đổi tên.
  - Tải ảnh về qua **URL đã ký** HMAC-SHA256 (khóa dẫn xuất từ `Jwt:SigningKey` bằng HKDF), hết hạn sau 6–12 giờ, so sánh chữ ký thời gian cố định. Sai chữ ký / hết hạn đều trả 404 như ảnh không tồn tại.
  - Response ảnh có `X-Content-Type-Options: nosniff`, `Content-Security-Policy: default-src 'none'; sandbox`, `Cross-Origin-Resource-Policy: same-origin`, `Cache-Control: private`.
  - **Chống lộ đáp án:** server chỉ ký ảnh xuất hiện trong các trường của DTO đang trả về. Player không có ảnh của giải thích; trang kết quả chỉ có khi `ReviewPolicy` cho xem lại. Có API test khẳng định id ảnh giải thích không xuất hiện trong JSON khi đang thi và khi `ReviewPolicy = NEVER`.
  - Ảnh câu hỏi phục vụ cùng origin nên không cần thêm nguồn vào `img-src`; `MarkdownView` không hiển thị ảnh ngoài trong nội dung câu hỏi.
- **Ảnh bài làm tự luận (D-80):** ảnh có thể chứa chữ viết, tên của học sinh nên là dữ liệu riêng tư.
  - Chỉ JPEG / PNG theo chữ ký file, tối đa 10 MB và 10 ảnh mỗi câu (kiểm tra khi đang giữ khóa lượt thi). Tên file trên đĩa là chuỗi ngẫu nhiên; nằm ở `Media:RootPath/answers/`, tách khỏi ảnh đề, không qua `/api/media`.
  - API của lượt thi người khác → 404. Xem ảnh qua URL ký riêng (khóa HKDF khác với ảnh đề), hạn 1–2 giờ; sai hoặc hết hạn → 404. Chỉ ký ảnh nằm trong DTO mà người gọi được xem.
  - Vị trí GPS chỉ bị bỏ khi gửi từ giao diện (ảnh được xuất lại trên trình duyệt); server lưu nguyên byte nhận được.
- **Chữa bài bên ngoài (D-95):**
  - Gói tải về được đưa ra dịch vụ bên ngoài nên không có họ tên, tên đăng nhập, email, lớp; chữ học sinh tự viết trong ảnh vẫn còn. Mỗi lần tải ghi audit.
  - Mã bài chỉ để nhận diện. Lúc ghi điểm, server kiểm lại quyền, phạm vi, điểm tối đa và giờ chấm từ đầu, không tin kết quả xem trước.
  - Ảnh đã chữa kiểm và ký URL như ảnh bài làm; tên file client gửi không dùng làm đường dẫn. Server không nhận zip.
  - Học viên chỉ nhận `gradedImages` cùng điều kiện với nhận xét. Có API test trên JSON.
- **Email bài nộp (D-80):** đáp án và mọi dấu hiệu đúng / sai chỉ có trong thư gửi người có `Attempt.View`, xét lúc gửi. Mật khẩu SMTP chỉ đặt ở `.env`. Log không có mật khẩu, nội dung bài và địa chỉ email đầy đủ (che dạng `a***@…`), ở mọi chế độ.

## 8. CORS

- Production: frontend và API **cùng origin** (Nginx route `/api`), nên không cần CORS. Nếu buộc phải khác origin thì chỉ cho phép đúng origin của frontend, `AllowCredentials`, **không** dùng `AllowAnyOrigin`.
- Development: dùng Vite proxy nên cũng cùng origin. Có thể thêm `http://localhost:5173` vào CORS dự phòng.

## 9. Audit

Audit được ghi **trong cùng transaction** với thao tác. `OldValue` / `NewValue` là JSON đã loại bỏ các trường: `PasswordHash`, `SecurityStamp`, token, và toàn bộ đáp án đúng khi ghi thao tác của học viên.

| Nhóm | Action |
|---|---|
| Xác thực | `USER_LOGIN`, `USER_LOGIN_FAILED`, `USER_LOCKED_OUT`, `USER_LOGOUT`, `USER_REGISTER`, `PASSWORD_CHANGED`, `PASSWORD_RESET_BY_ADMIN`, `REFRESH_TOKEN_REUSE` |
| Người dùng | `USER_CREATED`, `USERS_IMPORTED`, `USER_UPDATED`, `USER_STATUS_CHANGED`, `USER_ROLES_CHANGED`, `USER_ANONYMIZED`, `USER_DELETED` (tự xóa tài khoản khóa quá hạn, D-41), `REGISTRATION_POLICY_CHANGED` (bật / tắt tự đăng ký) |
| Nhóm / vai trò | `GROUP_CREATED`, `GROUP_UPDATED`, `GROUP_DELETED`, `GROUP_MEMBERS_CHANGED`, `CLASSROOM_CREATED`, `CLASSROOM_UPDATED`, `CLASSROOM_STUDENTS_CHANGED`, `CLASSROOM_DELETED`, `ATTENDANCE_SESSION_RESET`, `STUDENT_CONTACT_UPDATED`, `ROLE_CREATED`, `ROLE_UPDATED`, `ROLE_PERMISSIONS_CHANGED` |
| Ngân hàng câu hỏi | `CATEGORY_CREATED`, `CATEGORY_UPDATED`, `CATEGORY_DELETED`, `CATEGORY_STATUS_CHANGED`, `QUESTION_CREATED`, `QUESTION_UPDATED`, `QUESTION_DELETED`, `QUESTION_STATUS_CHANGED`, `QUESTIONS_IMPORTED`, `QUESTION_PAIR_DISMISSED`, `QUESTION_PAIR_REOPENED`, `QUESTION_VARIANT_GROUP_CHANGED` (nhóm và mã các câu trước, sau; D-105), `MEDIA_UPLOADED`. Tắt câu ở màn "Rà câu trùng" ghi `QUESTION_STATUS_CHANGED` kèm `DuplicateOf` = mã câu được giữ |
| Đề thi | `EXAM_CREATED`, `EXAM_UPDATED`, `EXAM_DELETED`, `EXAM_VERSION_CREATED`, `EXAM_PUBLISHED`, `EXAM_CLOSED`, `EXAM_REOPENED`, `EXAM_ASSIGNMENTS_CHANGED` |
| Đáp án | `ANSWER_KEY_CORRECTED`, `QUESTION_VOIDED`, `EXAM_REGRADED`, `ANSWER_MANUALLY_GRADED` (chấm tay tự luận, điểm cũ và mới; tự lưu mà không đổi gì thì không ghi, D-96; nạp từ file có thêm `source = IMPORT` và số ảnh, D-95), `ESSAY_GRADING_EXPORTED` (tải gói bài: bộ lọc, phần, số bài, số ảnh, D-95), `SUBMISSION_EMAIL_RESENT`, `ESSAY_GRADING_CONVERTED` / `ESSAY_GRADING_REVERTED` (chuyển đổi đề luyện và quay lại, D-94: mỗi phiên bản một dòng, `UserId` null) |
| Lượt thi | `ATTEMPT_STARTED`, `ATTEMPT_SUBMITTED`, `ATTEMPT_AUTO_SUBMITTED`, `ATTEMPT_EXTENDED`, `ATTEMPT_FORCE_SUBMITTED`, `ATTEMPT_CANCELLED`, `ATTEMPTS_GRANTED` |
| Kết quả | `RESULT_CREATED`, `RESULTS_EXPORTED` |
| Phòng luyện | `PRACTICE_SECTION_CREATED`, `PRACTICE_SECTION_UPDATED`, `PRACTICE_SECTION_DELETED`, `PRACTICE_SECTIONS_REORDERED`, `PRACTICE_SECTION_EXAMS_CHANGED` |
| Điểm danh, Zalo | `MONTHLY_HOMEWORK_SCORE_UPDATED`, `ATTENTION_FLAG_CHANGED`, `ZALO_BROADCAST_CREATED`, `ZALO_BROADCAST_RETRIED`, `ZALO_BROADCAST_CANCELLED` |
| Báo câu lỗi | `QUESTION_REPORT_RESOLVED`, `QUESTION_REPORT_REOPENED` |
| Chấm công, lương, thời khóa biểu | `TIMESHEET_MONTH_CLEARED`, `PAY_RATE_UPDATED`, `TIMETABLE_CHANGED`, `PAYROLL_PASSWORD_SET`, `PAYROLL_PASSWORD_CHANGED`, `PAYROLL_PASSWORD_RESET`, `PAYROLL_UNLOCKED`, `PAYROLL_UNLOCK_FAILED` |
| Kế toán | `TUITION_PROFILE_UPDATED`, `TUITION_PAYMENT_UPDATED`, `TUITION_LEVELS_UPDATED`, `LEDGER_ENTRY_CREATED`, `ACCOUNTING_EXPORTED`, `STUDENT_CONTACT_UPDATED` với `source = ACCOUNTING` (SĐT phụ huynh chỉ giữ ba số cuối, D-97) |

Không audit từng lần lưu đáp án, vì khối lượng quá lớn; dữ liệu đó đã nằm trong `AttemptAnswers.SaveCount` và `AnsweredAt`. Tương tự, không audit từng lần lưu điểm danh (D-31); dòng `AttendanceRecords` giữ `UpdatedBy` / `UpdatedAt`.

## 10. Chống gian lận

Không tuyên bố chống gian lận ở mức trình duyệt là tuyệt đối. Các biện pháp dưới đây mang tính **răn đe và ghi nhận**.

- **MVP:**
  - Tính giờ và nộp bài ở server; giới hạn lượt; không lộ đáp án.
  - Chính sách xem đáp án (D-09); ghi `AttemptEvents`, IP, user agent.
  - Phát hiện nhiều tab; `sessionStorage` cho phòng máy dùng chung.
- **Sau MVP, đã làm:** xáo thứ tự câu / đáp án, pool câu hỏi ngẫu nhiên (`02` mục 4.7, 4.8). **Chưa làm:** yêu cầu toàn màn hình, giới hạn IP / mạng cho phòng thi, cảnh báo lượt thi bất thường.

## 11. Dữ liệu cá nhân

Tham chiếu: Nghị định 13/2023/NĐ-CP và Luật Bảo vệ dữ liệu cá nhân (cần pháp chế xác nhận chi tiết).

- Chỉ thu thập: username, email, họ tên, số điện thoại học sinh, tên và số điện thoại phụ huynh (D-31, D-43), điểm danh, nhận xét và học phí, IP / user agent khi thi, ảnh bài làm tự luận học sinh tự gửi (D-80).
- Bật email bài nộp là gửi tên, lớp, bài làm và ảnh của học sinh ra khỏi hệ thống, qua máy chủ mail đã cấu hình. Hệ thống không xác minh email của giáo viên: kiểm tra địa chỉ trước khi bật.
- Form đăng ký có ô đồng ý điều khoản và chính sách dữ liệu.
- **Ẩn danh hóa** (`POST /api/users/{id}/anonymize`), thực hiện khi user yêu cầu xóa dữ liệu:
  - `FullName = "Người dùng đã xóa"`.
  - `UserName` và `Email` đổi thành `deleted-{Id}`.
  - `PasswordHash = NULL`, `IsActive = 0`, `AnonymizedAt = now`.
  - Xóa IP / user agent trong `ExamAttempts`, `RefreshTokens`, `AuditLogs` và IP trong `AttemptEvents` của user này; thu hồi mọi phiên đăng nhập.
  - Xóa số điện thoại học sinh, tên và số điện thoại phụ huynh trong `StudentContacts` (D-31, D-43).
  - Tin Zalo của học sinh (D-45): hủy tin chưa gửi; mọi tin đổi `Phone = ANONYMIZED`, xóa tên người nhận và nội dung đã soạn.
  - Giữ nguyên lượt thi và kết quả, để thống kê và điểm không đổi.
  - **Chưa xử lý (hiện trạng code):** `STUDENT_CONTACT_UPDATED` trong `AuditLogs` vẫn giữ tên phụ huynh, và giữ đủ số điện thoại nếu sửa từ trang Người dùng hoặc Điểm danh.
  - **Chưa xử lý (hiện trạng code):** ảnh bài làm tự luận, câu trả lời tự luận, nhận xét điểm danh và ghi chú học phí vẫn giữ nguyên, có thể còn chứa thông tin nhận ra học sinh.
- **Tự xóa tài khoản khóa quá hạn (D-41):** xóa vĩnh viễn tài khoản cùng dữ liệu của họ, kể cả lượt thi và ảnh bài làm (`02` mục 10).
- **Thời gian lưu:** lượt thi và kết quả giữ vô thời hạn *(cần xác nhận)*; `AttemptEvents` 1 năm; `AuditLogs` 2 năm.

## 12. Logging

- **Ghi:** khởi động, request lỗi, xác thực thất bại, thao tác nghiệp vụ quan trọng, lỗi chấm điểm, lỗi DB, job tự nộp (số lượt đã xử lý).
- **Không bao giờ ghi:** mật khẩu, access / refresh token, header `Authorization`, cookie, nội dung câu trả lời, đáp án đúng.
- Cấu hình Serilog destructuring để che các thuộc tính có tên `Password`, `Token`, `Secret`.

## 13. Quyết định / Giả định

- **(M2) D-24 — Refresh song song:** nếu một refresh token đã xoay vòng (`ROTATED`) bị gửi lại trong vòng `Auth:RefreshReuseGraceSeconds` (30 giây), hệ thống coi đó là hai tab refresh cùng lúc: cấp một token mới cùng family, không thu hồi cả chuỗi. Quá thời gian này thì mới xử lý như token bị đánh cắp.
- **(M2) D-25 — Bắt buộc đổi mật khẩu ở backend:** user có `MustChangePassword = true` chỉ gọi được các endpoint không cần permission (`/api/auth/*`). Mọi endpoint có policy trả 403 `PASSWORD_CHANGE_REQUIRED`. Spec ban đầu chỉ chặn ở frontend.
- **(M2) Kiểm tra hạn access token** dùng `LifetimeValidator` với cùng `TimeProvider` của ứng dụng, để bên phát token và bên kiểm tra token dùng một nguồn thời gian duy nhất.
- **(M2) Đăng ký không tự đăng nhập:** `POST /api/auth/register` trả 201 kèm thông tin user; client gọi `login` sau đó.
- **(M2) Đăng nhập nhận username hoặc email.**
- **(D-103, thay quyết định M2 "luôn `Secure`") Cookie refresh có `Secure` khi request là HTTPS** theo giao thức mà proxy tin cậy báo. Ép `Secure` trên server nội bộ chạy HTTP thì trình duyệt bỏ cookie, F5 là bị đăng xuất.

- **D-14:** permission được tra ở server có cache, thay vì để trong JWT.
- **D-15:** refresh token nằm trong cookie `SameSite=Strict`, access token trong bộ nhớ, như phương án "bảo mật cao" của spec gốc §79. Phương án này yêu cầu frontend và API cùng site; điều kiện đó được đảm bảo bằng Nginx và Vite proxy.
- **Thêm `SecurityStamp`, khóa tài khoản, phát hiện dùng lại refresh token.** Spec gốc có yêu cầu xoay vòng nhưng chưa có cơ chế bảo vệ.
- **D-10:** `Auth:AllowSelfRegistration = false` ở Production; admin có thể bật / tắt lúc chạy (`PATCH /api/users/registration-setting`, giá trị lưu ở `SystemSettings` thắng cấu hình). Tài khoản do admin tạo lẻ hoặc import từ Excel (`02-nghiep-vu.md` mục 5.3).
- **Danh sách audit hợp nhất** từ spec gốc §31 và §119, bổ sung các thao tác mới (chấm lại, gán đề, thao tác trên lượt thi).
- **Giới hạn rate limit và chính sách mật khẩu** là giả định *(cần xác nhận)*.
- **(M9) Nâng giới hạn `auth-login` từ 10 lên 600, `auth-refresh` từ 30 lên 1200 request / phút / IP.**
  - Lý do: học viên trong một phòng thi thường đi ra Internet qua cùng một IP NAT. SPA gọi `/auth/refresh` mỗi lần tải trang. Với 10 / 30 thì đợt đăng nhập đầu giờ bị 429, trái với chỉ tiêu 500 lượt start / 60 giây.
  - Chống dò mật khẩu từng tài khoản vẫn do cơ chế khóa tài khoản đảm nhận (5 lần sai → khóa 15 phút). Giới hạn theo IP chỉ còn vai trò chặn phun request hàng loạt.
  - Đã cân nhắc đổi key của `auth-refresh` sang theo refresh token, nhưng token xoay vòng sau mỗi lần refresh nên key mới liên tục; giữ theo IP.
  - Mức này chỉ có tác dụng từ CS-108: trước đó `GlobalLimiter` (300 / phút / IP) áp chồng lên cả đăng nhập và làm mới phiên.
  - *(cần xác nhận)* Nếu muốn chặt hơn: thêm `limit_req` theo IP ở Nginx cho `/api/auth/login`, cấu hình riêng theo mạng của điểm thi.
- **(D-99, CS-108) Mức `anonymous` 3000 request / phút / IP** *(cần xác nhận)*, và mỗi request chỉ chịu một mức (mục 5).
  - Lý do: 500 người vào trong một phút, mỗi người tối đa 6 request ngoài đăng nhập và làm mới phiên (cờ tự đăng ký, đăng xuất, request gửi bằng token vừa hết hạn).
  - Token hết hạn thì server coi là chưa đăng nhập. Nếu tính các request đó vào mức 10 hoặc 60 của một người thì cả phòng cùng IP nhận 429 thay vì 401, và trình duyệt không biết để làm mới phiên.
  - Dò mật khẩu không dễ hơn: đăng nhập vẫn có mức riêng và khóa tài khoản. Nginx vẫn chặn thô 200 request / giây / IP.
- **(D-101, CS-115) API kết nối PostgreSQL bằng tài khoản riêng**, chỉ đọc và ghi dữ liệu, không phải superuser (`09-van-hanh.md` mục 4). Tài khoản này vẫn đọc được mọi dữ liệu của ứng dụng, nên không thay cho việc kiểm tra quyền trong API.
