# Việc cần sửa sau đợt review hiệu năng và kiến trúc

Lập ngày 24/12/2026 từ báo cáo của bốn chuyên gia. Cập nhật ngày 25/12/2026: Đợt 1 đã sửa đủ 15 mục; CS-109 và CS-113 đã qua TESTER và QA, còn chờ cấu hình trên server. Đợt 1 đã commit (`c817b69`), **chưa đưa lên server**. Từ Đợt 2 trở đi mới làm CS-304.

## Cách đọc

- **Trạng thái:** Chưa làm, Đang làm, Xong (TESTER và QA đã đạt, chỉ còn đưa lên server), Xong phần code, chờ server (chỉ có tác dụng sau khi làm thêm bước trên server), Bỏ (ghi lý do).
- **Vị trí:** số dòng theo commit `f9efa9b`. Dấu † là số dòng lấy từ bản ngày 24/12, nay là commit `9b35668`. Dấu ‡ là số dòng lấy từ bản chưa commit ngày 25/12. Đối chiếu lại số dòng trước khi sửa.
- **Đường dẫn viết tắt:** `BE/` = `backend/src/ELearning.Application/`, `FE/` = `frontend/elearning-web/src/`. Đường dẫn khác tính từ gốc repo.
- **Công sức:** Nhỏ = sửa vài chỗ; Vừa = một script hoặc một phần chức năng, kèm test; Lớn = đổi luồng xử lý. Dấu * là ước lượng của PM, chuyên gia chưa đánh giá.
- **Tin cậy:** Đã đo = có chạy thử hoặc đo trên máy dev; Đã đọc = thấy rõ trong code hoặc cấu hình; Suy luận = chưa tái hiện. Chưa mục nào được kiểm trên server thật.

**Trước khi bắt đầu Đợt 2:** commit Đợt 1 trước, vì nhiều mục sau sửa cùng file (`ExamVersionService.cs`, `ExamService.cs`, `AttemptService.cs`, `playerHooks.ts`, `ExamPlayerPage.tsx`, các file compose).

## Đợt 1: trước kỳ thi kế tiếp

Mất dữ liệu, hỏng buổi thi và bảo mật.

| Mã | Trạng thái | Vấn đề | Vị trí | Cách sửa | Công sức | Tin cậy |
|---|---|---|---|---|---|---|
| CS-101 | Xong phần code, chờ server | Không có sao lưu định kỳ; bản dump chỉ có lúc deploy, nằm cùng máy; ảnh không được sao lưu tự động | `deploy/scripts/backup.sh:30-40`, `deploy/scripts/monitor.sh:110-113` | `pg_dump` mỗi 15 phút (5 phút trong ngày thi), chép dump và ảnh sang máy khác, báo khi lỗi, thử khôi phục một lần. Sửa phần kiểm tra backup của `monitor.sh`, gỡ ba tác vụ Windows cũ đang lỗi | Vừa | Đã đọc |
| CS-102 | Xong | Nạp đề bốc ngẫu nhiên làm số dòng nhân lên: đề 20 quy tắc × 100 câu mở mất 19 giây, bắt đầu thi 21 giây, bốn người mở cùng lúc làm API hết bộ nhớ. Tự lưu cấu hình đề cũng chạy truy vấn này | `BE/Exams/ExamVersionService.cs:1177-1184` (tự lưu gọi từ `:304`), `BE/Attempts/AttemptService.cs:276-278`, `BE/Exams/ExamService.cs:252-259`, `:430-435` | Thêm `AsSplitQuery()` ở bốn chỗ; test với đề nhiều quy tắc | Nhỏ | Đã đo; riêng nhân bản đề: Đã đọc; thời gian tự lưu: Suy luận |
| CS-103 | Xong | Database lỗi tạm thời lúc commit thì server báo đã lưu nhưng câu trả lời không được lưu | `BE/Common/ApplicationHelpers.cs:83-93`, `BE/Attempts/AttemptService.cs:319`; cùng kiểu: `AttemptService.cs:477`, `BE/Admin/AnswerKeyService.cs:178`, `BE/Admin/ManualGradingService.cs:359` | Gọi `ChangeTracker.Clear()` khi chạy lại; soát chỗ nạp dữ liệu trước transaction; test bằng lỗi lúc commit | Nhỏ | Đã đo với lưu đáp án; ba chỗ còn lại: Suy luận |
| CS-104 | Xong | Vẫn nộp bài khi còn câu chưa lưu, rồi xóa bản dự phòng trên máy | `FE/features/attempts/ExamPlayerPage.tsx:110-111`, `:135-144`, `FE/features/attempts/playerHooks.ts:118-127` | Dừng lại, báo số câu chưa lưu, cho chọn "Thử lại" hoặc "Vẫn nộp". Hết giờ thì thử lưu lại trong 30 giây ân hạn rồi mới nộp. Chỉ xóa bản dự phòng khi đã lưu đủ hoặc học viên chọn "Vẫn nộp" | Nhỏ | Đã đo |
| CS-105 | Xong | Học viên bị đăng xuất giữa giờ thi khi làm mới phiên gặp mất mạng, 502 hoặc 429 | `FE/services/apiClient.ts:94-99`, `:107-125`, `FE/features/auth/AuthContext.tsx:34-49` | Chỉ coi là hết phiên khi server trả 401 hoặc 403; lỗi khác thì thử lại | Nhỏ đến vừa | Đã đo |
| CS-106 | Xong | Tự lưu đáp án xử lý lỗi sai hai chiều: gặp 5xx hoặc 429 thì ngừng thử sau khoảng 25 giây; gặp 4xx thì gửi lại mỗi 5 giây không dừng | `FE/features/attempts/playerHooks.ts:68-101` | Một bộ hẹn giờ. Mất mạng, 5xx, 429: thử tiếp, giãn cách dần và lệch ngẫu nhiên. 4xx khác: dừng và báo rõ | Nhỏ | Đã đo |
| CS-107 | Xong | Request không có thời gian chờ tối đa; một lần lưu bị treo sẽ chặn cả các lần lưu sau và việc nộp bài | `FE/services/apiClient.ts:65-69`, `FE/features/attempts/playerHooks.ts:44-46`, `:120` | Khoảng 15 giây cho lưu và nộp, 10 giây cho làm mới phiên; không áp cho tải ảnh và xuất file | Nhỏ | Đã đọc; tần suất thật: Suy luận |
| CS-108 | Xong | Giới hạn chung 300 request/phút/IP áp cả lên đăng nhập, nên một mạng chung chỉ vào được khoảng 50–100 người/phút | `backend/src/ELearning.Api/Security/RateLimiting.cs:53-57`, `:73-74`; `FE/layouts/Layouts.tsx:443-447` | Miễn giới hạn chung cho endpoint đã có giới hạn riêng, đặt mức theo IP rộng hơn cho request chưa đăng nhập, test với mức mặc định. Bỏ truy vấn chuyên đề ở trang đăng nhập (ba request thừa mỗi lần mở). Sửa lời khuyên ở `docs/07-bao-mat.md:124` | Nhỏ | Đã đo trên ứng dụng mẫu; số người/phút là ước tính |
| CS-109 | Xong phần code, chờ server | Nếu web đi qua Cloudflare, mọi người bị tính là một IP, nên CS-108 áp cho cả hệ thống; IP trong nhật ký cũng sai | `deploy/nginx/snippets/proxy.conf:5`, `deploy/nginx/conf.d/default.conf.template:11` | Lấy IP từ `CF-Connecting-IP`, chỉ tin địa chỉ của tunnel hoặc của Cloudflare | Nhỏ | Đã tái hiện bằng Nginx thật: 1000 khách gửi 3000 request qua tunnel thì 2541 bị chặn 429, sau khi sửa là 0 |
| CS-110 | Xong phần code, chờ server | Số kết nối của API bằng đúng giới hạn 100 của PostgreSQL, nên lúc cao điểm backup hoặc migration có thể không vào được; PostgreSQL chạy cấu hình mặc định, không có thống kê truy vấn chậm | `docker-compose.yml:10`, `:35-52` | `Maximum Pool Size` khoảng 50, chỉnh `shared_buffers`, `effective_cache_size`, `shm_size` theo RAM thật, bật `pg_stat_statements` và log truy vấn trên 500 ms | Nhỏ | Đã đo; các con số là đề xuất |
| CS-111 | Xong phần code, chờ server | API và PostgreSQL không có giới hạn RAM, nên lỗi như CS-102 có thể chiếm bộ nhớ của cả máy | `docker-compose.yml:35-52`, `:98-113` | Đặt giới hạn RAM cho `api` trước, rồi `postgres`, theo RAM thật và khớp với `shared_buffers` ở CS-110 | Nhỏ | Đã đọc; ảnh hưởng cả máy: Suy luận |
| CS-112 | Xong phần code, chờ server | Máy chủ chết thì không ai được báo, vì giám sát chạy trên chính máy đó; không theo dõi ổ đĩa, RAM, số kết nối | `docker-compose.yml:131-148`, `deploy/scripts/monitor.sh` | Dịch vụ bên ngoài gọi kiểm tra `/health/ready`, đặt webhook, thêm cảnh báo ổ đĩa | Nhỏ | Đã đọc |
| CS-113 | Xong phần code, chờ server | Bảo mật: cookie phiên thiếu cờ `Secure` khi HTTPS kết thúc trước Nginx, vì Nginx báo cho API là `http` | `backend/src/ELearning.Api/Security/RefreshTokenCookie.cs:49`, `deploy/nginx/snippets/proxy.conf:6` | Truyền đúng giao thức gốc, chỉ tin từ tunnel hoặc proxy đã biết; làm cùng CS-109. Giữ được bản chạy HTTP nội bộ | Nhỏ* | Đã tái hiện trên stack Docker đầy đủ |
| CS-114 | Xong phần code, chờ server | Bảo mật: `Include Error Detail=true` đang bật ở production, có thể đưa dữ liệu của dòng lỗi vào log | `docker-compose.yml:10` | Bỏ tham số này ở production, chỉ bật ở máy dev | Nhỏ* | Đã đọc |
| CS-115 | Xong phần code, chờ server | Bảo mật: API kết nối bằng tài khoản superuser của PostgreSQL | `docker-compose.yml:10`, `:39` | Tạo tài khoản riêng chỉ có quyền đọc và ghi dữ liệu cho API; migration dùng tài khoản khác. `docs/09-van-hanh.md` mục 10 đã ghi là còn thiếu | Vừa* | Đã đọc |

**Xong khi:** khôi phục thử thành công từ bản sao ở máy khác; CS-102 đến CS-108 có test tái hiện. Phần test đã đạt; khôi phục thử trên server chưa làm.

**Còn lại của Đợt 1:**
- **CS-101:** đặt lịch, đặt nơi chép ra ngoài máy, khôi phục thử từ máy khác. Chép qua SSH bằng `rsync` thật chưa ai kiểm được. **CS-112:** dịch vụ kiểm tra bên ngoài và webhook. **CS-110, CS-111:** RAM thật. **CS-115:** thêm tài khoản vào `.env`. **CS-114:** chỉ cần deploy.
- **CS-109, CS-113:** đặt `TUNNEL_IP` trong `.env` của server, nếu không thì bản mới vẫn chạy như cũ; bật Always Use HTTPS trên Cloudflare (`docs/09-van-hanh.md` mục 5.10). Phải xong trước kỳ thi.
- Quyết định: D-98 đến D-103 trong `docs/00-muc-luc.md`.

## Đợt 2: sai số liệu và các chỗ chậm

| Mã | Trạng thái | Vấn đề | Vị trí | Cách sửa | Công sức | Tin cậy |
|---|---|---|---|---|---|---|
| CS-201 | Chưa làm | Báo cáo điểm lớp và tiến độ học sinh tính cả lượt thi đã hủy | `BE/Classes/ClassScoreReportService.cs:107-128`, `BE/Classes/ClassroomService.cs:484-521` | Một hàm chung chọn điểm chính thức, thống nhất cách so "cao nhất", test có lượt bị hủy | Nhỏ đến vừa | Đã đọc |
| CS-202 | Chưa làm | Lật trang bị lặp và sót dòng: 200 dòng câu hỏi chỉ có 191 câu khác nhau | `BE/Questions/QuestionService.cs:112-120`, `BE/Exams/ExamService.cs:108-109`, `BE/Classes/ClassroomService.cs:210-211`, `BE/Groups/GroupService.cs:112-113` | Sắp xếp thêm theo `Id` | Nhỏ | Đã đo với câu hỏi; ba danh sách kia: Đã đọc |
| CS-203 | Chưa làm | Ô "Số lượng đề thi" đếm cả đề luyện cá nhân | `BE/Admin/DashboardInsightsService.cs:85` | Lọc `OwnerUserId == null` | Nhỏ | Đã đọc; chờ câu hỏi 5 |
| CS-204 | Chưa làm | Chấm lại nạp cả đề cho từng lượt và ghi lại mọi câu: 100 lượt mất 1,8–2,5 giây | `BE/Admin/AnswerKeyService.cs:168-217`, `BE/Grading/GradingService.cs:42-62` | Nạp đề một lần, chỉ ghi câu có kết quả thay đổi | Vừa | Đã đo |
| CS-205 | Chưa làm | Chấm lại chạy trong request: bị ngắt giữa chừng thì đáp án đã đổi nhưng một phần bài giữ điểm cũ | `BE/Admin/AnswerKeyService.cs:140-218` | Lưu trạng thái vào bảng, `BackgroundService` chạy tiếp phần dở, hiện tiến độ. Làm sau CS-204 | Lớn | Đã đọc; chưa tái hiện được |
| CS-206 | Chưa làm | Danh sách chuyên đề mất 2,1 giây | `BE/Questions/CategoryService.cs:328-343` | Đếm một lần bằng `GROUP BY`, cộng chuyên đề con trong C# | Nhỏ | Đã đo |
| CS-207 | Chưa làm | Ma trận kết quả một đề mất 1,4 giây | `BE/Admin/ResultAdminService.cs:132-143` | Nối thẳng `AttemptAnswers` | Nhỏ | Đã đo |
| CS-208 | Chưa làm | Đếm bài chờ chấm (379 ms) và tổng quan chấm tự luận (1,4 giây) đọc lại toàn bộ bài đã nộp; bản chưa commit còn hỏi lại mỗi phút | `BE/Admin/ManualGradingService.cs:207`†, `:261`†, `:271-302`†, `:318-336`†, `FE/features/essayGrading/pendingCount.ts:7`† | Đếm từ `PendingManualCount > 0` kèm index một phần; test cột này khớp khi hủy câu, chấm lại, hủy lượt. Nên xong trước khi phát hành nhịp 1 phút | Vừa | Đã đo trên bản 23/12; cần đo lại |
| CS-209 | Chưa làm | Màn chấm tự luận tự lưu (D-96, đang làm): nếu mỗi lần lưu điểm đều tải lại số chờ chấm, 20 người chấm có thể tốn khoảng 1,5 nhân CPU database | `FE/features/essayGrading/GradeCard.tsx:44-48`† | Chỉ tải lại số đếm khi một câu chuyển từ chưa chấm sang đã chấm; làm CS-208 trước. Báo cho người đang làm việc này | Nhỏ* | Đã đọc cách tải lại; mức tải là phép tính |
| CS-210 | Chưa làm | Thống kê câu hỏi đếm riêng từng phương án, mất 0,6 giây | `backend/src/ELearning.Infrastructure/Queries/ReportQuery.cs:92-106` | Một truy vấn `GROUP BY` câu và phương án | Nhỏ | Đã đo |
| CS-211 | Chưa làm | Lưu danh sách gán đề chặn học viên bắt đầu thi | `BE/Exams/ExamAssignmentService.cs:168`, `:182` | Dùng `FOR NO KEY UPDATE`, đưa `ToDtoAsync` ra ngoài transaction. Kiểm luôn `backend/src/ELearning.Infrastructure/Persistence/AttemptLock.cs:16`, cũng dùng `FOR UPDATE`, chưa ai trả lời có bị tương tự không | Nhỏ | Đã đo bằng SQL; `AttemptLock`: chưa kiểm |
| CS-212 | Chưa làm | 100 người đăng nhập cùng lúc phải chờ 5,5–7,8 giây với 2 CPU | `backend/src/ELearning.Infrastructure/Security/PasswordHasher.cs`, `BE/Auth/AuthService.cs:116` | Cho đăng nhập sớm, giới hạn số lần băm mật khẩu chạy song song; không giảm độ mạnh của băm | Nhỏ | Đã đo; nguyên nhân: Suy luận |
| CS-213 | Chưa làm | Hết giờ mà nộp lỗi thì học viên kẹt ở lớp phủ; cả phòng nộp cùng một giây | `FE/features/attempts/ExamPlayerPage.tsx:137-152`, `:323-329`, `FE/features/attempts/playerHooks.ts:148-153` | Thêm nút "Thử lại" và "Xem kết quả", thử lại có giãn cách, rải lệnh nộp trong 0–5 giây | Nhỏ | Đã đọc |
| CS-214 | Chưa làm | Được gia hạn nhưng trình duyệt vẫn tự nộp theo giờ cũ | `FE/features/attempts/playerState.ts:109`, `docs/06-frontend.md` mục 4.5 | Hỏi lại server ngay trước khi tự nộp; hạn đã đổi thì làm tiếp | Nhỏ | Đã đọc |
| CS-215 | Chưa làm | Đóng đề kèm nộp bắt buộc: một lượt lỗi làm dừng cả vòng | `BE/Attempts/AttemptFinalizer.cs:161-180`, `BE/Exams/ExamService.cs:485-505` | Bỏ qua lượt lỗi và chạy tiếp, như job quét hết giờ | Nhỏ | Đã đọc |
| CS-216 | Chưa làm | Xóa câu hỏi và chuyên đề không nằm trong một transaction; lỗi giữa chừng thì mất liên kết mà câu vẫn còn | `BE/Questions/QuestionService.cs:350-357`, `BE/Questions/CategoryService.cs:242`, `:260-282` | Bọc bằng `InTransactionAsync`; đếm bằng `CountAsync` thay vì nạp mọi câu | Nhỏ | Suy luận |
| CS-217 | Chưa làm | Bản dump trước khi cập nhật có thể rỗng mà không báo; đã có một file 0 byte. File này mọi tài khoản trên máy đều đọc được (quyền 644) | `deploy/server/update.ps1:178-186`‡, `deploy/linux/update.sh:27-30`‡, `deploy/linux/load-images.sh:50-53`‡ | Đọc lại cả file bằng `pg_restore -f /dev/null`, lỗi thì dừng cập nhật; không dùng `--list` vì file cụt vẫn qua. Đặt quyền chỉ chủ đọc được (600) | Nhỏ | Đã đọc, đã thấy file rỗng; quyền file: TESTER đã thấy |
| CS-218 | Chưa làm | API không có healthcheck; deploy có lúc trả 502, và có thể kéo dài nếu API đổi IP | `docker-compose.yml:98-127`, `deploy/nginx/conf.d/default.conf.template:5-8` | Thêm healthcheck; cho Nginx tra lại tên `api` bằng `resolver` | Nhỏ | Đã đọc; 502 kéo dài: Suy luận |
| CS-219 | Chưa làm | Log mất sau mỗi lần deploy và không giới hạn dung lượng | `docker-compose.yml` | Đặt `max-size`, `max-file`; chép log ra ngoài trước khi deploy | Nhỏ | Đã đọc |
| CS-220 | Chưa làm | Phát hành đề và ẩn danh tài khoản chưa theo quy tắc transaction ở `docs/10` mục 5: database lỗi lúc commit thì lần chạy lại báo lỗi nghiệp vụ sai dù chưa lưu gì. Không mất dữ liệu, làm lại là được | `BE/Exams/ExamVersionService.cs:1119`‡, `BE/Users/UserService.cs:432`‡ | Nạp dữ liệu bên trong khối, dùng `InTransactionAsync`; thêm vào `CommitRetryTests` | Nhỏ* | Đã đọc, chưa chạy thử |
| CS-221 | Chưa làm | Mất kết nối ngay sau khi commit xong thì cả khối chạy lại: gia hạn có thể cộng hai lần, nhập câu hỏi có thể trùng. Hiếm, có từ trước | `BE/Common/ApplicationHelpers.cs` (`InTransactionAsync`), `BE/Admin/AdminAttemptService.cs:217`‡, `BE/Questions/QuestionImportService.cs:97`‡, `BE/Questions/ExamMarkdownImportService.cs:173`‡ | Trước khi chạy lại, kiểm tra lần trước đã lưu chưa; làm cho gia hạn và nhập câu hỏi trước | Vừa* | Suy luận |
| CS-222 | Chưa làm | Một test frontend quá 5 giây khi máy bận, làm CI có thể báo đỏ sai. Không phải lỗi sản phẩm | `FE/features/exams/essayGrading.test.tsx:41`‡ | Tăng thời gian chờ của file, như test AC-10 trong `saveAndSubmit.test.tsx` | Nhỏ* | Đã đo: hỏng 2 lần khi máy bận |
| CS-223 | Chưa làm | Làm bài cạnh video, khung hẹp và có nhãn lỗi lưu dài: tên đề bị ép còn một chữ. Đồng hồ và nhãn lỗi vẫn đọc được | `FE/styles-exam.css:90-103`‡ | Trong `.player-embedded`, ẩn dòng "Đã trả lời" khi có nhãn dài; số này đã có ở Danh sách câu | Nhỏ* | Đã đo ở trang rộng 900 px |
| CS-224 | Chưa làm | Server HTTPS trực tiếp mà `.env` thiếu `COMPOSE_FILE`: `update.ps1` làm mất cổng 443 nhưng vẫn báo hoàn tất. Có từ trước; server qua Cloudflare Tunnel, `load-images.sh` và `update.sh` không bị | `deploy/server/update.ps1:229`‡, `:252`‡ | Trước khi khởi động lại, có `CERT_DIR/fullchain.pem` mà `COMPOSE_FILE` thiếu file HTTPS thì dừng và báo. Làm trước khi có server HTTPS dùng script này | Nhỏ* | TESTER đã gặp khi chạy thử |
| CS-225 | Chưa làm | Tài khoản hoặc đề đã xóa thì ảnh bài làm vẫn còn mãi trong bản sao lưu; `docs/07-bao-mat.md` mục 11 chưa ghi điều này | `deploy/scripts/media-sync.sh`, `docs/07-bao-mat.md` mục 11 | Ghi vào `docs/07`; dọn ảnh theo thời hạn người dùng chọn (câu hỏi 9) | Nhỏ* | Đã đọc |
| CS-226 | Chưa làm | Tài liệu kiểm thử chưa nhắc các test backend mới của Đợt 1 | `docs/08-kiem-thu.md` mục 4 | Thêm `CommitRetryTests`, `PoolQueryRowsTests`, `DatabaseAccountTests`, `DefaultRateLimitTests` | Nhỏ* | Đã đọc |
| CS-227 | Chưa làm | Vào thẳng bằng `http://<IP>:<cổng>` khác cổng 80 thì F5 là mất phiên: làm mới phiên trả 403 `CSRF_CHECK_FAILED`. Nginx gửi `Host` thiếu số cổng nên API so sai origin. Có từ trước; người vào qua tên miền không bị | `deploy/nginx/snippets/proxy.conf:2`‡, `:7`‡, `backend/src/ELearning.Api/Security/RefreshTokenCookie.cs:39`‡ | Gửi `$http_host` thay cho `$host`; kiểm lại cổng 80, HTTPS và đi qua tunnel; thêm ca có cổng vào `deploy/nginx/test/run.sh` | Nhỏ* | TESTER đã tái hiện (BUG-02 của CS-109, CS-113) |
| CS-228 | Chưa làm | Khách IPv6 đổi địa chỉ trong cùng dải `/64` thì né được giới hạn request theo IP; khóa tài khoản sau 5 lần sai vẫn còn | `deploy/nginx/conf.d/default.conf.template`, `backend/src/ELearning.Api/Security/RateLimiting.cs:87`‡ | Tính giới hạn IPv6 theo `/64` ở cả Nginx và API | Nhỏ* | QA đã tái hiện với Nginx; phía API: Đã đọc |

CS-220 đến CS-228 do TESTER và QA đề xuất khi kiểm tra Đợt 1.

**Thứ tự:** CS-201 đến CS-203 trước, vì đang cho số liệu sai.

## Đợt 3: giảm tải, rồi kiểm chứng 500 người

| Mã | Trạng thái | Vấn đề | Vị trí | Cách sửa | Công sức | Tin cậy |
|---|---|---|---|---|---|---|
| CS-301 | Chưa làm | Màn làm bài gửi thời gian từng câu mỗi 15 giây dù học viên ngồi yên: ít nhất 33 request/giây với 500 người | `FE/features/attempts/playerHooks.ts:239`, `:276-320` | Gửi mỗi 60 giây, bỏ lần gửi khi đổi câu, giữ lần gửi khi rời trang và trước khi nộp; còn khoảng 8 request/giây. Nên làm cùng CS-106 vì chung file | Nhỏ | Đã đo nhịp gửi; request/giây là phép tính |
| CS-302 | Chưa làm | Lưu một câu nhưng đọc cả đề: 413,6 KB mỗi lần với đề 50 câu dài | `BE/Attempts/AttemptService.cs:322`, `:341`, `BE/Attempts/AttemptFinalizer.cs:43-49` | Chỉ nạp câu được gửi lên, không lấy nội dung và lời giải | Nhỏ đến vừa | Đã đo |
| CS-303 | Chưa làm | Bắt đầu, xem lại và chấm bài đều nạp lại cả đề | `BE/Attempts/AttemptService.cs:930`, `:1058`, `BE/Grading/GradingService.cs:59-62` | Tách truy vấn hoặc chỉ lấy cột cần; nếu vẫn chậm thì giữ đề đã phát hành trong `IMemoryCache`, xóa cache khi sửa đáp án | Vừa | Đã đọc; lợi ích của cache: Suy luận |
| CS-304 | Xong | Màn làm bài vẽ lại toàn bộ câu hỏi mỗi giây: bận 172 ms mỗi giây trên CPU giả lập điện thoại; mỗi lần chọn đáp án vẽ lại thêm khoảng ba lần nên học viên thấy khựng khi bấm | `FE/features/attempts/ExamPlayerPage.tsx:158`, `:216`, `FE/components/common/MarkdownView.tsx:40` | `memo` cho `MarkdownView`. Không tách đồng hồ: sau khi sửa, mỗi giây chỉ còn bận khoảng 7 ms ở đề không giới hạn giờ, 25 ms ở đề có đếm ngược (Chrome, CPU chậm 6 lần) | Nhỏ | Đã đo |
| CS-305 | Chưa làm | Trang Điểm danh vẽ lại cả bảng theo từng phím, gõ trễ trên máy yếu | `FE/features/attendance/AttendancePage.tsx:172`, `:288-300`, `:875` | Tách dòng học sinh thành component có `memo` | Vừa | Đã đo |
| CS-306 | Chưa làm | Chấm công và Kế toán tải lại cả tháng sau mỗi lần lưu | `FE/features/payroll/PayrollPage.tsx:317-335`, `FE/features/payroll/MyTeachingPage.tsx:234-249`, `FE/features/accounting/AccountingPage.tsx` | Gộp nhiều lần lưu liên tiếp thành một lần tải lại | Nhỏ | Đã đọc |
| CS-307 | Chưa làm | Kế toán nạp mọi học viên để xem hoặc sửa một em | `BE/Accounting/AccountingService.cs:120`, `:147`, `:185`, `:309` | Thêm bộ lọc `studentId` | Nhỏ | Đã đọc |
| CS-308 | Chưa làm | Bốc câu theo ma trận nạp mọi câu ứng viên, trái quy tắc 9 của `CLAUDE.md` | `BE/Exams/ExamVersionService.cs:840-842` | Chỉ lấy `Id`, xáo, rồi nạp các câu trúng | Nhỏ | Đã đọc |
| CS-309 | Chưa làm | Request thừa: gửi trùng lô vừa lưu khi nộp; trang kết quả gọi lại dữ liệu đã có; tab Lượt thi vẫn hỏi mỗi 30 giây khi đã sang tab khác | `FE/features/attempts/playerHooks.ts:118-127`, `ExamPlayerPage.tsx:139`, `FE/features/exams/ResultPages.tsx:106`, `:179` | Ghi nhận câu đã lưu ngay khi có phản hồi; đưa kết quả nộp vào cache; chỉ hỏi khi tab đang mở | Nhỏ | Lô trùng: Đã đo; còn lại: Đã đọc |
| CS-310 | Chưa làm | Lần tải trang đầu khoảng 320 KB sau nén | `FE/main.tsx:3-22`, `FE/app/routes.tsx:5-6`, `FE/layouts/Layouts.tsx` | Chuyển CSS của KaTeX vào `MarkdownView`, tải menu quản trị khi cần, nén sẵn Brotli | Nhỏ đến vừa | Đã đo |
| CS-311 | Chưa làm | Repo không có bằng chứng load test 500 người; kịch bản nhẹ hơn thực tế | `load-tests/scenarios/exam-steady.js`, `load-tests/` | Thêm ghi thời gian từng câu, làm mới phiên, `registration-status`, ảnh đề, ảnh tự luận; chạy đủ 500 người trên máy cùng cấu hình. Làm sau CS-108 | Vừa | Đã đọc |

**Xong khi:** load test 500 người đạt p95 lưu bài dưới 300 ms, bắt đầu dưới 1 giây, nộp dưới 2 giây.

## Đợt 4: cấu trúc, làm dần khi có việc chạm tới

| Mã | Trạng thái | Vấn đề | Vị trí | Cách sửa | Công sức | Tin cậy |
|---|---|---|---|---|---|---|
| CS-401 | Chưa làm | Hai class quá lớn (1.269 và 1.095 dòng) | `BE/Exams/ExamVersionService.cs`, `BE/Attempts/AttemptService.cs` | Tách phần bốc câu; tách phần ghi, đọc bài và kết quả. Làm sau CS-102 và CS-308 | Lớn | Đã đọc |
| CS-402 | Chưa làm | `Attempts`, `Exams`, `AnswerImages` phụ thuộc vòng; sáu module khác dùng chung `Admin` | `BE/Attempts`, `BE/Exams`, `BE/AnswerImages`, `BE/Admin` | Gỡ vòng, đưa phần dùng chung ra khỏi `Admin` | Lớn | Đã đọc |
| CS-403 | Chưa làm | Bốn cơ chế tự lưu riêng ở frontend, mỗi nơi xử lý lỗi một kiểu | `FE/features/attempts/playerHooks.ts`, `FE/components/common/autosave.tsx`, `FE/features/attendance/AttendancePage.tsx:217-300`, `FE/features/payroll/useCellAutosave.ts` | Một lõi chung, sau khi xong CS-104 đến CS-107 | Lớn | Đã đọc |
| CS-404 | Chưa làm | 14 file frontend trên 700 dòng, lớn nhất 2.278 dòng | `FE/types/api.ts`, `QuestionPages.tsx`, `ExamPages.tsx`, `IdentityPages.tsx`, `AttendancePage.tsx` | Tách theo trang | Lớn | Đã đọc |
| CS-405 | Chưa làm | `TryParseMonth` viết bốn lần, `GivenName` viết hai lần | `AttendanceService.cs:533`, `:639`, `HomeworkReportService.cs:319`, `ClassScoreReportService.cs:180`, `StudentInsightsService.cs:169`, `ClassGradebookBuilder.cs:98` | Gom về hàm chung | Nhỏ* | Đã đọc |

## Làm khi đạt điều kiện

| Mã | Trạng thái | Khi nào | Vấn đề | Vị trí | Cách sửa | Công sức | Tin cậy |
|---|---|---|---|---|---|---|---|
| CS-501 | Chưa làm | Trước khi bật Zalo | Mất token mới, hoặc tin đã gửi bị ghi là lỗi, nếu ứng dụng dừng đúng lúc; hai API thì hỏng token | `ZaloTokenProvider.cs:54-76`, `ZaloDispatchService.cs:102` | Lưu bằng `CancellationToken.None`; đọc lại token dưới khóa trước khi đổi; sửa `docs/09-van-hanh.md:340` | Nhỏ, rồi Vừa | Đã đọc |
| CS-502 | Chưa làm | Trước khi bật email; index khi truy vấn trên 100 ms | Gửi lần lượt, 500 bài mất khoảng 17 phút; quét lượt thi không có index phù hợp | `BE/Submissions/SubmissionEmailService.cs:73-80` | Kiểm tra hạn mức gửi mỗi ngày; thêm index theo `SubmittedAt` | Nhỏ* | Đã đọc; 17 phút là ước tính |
| CS-503 | Chưa làm | Trước khi chạy API thứ hai | Quyền, cờ tự đăng ký, giới hạn request, ảnh, số kết nối và giám sát chỉ đúng với một API | `UserAccessService.cs:14-54`, `RegistrationSettingService.cs:20`, `RateLimiting.cs`, `FileSystemMediaStore.cs`, `FileSystemAnswerImageStore.cs` | Theo `danh-gia-ha-tang.md` mục 3; làm cả CS-501 và CS-110 | Lớn* | Đã đọc |
| CS-504 | Chưa làm | Băng thông hoặc ổ đĩa gần đầy (đo trước) | Ảnh đề cần khoảng 130 Mbps lúc 500 người mở đề; ảnh bài làm khoảng 1,4 GB mỗi kỳ thi | `MediaService.cs:99-109`, `AnswerImageService.cs:170-181` | Thu nhỏ ảnh đề khi tải lên, để Nginx gửi file, nhớ mã ảnh trong bộ nhớ | Vừa | Suy luận |
| CS-505 | Chưa làm | Trên 5.000 câu, hoặc tìm kiếm thường quá 500 ms | Tìm câu hỏi quét toàn bảng, 1,1 giây với 10.000 câu | `BE/Questions/QuestionService.cs:110` | `pg_trgm` và index GIN | Vừa | Đã đo |
| CS-506 | Chưa làm | Một danh sách vượt 100 dòng | Danh sách giáo viên, đề luyện, video, đề và lịch sử của một người lấy cứng 100 dòng, thiếu mà không báo | `ClassPages.tsx:69`, `AdminVideoPages.tsx:405`, `StudentPortal.tsx:102`, `IdentityPages.tsx:666`, `:670` | Tìm ở server khi gõ, hoặc phân trang | Vừa | Đã đọc |
| CS-507 | Chưa làm | Trên khoảng 200.000 lượt thi | Tổng quan đếm lượt thi theo ngày không có index | `ReportQuery.cs:31-39` | Index theo `StartedAt` và `SubmittedAt` | Nhỏ* | Đã đo |
| CS-508 | Chưa làm | Audit log lớn (500.000 dòng: 121 ms) | Đếm toàn bộ audit log mỗi trang | `BE/Admin/ReportService.cs:84` | Index `(Action, CreatedAt DESC)`, đặt thời hạn lưu | Nhỏ* | Đã đo |
| CS-509 | Chưa làm | Đề trên khoảng 3.000 lượt | Trang kết quả nạp mọi kết quả của đề | `BE/Admin/ResultAdminService.cs:188` | Chọn điểm chính thức bằng SQL | Vừa* | Đã đọc |
| CS-510 | Chưa làm | Trên khoảng 1.000 học viên | Tổng quan kế toán không phân trang | `BE/Accounting/AccountingService.cs:64` | Phân trang | Vừa* | Đã đọc |
| CS-511 | Chưa làm | Khi tiện | Import tài khoản có thể chiếm hết CPU trong giờ thi | `BE/Users/UserImportService.cs:97` | Giới hạn bằng nửa số nhân | Nhỏ* | Suy luận |
| CS-512 | Chưa làm | Khi tiện | Import câu hỏi truy vấn từng dòng; import video hỏi YouTube lần lượt | `BE/Questions/QuestionImportService.cs:84`, `:103`, `BE/Videos/VideoImportService.cs:235` | Lấy theo lô; chạy song song tối đa 5 | Nhỏ* | Đã đọc |
| CS-513 | Chưa làm | Khi tiện | Lấy một phiếu lương phải tính cả tháng của mọi giáo viên; mỗi học viên mở trang phải dựng bảng điểm cả lớp | `BE/Payroll/PayrollService.cs:405`, `BE/Students/StudentInsightsService.cs:75`, `:113` | Thêm bộ lọc giáo viên; nhớ đệm bảng điểm 1–5 phút | Nhỏ* | Đã đọc |
| CS-514 | Chưa làm | Khi tiện | Nginx không nén response có header `Via`; hành vi giữ kết nối phụ thuộc phiên bản image | `deploy/nginx`, `docker-compose.yml` | Đặt `gzip_proxied any`, ghim phiên bản image | Nhỏ* | Đã đo việc giữ kết nối |
| CS-515 | Chưa làm | Khi tiện | Các màn tự lưu ngoài màn làm bài chưa có thời gian chờ tối đa, nên một lần lưu bị treo có thể chặn các lần sau | `FE/components/common/autosave.tsx`, `FE/features/attendance/AttendancePage.tsx`, `FE/features/payroll/useCellAutosave.ts` | Đặt thời gian chờ như CS-107; nên làm cùng CS-403 | Nhỏ* | Đã đọc; việc chặn: Suy luận |
| CS-516 | Chưa làm | Khi tiện | Màn hình rộng 320 px, còn dưới 1 phút thì đồng hồ làm bài bị cắt khoảng 20 px. Có từ trước | `FE/styles-exam.css`, `FE/features/attempts/ExamPlayerPage.tsx` | Thu gọn thanh trên ở khổ này | Nhỏ* | DEV báo, TESTER chưa kiểm lại |
| CS-517 | Chưa làm | Khi server có swap | Container chưa giới hạn swap: mỗi container dùng thêm được tới 1,5 GB swap, nên máy có thể chậm trước khi container bị dừng | `docker-compose.yml:59`‡, `:172`‡, `deploy/server/docker-compose.yml` | Đặt `memswap_limit` bằng `mem_limit` | Nhỏ* | Đã đọc |

## Công nghệ ngoài

**Chưa thêm Redis hay RabbitMQ.** Các chỗ chậm tìm được đến từ truy vấn, cấu hình và xử lý lỗi. Redis, RabbitMQ, Hangfire và SignalR chỉ được thêm khi có quyết định `D-xx` mới. Các ngưỡng là đề xuất, chỉnh lại sau CS-311.

| Công nghệ | Kết luận | Xem lại khi |
|---|---|---|
| Nơi lưu bản sao ngoài máy | Cần ngay (CS-101) | |
| Kiểm tra từ bên ngoài | Cần ngay (CS-112) | |
| `pg_stat_statements` | Cần ngay (CS-110) | |
| Redis | Khi đạt ngưỡng | Từ 2 API và cần dùng chung quyền hoặc giới hạn request; hoặc đã sửa truy vấn mà CPU database vẫn trên 70% liên tục 5 phút, chủ yếu do đọc |
| PgBouncer | Khi đạt ngưỡng | Tổng pool của các API vượt 80% `max_connections` |
| CDN | Khi đạt ngưỡng | Băng thông ra vượt 70% lúc mở đề, sau khi đã thu nhỏ ảnh |
| Object storage làm kho ảnh chính | Khi đạt ngưỡng | API chạy trên 2 máy, hoặc ảnh chiếm trên 50% ổ đĩa |
| Lưu WAL (pgBackRest, WAL-G) | Khi đạt ngưỡng | Một lần dump lâu hơn 1 phút |
| Prometheus, Grafana | Khi đạt ngưỡng | Từ 2 API, hoặc sự cố lặp lại mà log không giải thích được |
| RabbitMQ | Không cần | Có hệ thống riêng khác cần nhận sự kiện, hoặc việc chờ quá 1 phút do chính hàng đợi |
| Hangfire | Không cần | Trên khoảng 5 loại việc nền cần lịch, thử lại và màn quản lý |
| SignalR | Không cần | Cần giám sát phòng thi với độ trễ dưới 5 giây |
| Elasticsearch | Không cần | Đã dùng `pg_trgm` mà tìm kiếm vẫn trên 500 ms |

## Câu hỏi chờ người dùng

1. *Đã trả lời ngày 25/12/2026:* sclass.vn đi qua Cloudflare Tunnel (CS-109, CS-113, D-103). Chưa biết `cloudflared` chạy ở đâu trên server; cách tìm ở `docs/09-van-hanh.md` mục 5.10.
2. Trên server đã có sao lưu nào đặt ngoài repo chưa? Dùng máy hoặc dịch vụ nào để chứa bản sao? Cần cho CS-101.
3. Đề bốc ngẫu nhiên thật thường có bao nhiêu quy tắc, mỗi quy tắc bao nhiêu câu? Cho biết CS-102 gấp đến đâu.
4. Kỳ thi đông nhất sắp tới có khoảng bao nhiêu người, ngày nào, thi chung một mạng hay ở nhà? Quyết định hạn của Đợt 1.
5. Ô "Số lượng đề thi" có đúng là chỉ đếm đề của trung tâm? Cần cho CS-203.
6. Người chưa đăng nhập được gửi tối đa 3000 request mỗi phút từ một IP, có đồng ý không? (D-99)
7. Giữ mọi bản sao lưu trong 48 giờ, sau đó mỗi ngày một bản trong 30 ngày, có đủ không? (D-100)
8. Server thật có bao nhiêu RAM? Mặc định đang tính cho máy 4 GB. (D-102)
9. Ảnh bài làm của tài khoản hoặc đề đã xóa được giữ trong bản sao lưu bao lâu? Cần cho CS-225.

## Nguồn

Số đo và lý do chi tiết nằm trong các báo cáo `danh-gia-*.md`, thư mục `cong-viec\2026-12-24-review-hieu-nang-kien-truc\` của team Trợ lý. Các báo cáo này chỉ có trên máy làm việc, không nằm trong git.
