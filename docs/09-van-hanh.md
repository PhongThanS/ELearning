# 09 — Vận hành và triển khai

## 1. Cấu hình

`appsettings.json` (không chứa bí mật):
```json
{
  "ConnectionStrings": { "DefaultConnection": "" },
  "Jwt": { "Issuer": "ELearning", "Audience": "ELearning.Web", "AccessTokenMinutes": 15, "RefreshTokenDays": 7, "SessionMaxHours": 12, "RememberMeDays": 30 },
  "Auth": { "AllowSelfRegistration": false, "LockoutMaxFailedAttempts": 5, "LockoutMinutes": 15, "RefreshReuseGraceSeconds": 30 },
  "Exam": { "SubmitGraceSeconds": 30, "ExpirationSweepIntervalSeconds": 60, "ExpirationSweepBatchSize": 100 },
  "App": { "BusinessTimeZone": "Asia/Ho_Chi_Minh", "PublicOrigin": "https://elearning.example.vn", "CombinedCommentFrom": "2026-12-22" },
  "Media": { "RootPath": "media", "MaxBytes": 2097152, "LinkLifetimeHours": 6 },
  "Email": { "Mode": "OFF", "Port": "587", "Security": "STARTTLS", "FromName": "SClass" },
  "Monitoring": { "ErrorRateWindowMinutes": 5, "ErrorRatePercent": 1, "ErrorRateMinRequests": 50, "OverdueAttemptMinutes": 5, "SnapshotIntervalSeconds": 60 },
  "RateLimits": { },
  "Seed": { "AdminUserName": "admin", "AdminEmail": "admin@elearning.local" },
  "ReverseProxy": { "KnownProxies": [], "KnownNetworks": [] },
  "Serilog": { },
  "AllowedHosts": "*"
}
```

- **Môi trường:** `appsettings.{Development|Staging|Production}.json`.
- **Bí mật** (`ConnectionStrings:DefaultConnection`, `Jwt:SigningKey`):
  - Dev: `dotnet user-secrets`.
  - Server: biến môi trường (`Jwt__SigningKey`) hoặc secret store của nền tảng triển khai.
  - **Không commit bí mật vào Git.**
- Options được bind vào class có validation (`ValidateDataAnnotations().ValidateOnStart()`). Thiếu `Jwt:SigningKey` hoặc khóa ngắn hơn 32 byte thì ứng dụng **không khởi động**.
- Chuỗi kết nối (PostgreSQL, định dạng Npgsql). Mặc định cho dev trong `appsettings.Development.json`:
  `Host=localhost;Port=5432;Database=elearning_db;Username=postgres;Password=postgres;Include Error Detail=true`
  Máy khác thì ghi đè bằng user-secrets hoặc biến môi trường `ConnectionStrings__DefaultConnection`.
- `Include Error Detail=true` đưa giá trị dữ liệu vào thông báo lỗi của PostgreSQL (và vào log API), nên chỉ bật ở dev. Các file compose không bật.
- Gửi tin Zalo: section `Zalo` (mặc định tắt) — xem mục 7b.
- Email bài nộp: section `Email` (mặc định `Mode = OFF`) — xem mục 5.5. Khối trên chỉ ghi các khóa chính; còn `Email:Host`, `Username`, `Password`, `From` (đặt bằng biến môi trường), `WorkerEnabled`, `PollSeconds` (15), `BatchSize` (50).
- Tùy chọn ít dùng: `Exam:ExpirationWorkerEnabled` (tắt job tự nộp trên một instance), `Monitoring:SnapshotEnabled`.
- `QuestionSimilarity` (D-104, D-105, mục 5.11): `WorkerEnabled` (true), `BatchSize` (100 câu mỗi lô tính dữ liệu so trùng), `PairBatchSize` (20 câu mỗi lô dò cặp), `RestFactor` (9: sau mỗi lô nghỉ gấp 9 lần thời gian lô vừa chạy), `BatchPauseMs` (nghỉ ít nhất 200 ms), `BusyAttemptCount` (30: từ chừng này lượt đang làm bài thì mỗi `PollSeconds` chỉ dò cặp một câu), `PollSeconds` (60), `MinSimilarity` (70: lưu cặp gần giống từ mức này; đổi thì chỉ áp cho câu được dò sau đó).
- `UserRetention:DeleteLockedAfterDays` (mặc định 90, 0 = tắt), `UserRetention:SweepIntervalMinutes` (360), `UserRetention:BatchSize` (100): tự động **xóa vĩnh viễn** tài khoản khóa quá hạn cùng toàn bộ bài thi, điểm, điểm danh của họ (D-41). Muốn giữ lịch sử của học sinh nghỉ thì đặt 0 hoặc không khóa tài khoản.

## 2. Thứ tự khởi động backend

```text
Tạo builder
→ Cấu hình + validate options
→ Serilog
→ DbContext (EnableRetryOnFailure, converter UTC/enum)
→ TimeProvider.System
→ Xác thực (JWT) → Phân quyền (policy theo permission, FallbackPolicy)
→ Application services, validators, graders
→ BackgroundService: AttemptExpirationWorker, MonitoringSnapshotWorker, ZaloSendWorker (D-45),
                     SubmissionEmailWorker (D-80), LockedUserCleanupWorker (D-41),
                     QuestionFingerprintWorker (D-104, D-105)
→ Rate limiter, ForwardedHeaders, CORS (nếu cần), OpenAPI (không bật ở Production)
→ Health checks
→ Build
→ Middleware: ForwardedHeaders → ExceptionHandling → HSTS/HTTPS → Serilog request logging
             → Authentication (JwtBearer + kiểm tra user/SecurityStamp) → RateLimiter → Authorization
→ MapControllers, MapHealthChecks
→ Run
```

## 3. Chạy local

**Cách khuyến nghị:**
- PostgreSQL 17 cài trên máy hoặc chạy trong Docker (`docker run -d --name elearning-pg -e POSTGRES_PASSWORD=postgres -p 5432:5432 postgres:17-alpine`).
- Tạo schema: `dotnet ef database update -p src/ELearning.Infrastructure -s src/ELearning.Api` (trong `backend/`).
- API chạy bằng `dotnet run --project src/ELearning.Api --launch-profile http` (cổng 5136), hoặc từ Visual Studio / `dotnet watch`.
- Frontend chạy bằng `npm run dev` (cổng 5173; Vite proxy `/api` và `/health` → `http://localhost:5136`).

`docker-compose.yml` ở gốc repo chạy cả hệ thống (`postgres`, `migrate`, `db-role`, `seed`, `media-init`, `api`, `web`, `monitor`) ở chế độ Production, dùng khi muốn chạy thử cả stack (mục 5.1).

Seed dữ liệu cho Development (tự chạy mỗi lần API khởi động ở Development):
- Tài khoản `admin` (`Seed:AdminPassword`), `teacher01`, `student01`, `student02` (`Seed:DevPassword`; riêng `teacher01` dùng mật khẩu dev cố định trong `DatabaseSeeder`); tất cả có `MustChangePassword = false`. Mật khẩu dev mặc định nằm trong `appsettings.Development.json`.
- Nhóm `DEMO`, gồm `student01` và `student02`.
- Chuyên đề demo và câu hỏi demo (`DemoQuestions`).
- Đề demo "C# Basic": 10 câu, có code block, 60 phút, đạt 50%, 3 lượt, `AccessMode = ASSIGNED` gán nhóm `DEMO`, đã publish.

**Dữ liệu demo** (máy dev / Docker local): `ADMIN_PASSWORD='...' node deploy/scripts/demo-data.mjs` tạo qua API 5 danh mục, 41 câu hỏi đủ 5 loại, 24 học viên `demo.hs01…demo.hs24` (mật khẩu chung: biến `DEMO_STUDENT_PASSWORD`, mặc định ghi trong script), 1 nhóm, 5 lớp học (có học viên thuộc nhiều lớp, một lớp đã tắt) và 7 đề ở các trạng thái: đang mở có lượt đã nộp / đang làm, nhiều lượt, có tự luận chờ chấm, PUBLIC, đã đóng, sắp diễn ra, bản nháp. Chạy lại được: thứ đã có thì dùng lại, đề đã có thì bỏ qua.

**Không bao giờ chạy seed dev ở Production.** Production chỉ seed role, permission và một tài khoản admin khởi tạo; mật khẩu lấy từ biến môi trường, và `MustChangePassword = true`.

## 4. Migration

- EF Core migrations nằm trong `ELearning.Infrastructure/Persistence/Migrations`.
- Dev: `dotnet ef database update`.
- **Staging / Production:**
  - Migration bundle (`dotnet ef migrations bundle`) được build thành image `elearning-migrator` (`backend/Dockerfile`, target `migrator`).
  - Service `migrate` trong compose chạy bundle **trước** khi API mới khởi động; lỗi thì các service sau không chạy.
- **Không gọi `Database.Migrate()` lúc khởi động** ở Staging / Production, vì nhiều instance sẽ chạy migration cùng lúc, và tài khoản ứng dụng không nên có quyền DDL.
- Migration phải tương thích ngược với phiên bản API đang chạy (mở rộng trước, thu hẹp sau). Không đổi tên cột hay xóa cột trong cùng một lần deploy.
- **Tài khoản DB (D-101, CS-115):**

  | Tài khoản | Ai dùng | Quyền |
  |---|---|---|
  | `POSTGRES_USER` (`postgres`) | `migrate`, `db-role`, sao lưu và khôi phục, người vận hành | Quản trị |
  | `DB_APP_USER` (`elearning_app`) | `seed`, `api` | Đọc, thêm, sửa, xóa dữ liệu; không đổi được cấu trúc bảng, không đọc được file trên máy chủ. `__EFMigrationsHistory` chỉ đọc |

  - Service `db-role` tạo tài khoản và cấp quyền sau `migrate`, chạy lại ở mỗi lần `docker compose up -d` nên bảng mới luôn có quyền.
  - **`.env` cũ chưa có `DB_APP_USER` và `DB_APP_PASSWORD`** thì API vẫn chạy bằng tài khoản quản trị, kèm cảnh báo ở cuối `load-images.sh`, `update.ps1` và trong `docker compose logs db-role`. Chuyển sang tài khoản riêng: thêm hai dòng đó vào `.env` (mật khẩu: `openssl rand -hex 24`), rồi `docker compose up -d` (server HTTPS trực tiếp: xem `COMPOSE_FILE` ở mục 5.1 trước). Chỉ đặt một trong hai dòng thì `db-role` báo lỗi và API không khởi động.
  - Đổi mật khẩu: sửa `DB_APP_PASSWORD`, rồi `docker compose up -d` (server HTTPS trực tiếp: xem `COMPOSE_FILE` ở mục 5.1 trước).
  - Code API không được tạo hay sửa bảng lúc chạy; mọi thay đổi cấu trúc nằm trong migration. API test chạy bằng tài khoản có đúng các quyền này. Cần thêm quyền thì sửa cả `db-role` ở hai file compose và `SqlServerTestDatabase.CreateAppUserAsync`.
  - Lùi về bản cũ: image API cũ chạy được với tài khoản mới (chỉ ghi một cảnh báo khi không tạo được bảng `SystemSettings` đã có sẵn).
- Lịch sử migration bắt đầu từ `InitialPostgreSql`; database SQL Server cũ không nâng cấp được bằng migration.

## 5. Kiến trúc triển khai

```text
Internet
   ↓ HTTPS
Nginx (TLS, gzip, CSP/HSTS headers, rate limit thô)
   ├── /          → file tĩnh React (index.html không cache; asset có hash cache 1 năm)
   └── /api, /health → ASP.NET Core (Kestrel, HTTP nội bộ)
                          ↓
                      PostgreSQL 17  (+ thư mục MEDIA_DIR trên đĩa: ảnh câu hỏi, ảnh bài làm trong answers/)
```

sclass.vn đi qua **Cloudflare Tunnel**: HTTPS do Cloudflare lo, Nginx chạy HTTP. `cloudflared` chạy trên máy chủ, hoặc là service `tunnel` trong `deploy/server/docker-compose.yml` (`docker-compose.yml` ở gốc repo không có service này). Bắt buộc đặt `TUNNEL_IP`, xem mục 5.10.

- Frontend và API **cùng domain** (D-15).
- Nginx gửi `X-Forwarded-For` / `X-Forwarded-Proto`; API cấu hình `ForwardedHeaders` với `KnownNetworks`.
- Trang lỗi tĩnh (502/503) không để lộ thông tin nội bộ.
- **Chỉ scale API ngang khi thực sự cần.** Khi chạy nhiều instance:
  - Cache permission / trạng thái user phải chuyển sang Redis, hoặc giảm TTL xuống 30 giây.
  - Rate limit chuyển sang Nginx hoặc dùng store dùng chung.
  - `AttemptExpirationWorker` chạy ở mọi instance vẫn an toàn nhờ chuyển trạng thái nguyên tử. Có thể thêm `pg_try_advisory_lock` để giảm tranh chấp. Mỗi vòng quét lặp theo lô `Exam:ExpirationSweepBatchSize` tới khi hết lượt quá hạn.
  - Refresh token không phụ thuộc instance, vì trạng thái nằm trong DB.
- **Khung giờ deploy:** không deploy khi có đề đang mở theo lịch. Admin xem được lịch đề trong dashboard.

### 5.1 Triển khai bằng Docker Compose (M10, đã làm)

```text
docker-compose.yml          postgres → migrate → db-role → seed → media-init → api → web → monitor (build từ mã nguồn)
docker-compose.prod.yml     override: Nginx HTTPS (80 → 443, HSTS), gắn chứng chỉ
deploy/server/              compose cho máy chủ chỉ kéo image (+ docker-compose.https.yml, update.ps1, tunnel)
backend/Dockerfile          target api (aspnet, user không phải root) và migrator (EF migration bundle)
frontend/elearning-web/Dockerfile   build Vite → nginx (template envsubst)
deploy/nginx/               cấu hình Nginx: header bảo mật, cache, proxy /api, trang lỗi tĩnh
deploy/scripts/             backup.sh, restore.sh, restore-test.sh (mục 6); monitor.sh, notify.sh (mục 7); media-sync.sh, prune-backups.sh, lib.sh, demo-data.mjs
.env.example                mọi bí mật / tham số (sao chép thành .env, không commit)
```

**Chạy thử trên một máy:**
```bash
cp .env.example .env        # đổi toàn bộ mật khẩu / khóa
docker compose up -d --build
# http://localhost:8080 — đăng nhập admin / ADMIN_INITIAL_PASSWORD, đổi mật khẩu lần đầu
```

**Thứ tự khởi động** (mỗi bước chỉ chạy khi bước trước thành công):
1. `postgres` healthy (`pg_isready`). Dữ liệu nằm ở volume `pgdata`; `BACKUP_DIR` được gắn vào `/backups` trong container.
2. `migrate`: migration bundle, kết nối bằng `POSTGRES_USER`.
3. `db-role`: tạo tài khoản riêng của API và cấp quyền (mục 4).
4. `seed`: `--seed` (role, permission, admin khởi tạo), rồi thoát.
5. `media-init`: đặt quyền thư mục ảnh `MEDIA_DIR` (gắn vào `/var/lib/elearning/media`) cho user của API (uid 1654), kể cả file chép lại khi khôi phục.
6. `api` (Kestrel HTTP 8080, chỉ trong mạng nội bộ) và `web` (Nginx, cổng `HTTP_PORT`).
7. `monitor` (mục 7.1). Trên máy chủ có thêm `tunnel` khi bật `COMPOSE_PROFILES=tunnel`.

**Production có HTTPS trực tiếp:** đặt `fullchain.pem`, `privkey.pem` vào `deploy/certs/`, đặt `SERVER_NAME`, `PUBLIC_ORIGIN=https://<domain>` và dòng sau trong `.env`, rồi `docker compose up -d --build`:

```bash
COMPOSE_FILE=docker-compose.yml:docker-compose.prod.yml
```

> **Thiếu dòng `COMPOSE_FILE` thì mọi lệnh `docker compose up -d` trong tài liệu này chỉ đọc file gốc: `web` được tạo lại ở cổng `HTTP_PORT` và trang HTTPS (cổng 443) ngừng chạy.** Lỡ rồi thì thêm dòng đó và chạy lại `docker compose up -d`.

- Kiểm tra trước khi chạy: `docker compose config web | grep published` phải có `443`.
- Server có `docker-compose.override.yml` thì nối thêm `:docker-compose.override.yml`, vì khi đã đặt `COMPOSE_FILE` thì file này không còn được tự nạp.
- Máy chủ kéo image dùng `docker-compose.https.yml` thay cho `docker-compose.prod.yml`. Trên Windows ngăn cách bằng `;` thay cho `:`.
- `load-images.sh` và `update.sh` tự chọn file nên không phụ thuộc dòng này.
- **Đi qua Cloudflare Tunnel, hoặc TLS kết thúc ở load balancer phía trước:** không đặt dòng này, giữ cấu hình HTTP. Tunnel thì đặt `TUNNEL_IP` (mục 5.10). Load balancer khác không gửi `CF-Connecting-IP`, nên phải sửa phần này trong `deploy/nginx/conf.d/default.conf.template`.

**Máy chủ chỉ kéo image (không cần mã nguồn):** GitHub Actions `release.yml` build `elearning-api`, `elearning-migrator`, `elearning-web`, `elearning-monitor` và đẩy lên `ghcr.io/phongthans/*` (tag `latest`, `sha-xxxxxxx`, `x.y.z` khi đẩy tag `v*`). Máy chủ chỉ cần thư mục `deploy/server/` (compose + `.env`) rồi `docker compose pull && docker compose up -d`; chi tiết `deploy/server/README.md`. Template HTTPS và script giám sát nằm sẵn trong image.

**Máy chủ Linux, build ở máy dev (cập nhật một cú bấm):** server giữ bản clone ở `/opt/elearning`; trên máy dev Windows bấm `deploy\linux\deploy.cmd` để build 3 image `linux/amd64`, `git push`, gửi image bằng `scp` rồi chạy `deploy/linux/load-images.sh` trên server qua SSH (`git reset --hard` → sao lưu `pg_dump` → `docker load` → `docker compose up -d --no-build` → chờ `/health/ready`; image cũ giữ tag `prev`). `deploy/linux/update.sh` (build trên server) chỉ là cách dự phòng. Mỗi người dùng khóa SSH riêng; cài đặt và quy trình ở `deploy/linux/README.md`.

**Cập nhật phiên bản:**
- Server HTTPS trực tiếp: `.env` phải có `COMPOSE_FILE` (ở trên) trước khi chạy các lệnh dưới đây.
- Build từ mã nguồn: `docker compose build` → `docker compose up -d`.
- Máy chủ kéo image: `docker compose pull && docker compose up -d`, hoặc trên Windows chạy `update.cmd` / `update.ps1` (chờ GitHub Actions build xong image của commit mới nhất → `pg_dump` database vào `BACKUP_DIR/before-update-*.dump`, giữ 10 bản → tải compose mới → pull → up → kiểm tra `/health/ready` và đúng phiên bản).
- `migrate` / `seed` chạy lại (idempotent) trước khi `api` mới khởi động. Không deploy khi có đề đang mở (mục 5).
- Quay lại bản cũ: đặt `IMAGE_TAG=sha-xxxxxxx` trong `.env` rồi pull + up (chỉ khi migration của bản mới còn tương thích).

**Ghi chú:**
- API tin `X-Forwarded-For` chỉ từ mạng compose `172.28.0.0/24` (`ReverseProxy:KnownNetworks`); Nginx **ghi đè** header này bằng IP thật của client, nên client không giả mạo được IP (rate limit theo IP phụ thuộc vào điều này). Sau Cloudflare Tunnel, IP thật lấy theo mục 5.10.
- Nginx: CSP `default-src 'self'` (chỉ `style-src` có `'unsafe-inline'` cho thuộc tính style của React), `X-Frame-Options DENY`, `nosniff`, HSTS chỉ qua HTTPS; `index.html` không cache, `/assets/*` cache 1 năm; `client_max_body_size 6m` cho import Excel, riêng `/api/questions/import-markdown/docx-*` (file đề Word, API nhận tối đa 30 MB) là `31m` và đường tải ảnh bài làm `/api/student/attempts/{id}/questions/{id}/images` (D-80, API nhận tối đa 10 MB mỗi ảnh) là `11m`, đường nạp ảnh đã chữa `/api/admin/attempts/{id}/questions/{id}/manual-grade/with-images` (D-95, tổng ảnh tối đa 30 MB) là `31m`; rate limit thô 200 request/giây/IP cho `/api`, trừ hai đường xem ảnh qua URL đã ký `/api/media/` và `/api/attempt-images/`; trang 50x tĩnh.
- **Docker Desktop (Windows / Mac) chuyển tiếp cổng qua proxy**, nên mọi client hiện ra cùng một IP gateway (`172.28.0.1`) → rate limit theo IP gom chung. Chỉ dùng để chạy thử; máy chủ Linux (Docker Engine) giữ nguyên IP thật của client.
- CI (`docker.yml`) dựng cả stack này trên mỗi thay đổi liên quan: kiểm tra file compose, build image, IP và giao thức của khách qua tunnel (`deploy/nginx/test/run.sh`, chạy được trên máy dev có Docker), `/health/ready`, header CSP, `/health/alerts` bị chặn từ ngoài, một vòng `monitor`, và 4 kịch bản k6 ở chế độ smoke.
- Image `postgres:17-alpine`; không có giới hạn dung lượng theo license như SQL Server Express.

### 5.4 Mốc ghép nhận xét riêng và nhận xét nhóm (D-77)

`App:CombinedCommentFrom` (biến `App__CombinedCommentFrom`; trong `.env` của Docker Compose là `COMBINED_COMMENT_FROM`, dạng `yyyy-MM-dd`): từ **ngày học** này, báo cáo và tin Zalo in cả nhận xét riêng lẫn nhận xét nhóm. Buổi trước mốc giữ cách cũ.

Lần đầu deploy bản có D-77, trên **từng** môi trường:

1. Đặt mốc bằng **ngày deploy**, không dựa vào giá trị mặc định 2026-12-22.
2. Trước khi deploy, chạy câu dưới đây. Có dòng nào nghĩa là đã có buổi từ ngày đó trở đi với nhận xét riêng đang ẩn: đặt mốc là ngày sau ngày học lớn nhất tìm thấy.

```sql
SELECT s."SessionDate", count(*)
FROM "AttendanceRecords" r JOIN "AttendanceSessions" s ON s."Id" = r."SessionId"
WHERE r."Level" IS NOT NULL AND r."Note" IS NOT NULL AND s."SessionDate" >= DATE '<ngày deploy>'
GROUP BY s."SessionDate" ORDER BY s."SessionDate";
```

Đã dùng rồi thì **không lùi mốc về trước**: nhận xét riêng cũ đang ẩn sẽ hiện ra cho phụ huynh.

### 5.5 Email bài nộp cho giáo viên chủ nhiệm (D-80)

Mặc định **tắt**. Quy tắc gửi: `02` mục 2.4. Cấu hình trong `.env`, rồi chạy `docker compose up -d api`:

| Biến | Mặc định | Ý nghĩa |
|---|---|---|
| `EMAIL_MODE` | `OFF` | `OFF` không gửi; `LOG` chạy thử, chỉ ghi log; `SMTP` gửi thật |
| `SMTP_HOST` | trống | Máy chủ gửi, ví dụ `smtp.example.com` |
| `SMTP_PORT` | `587` | |
| `SMTP_SECURITY` | `STARTTLS` | `STARTTLS` (thường cổng 587), `SSL` (thường cổng 465), `NONE` (chỉ trong mạng nội bộ) |
| `SMTP_USERNAME`, `SMTP_PASSWORD` | trống | Mật khẩu có `$` hoặc `#` thì đặt trong nháy đơn. Không commit, không gửi qua chat |
| `SMTP_FROM`, `SMTP_FROM_NAME` | trống, `SClass` | Địa chỉ và tên người gửi |

Các bước bật lần đầu:

1. Kiểm tra email của **mọi** giáo viên chủ nhiệm: hệ thống không xác minh địa chỉ, sai thì bài và ảnh của học sinh tới nhầm người.
2. Đặt `EMAIL_MODE=LOG`, nộp thử một bài, tìm dòng "Email bài nộp (chỉ ghi log)" trong `docker compose logs api`.
3. Điền `SMTP_*`, đặt `EMAIL_MODE=SMTP`, nộp thử một bài mới. Bài nộp trong lúc `OFF` ở 24 giờ gần nhất **cũng được gửi** khi bật; bài đã ghi `LOG_ONLY` thì không tự gửi.

- Thiếu hoặc sai cấu hình: API vẫn chạy, nộp bài không bị ảnh hưởng; email coi như `OFF`, log có cảnh báo nêu tên biến sai (không kèm giá trị).
- Theo dõi: cột "Email giáo viên" ở tab Lượt thi, hoặc `SELECT "Status", "ErrorCode", count(*) FROM "SubmissionEmails" GROUP BY 1, 2;`
- `Email__WorkerEnabled=false` tắt job trên một instance. Nhiều instance chạy cùng lúc vẫn không gửi trùng.

**Ảnh bài làm** nằm ở `MEDIA_DIR/answers/`, sao lưu cùng `MEDIA_DIR`. Khác ảnh đề, đây là dữ liệu riêng tư: hạn chế quyền đọc thư mục này và bản sao lưu. `media-sync.sh` chỉ thêm, không xóa, nên ảnh của tài khoản đã xóa (D-41) vẫn còn trong bản sao lưu cho tới khi dọn tay. Nginx có location riêng 11 MB cho đường tải ảnh bài làm.

**Ảnh đã chữa (D-95)** nằm chung `MEDIA_DIR/answers/` nên theo cùng cách sao lưu; mỗi lần nạp lại ảnh thì file cũ vẫn giữ, thư mục chỉ lớn thêm. Gói tải về được ghi ra thư mục tạm của container `api` rồi tự xóa.
- **Khi lùi về bản trước D-95:** chỉ đổi image, không lùi migration `GradedAnswerImages` (lùi là mất ảnh đã chữa). Bản cũ không hiện ảnh đã chữa, và không xóa được đề hoặc tài khoản có ảnh đã chữa vì khóa ngoại chặn; dữ liệu không mất.

### 5.6 Quyền chấm tự luận của giáo viên (D-90, D-92)

- Lần deploy đầu tiên có D-90, migration dữ liệu `TeacherGradesEssays` thêm quyền `Attempt.Grade` cho vai trò `TEACHER`. Nó chỉ chạy một lần: quản trị bỏ quyền sau đó thì không bị cấp lại.
- Từ D-92, ai có quyền này chấm được bài của mọi lớp, nên không cần điền chủ nhiệm để chấm. Vẫn phải điền **Giáo viên chủ nhiệm** cho Điểm danh, Zalo và email bài nộp.
- Bản cài mới không cấp sẵn quyền cho vai trò Trợ giảng (D-42): muốn trợ giảng chấm thì tích quyền "Chấm tay câu tự luận" ở trang Vai trò & quyền.
- **Khi lùi về bản có D-90 nhưng chưa có D-92:** chỉ đổi image, không phải gỡ quyền; giáo viên lại chỉ chấm được lớp mình chủ nhiệm. Dữ liệu đề luyện: mục 5.8.
- **Khi lùi về bản trước D-90:**
  1. Bỏ quyền "Chấm tay câu tự luận" (`Attempt.Grade`) khỏi vai trò Giáo viên ở trang Vai trò & quyền, **trước** khi đổi image. Bản cũ không giới hạn theo lớp, nên giáo viên còn quyền sẽ chấm được bài của mọi học sinh.
  2. Đổi image. **Không lùi migration:** `ExamSlugs` (mục 5.7) nằm sau `TeacherGradesEssays`, nên lùi migration này sẽ gỡ luôn địa chỉ theo tên của mọi đề.
  3. Khi lên lại bản mới, tích lại quyền cho vai trò Giáo viên bằng tay: migration đã chạy rồi nên không tự cấp lại.

### 5.7 Địa chỉ đề theo tên (D-91)

Migration `ExamSlugs` chỉ thêm hai cột cho phép null vào `Exams`. Bước `seed` điền slug cho các đề đã phát hành trước đó, đề tạo trước được xét trước; chạy lại thì bỏ qua đề đã có slug. Có đề được điền thì log của `seed` ghi "Đã đặt địa chỉ theo tên cho … đề".

Sau khi deploy, kiểm `migrate` và `seed` đều thoát mã 0, và câu dưới đây trả về 0:

```sql
SELECT count(*) FROM "Exams" WHERE "Status" <> 'DRAFT' AND "OwnerUserId" IS NULL AND "Slug" IS NULL;
```

**Khi lùi về bản trước D-91:**
- Gỡ quyền chấm tự luận của Giáo viên trước (mục 5.6), rồi chỉ đổi image. **Không lùi migration `ExamSlugs`**: hai cột cho phép null nên bản cũ không cần biết tới. Gỡ cột là mất slug; lên lại thì slug sinh lại theo tên hiện tại và có thể khác link đã gửi.
- Link theo tên đã gửi học sinh **không mở được** cho tới khi lên lại bản mới. Link mã dài không ảnh hưởng; cần gửi gấp thì sao chép lại link từ trang quản trị.
- Đề phát hành trong lúc chạy bản cũ được điền slug ở lần `seed` của bản mới.

### 5.8 Chuyển đề luyện cũ sang chấm tự luận (D-94)

Migration dữ liệu `20261224051331_ConvertPracticeEssayGrading` chạy một lần ở bước `migrate`, trong một transaction. Quy tắc: `02` mục 2.3; bảng lưu giá trị cũ: `04b` mục 2.2.

**Trước khi deploy:**
- Báo trước cho giáo viên và học sinh: số đỏ tăng mạnh, bài luyện cũ có làm tự luận tạm ẩn điểm, bài bỏ trống tự luận giảm % và có thể thành Chưa đạt.
- Chọn lúc không có lượt nào lưu câu trả lời trong 15 phút gần nhất. Không chờ hết lượt đang làm được, vì đề luyện không tính giờ nên lượt có thể treo rất lâu.
- Trên server, gắn tag riêng cho image đang chạy. Tag `prev` bị ghi đè ở mỗi lần chạy `deploy.cmd`, kể cả lần chạy lại hoặc bản sửa nhỏ sau đó, nên không dựa vào nó để lùi qua D-94. Ghi lại cả commit đang chạy (`git -C /opt/elearning rev-parse HEAD`):

```bash
for n in api web migrator; do docker tag elearning-$n:local elearning-$n:truoc-d94; done
```

**Nếu `migrate` lỗi khi deploy:** API cũ đã dừng nên trang không phục vụ cho tới khi xử lý xong. Migration chạy trong một transaction, lỗi thì dữ liệu chưa đổi. Trên server, xem log rồi chạy lại. **Không** chạy lại `deploy.cmd`:

```bash
cd /opt/elearning
docker compose logs migrate
docker compose up -d --no-build   # server HTTPS trực tiếp: .env phải có COMPOSE_FILE (mục 5.1)
```

**Sau khi deploy:** `migrate` thoát mã 0, rồi đối chiếu số phiên bản đã chuyển và số lượt chờ chấm:

```sql
SELECT "Status", count(*) FROM "EssayConversionVersions" GROUP BY "Status";
-- Lượt đã hủy cũng được tính lại nên phải loại ra
SELECT count(*) FROM "ExamResults" r
JOIN "EssayConversionResults" c ON c."ExamResultId" = r."Id"
JOIN "ExamAttempts" a ON a."Id" = r."AttemptId" AND a."Status" <> 'CANCELLED'
WHERE r."PendingManualCount" > 0;
```

**Quay lại điểm cũ** (sao lưu `pg_dump` trước):

| Cách | Khi nào | Làm |
|---|---|---|
| Lùi cả code | Bản mới lỗi | Đổi về image `truoc-d94` **trước**, rồi chạy `essay-conversion-revert-with-old-code.sql`. File này xóa dòng của migration trong `__EFMigrationsHistory`, nên lên lại bản mới thì chuyển đổi chạy lại |
| Chỉ trả điểm | Giữ code mới | Chạy `essay-conversion-revert-keep-new-code.sql`. File này giữ dòng trong `__EFMigrationsHistory`, nên lần `migrate` sau không chuyển lại |

Hai file nằm ở `backend/src/ELearning.Infrastructure/Persistence/Migrations/Scripts/`. Chỉ chạy **một** trong hai, ở thư mục `/opt/elearning` trên server, sau khi sao lưu:

```bash
docker compose exec -T postgres pg_dump -U postgres -d elearning_db -Fc -f /backups/before-essay-revert-$(date +%Y%m%d-%H%M).dump
```

Cách 1, lùi cả code: đổi về image cũ theo `deploy/linux/README.md` trước, thay tag `prev` trong lệnh ở đó bằng `truoc-d94`. Bước đó đưa mã nguồn trên server về commit cũ, chưa có file SQL, nên lấy file từ commit của bản mới:

```bash
set -o pipefail
git show <commit bản mới>:backend/src/ELearning.Infrastructure/Persistence/Migrations/Scripts/essay-conversion-revert-with-old-code.sql \
  | docker compose exec -T postgres psql -U postgres -d elearning_db -v ON_ERROR_STOP=1
```

Cách 2, chỉ trả điểm và giữ code mới:

```bash
docker compose exec -T postgres psql -U postgres -d elearning_db -v ON_ERROR_STOP=1 \
  < backend/src/ELearning.Infrastructure/Persistence/Migrations/Scripts/essay-conversion-revert-keep-new-code.sql
```

> **Cấm lùi bằng `dotnet ef database update <migration cũ>`** (hoặc migration bundle với tên migration cũ). Migration `GradedAnswerImages` nằm sau, nên lệnh đó gỡ nó trước và **mất toàn bộ dữ liệu ảnh đã chữa**.

- Mỗi file chạy trong một transaction: lỗi thì không đổi gì. Báo "Không có dữ liệu chuyển đổi để quay lại" nghĩa là đã quay lại rồi hoặc chưa từng chuyển.
- Kết quả cũ trả đúng giá trị trước chuyển đổi, kể cả khi giáo viên đã chấm. Lượt nộp sau chuyển đổi, và kết quả có sửa đáp án sau đó, được tính lại theo `NONE`. Riêng lượt bốc toàn câu tự luận không có điểm nào theo `NONE` (`MaxScore` phải lớn hơn 0) nên giữ nguyên kết quả đang có.
- Điểm và nhận xét giáo viên đã chấm vẫn giữ trong dữ liệu, chỉ không tính vào điểm; chuyển lại thì được dùng lại.
- Bản nháp đã chuyển rồi được phát hành, và phiên bản tạo sau chuyển đổi, giữ nguyên `MANUAL`.
- Khôi phục từ `pg_dump` chỉ là cách cuối, vì mất mọi bài nộp sau lúc deploy.

### 5.9 Bộ nhớ, kết nối và truy vấn chậm

Đặt trong `.env`; mặc định dành cho máy **4 GB RAM**. Đổi xong chạy `docker compose up -d` (server HTTPS trực tiếp: xem `COMPOSE_FILE` ở mục 5.1 trước). PostgreSQL khởi động lại, nên không làm khi có đề đang mở.

| RAM của máy | `POSTGRES_SHARED_BUFFERS` | `POSTGRES_EFFECTIVE_CACHE_SIZE` | `POSTGRES_MEMORY_LIMIT` | `API_MEMORY_LIMIT` |
|---|---|---|---|---|
| 2 GB | `256MB` | `512MB` | `768m` | `768m` |
| 4 GB (mặc định) | `512MB` | `1536MB` | `1536m` | `1536m` |
| 8 GB | `2GB` | `5GB` | `4g` | `2g` |
| 16 GB | `4GB` | `10GB` | `8g` | `4g` |

- Các số là điểm bắt đầu, chưa đo trên server thật. Máy còn chạy việc khác thì chọn dòng thấp hơn.
- Hai điều phải giữ: tổng hai giới hạn không quá 75% RAM; `POSTGRES_SHARED_BUFFERS` không quá một nửa `POSTGRES_MEMORY_LIMIT`, nếu không PostgreSQL bị dừng khi dùng hết phần được cấp. Giới hạn bằng `0` là không giới hạn.
- API vượt giới hạn thì chỉ container `api` khởi động lại. Xem mức đang dùng: `docker stats --no-stream`.
- `DB_MAX_POOL_SIZE` (50): số kết nối tối đa của API. PostgreSQL nhận 100; phần còn lại dành cho sao lưu, migration và `psql`. Chạy thêm API thì tổng của các API không quá 80.

**Truy vấn chậm.** Truy vấn trên `POSTGRES_LOG_SLOW_MS` (500 ms) nằm trong `docker compose logs postgres`, không kèm giá trị tham số vì đó là dữ liệu của người dùng. Khi một câu lệnh **lỗi**, log của container `postgres` vẫn có thể chứa dữ liệu của dòng lỗi (`DETAIL`), nên không gửi log này ra ngoài.

Thống kê cộng dồn dùng `pg_stat_statements`. Tạo extension **một lần** trên mỗi server, trong database `postgres` để không lẫn vào bản sao lưu của ứng dụng:

```bash
docker compose exec -T postgres psql -U postgres -d postgres -c 'CREATE EXTENSION IF NOT EXISTS pg_stat_statements;'
# 10 truy vấn tốn nhiều thời gian nhất
docker compose exec -T postgres psql -U postgres -d postgres -c "SELECT calls, round(mean_exec_time) AS tb_ms, round(total_exec_time) AS tong_ms, left(query, 120) AS truy_van FROM pg_stat_statements ORDER BY total_exec_time DESC LIMIT 10;"
```

### 5.10 IP và giao thức của khách sau Cloudflare Tunnel (D-103)

Mọi request qua tunnel đến Nginx từ cùng một địa chỉ và bằng HTTP. `TUNNEL_IP` trong `.env` cho Nginx biết địa chỉ đó, để lấy IP và giao thức thật của khách từ header của Cloudflare. Thiếu biến này thì trang vẫn chạy, nhưng mọi người dùng chung một giới hạn đăng nhập và request, IP trong audit log sai, cookie phiên thiếu `Secure`.

Chạy mọi lệnh dưới đây trên máy chủ, trong thư mục cài đặt.

**Bước 1. Kiểm tra chứng chỉ:** `ls deploy/certs/fullchain.pem` (bản kéo image: `ls certs/fullchain.pem`). **Có file này thì dừng lại, hỏi người phát triển.** Server có cả tunnel lẫn chứng chỉ thì `load-images.sh` và `update.sh` tự chọn cấu hình HTTPS trực tiếp, và cấu hình này bỏ qua `TUNNEL_IP`.

**Bước 2. Tìm địa chỉ của tunnel.** Mở `https://<tên miền>` bằng điện thoại, rồi chạy:

```bash
docker compose logs web --no-log-prefix --since 10m \
  | awk -F'"' 'NF>7 && $(NF-1)!="-"{split($1,a," ");print a[1]}' | sort | uniq -c
```

Khi chưa đặt `TUNNEL_IP`, lệnh này phải ra một địa chỉ nội bộ (`172.…`, `192.168.…` hoặc `10.…`). Đối chiếu với bảng:

| `cloudflared` chạy ở đâu | `TUNNEL_IP` |
|---|---|
| Cài trên máy chủ Linux, trỏ tới `http://localhost:<HTTP_PORT>` | `172.28.0.1` (gateway của mạng compose). Nên đặt thêm `HTTP_BIND` |
| Cài trên máy Windows / Mac dùng Docker Desktop, trỏ tới `http://localhost:<HTTP_PORT>` | `172.28.0.1`, và **bắt buộc** đặt `HTTP_BIND=127.0.0.1`: ở đây mọi máy trong mạng LAN cũng hiện ra dưới địa chỉ này nên sẽ giả được IP |
| Service `tunnel` trong `deploy/server/docker-compose.yml` | `172.28.0.250`: compose đặt địa chỉ này cho container. Đã đổi `DOCKER_SUBNET` thì chọn một địa chỉ cao trong dải đó. Không dùng địa chỉ gateway (`….1`) hay ngoài dải: **trang sẽ ngừng chạy** |
| Một container khác | Địa chỉ lệnh trên in ra. Tạo lại container có thể đổi địa chỉ, khi đó phải sửa lại |

Lệnh in ra nhiều địa chỉ hoặc địa chỉ không khớp bảng thì dừng lại, hỏi người phát triển.

**Bước 3. Đặt giá trị.** Thêm `TUNNEL_IP=<địa chỉ>` vào `.env`: đúng một địa chỉ IPv4, viết liền sau dấu `=`, **không** kèm cổng, `http://`, dấu `<>` hay dải mạng (`/24`). Rồi deploy bản có D-103. Đã chạy bản đó rồi thì chỉ cần khởi động lại (trang gián đoạn vài giây):

```bash
docker compose up -d web
docker compose up -d tunnel   # chỉ khi dùng service "tunnel" của deploy/server; lệnh trên không lỗi mới chạy
```

- `load-images.sh`, `update.sh` và `update.ps1` kiểm giá trị trước. Gõ sai thì chúng dừng với dòng `TUNNEL_IP … không hợp lệ`, bản cũ vẫn chạy. Sửa `.env` rồi chạy lại; trên server Linux không cần gửi lại image: `bash deploy/linux/load-images.sh $(git rev-parse HEAD)`.
- **Dùng service `tunnel` thì không gộp thành một lệnh `docker compose up -d` khi vừa đổi `TUNNEL_IP`.** Docker từ chối địa chỉ sai hoặc ngoài dải sau khi đã dừng `web`, nên trang ngừng chạy. Tách hai lệnh thì `web` và tunnel cũ vẫn chạy. Riêng địa chỉ gateway thì tách ra tunnel vẫn dừng.

Xem Nginx đã nhận chưa:

```bash
docker compose logs web --no-log-prefix | grep -E '^(CẢNH BÁO|Cloudflare Tunnel:)' | tail -n 1
```

| Kết quả | Nghĩa là |
|---|---|
| `Cloudflare Tunnel: nhận IP và giao thức của khách do … báo.` | Đã nhận, sang bước 4 |
| `CẢNH BÁO: TUNNEL_IP=… không hợp lệ nên bị bỏ qua` | Gõ sai. Trang vẫn chạy như khi chưa đặt; sửa `.env` rồi khởi động lại như trên |
| `CẢNH BÁO: … TUNNEL_IP không có tác dụng` | Server đang dùng cấu hình HTTPS trực tiếp, xem bước 1 |
| Không có dòng nào | Bản đang chạy cũ hơn D-103, hoặc `.env` chưa có `TUNNEL_IP` |

Script cập nhật cũng in lại hai dòng cảnh báo trên.

**Bước 4. Kiểm tra.** Vào lại từ hai mạng khác nhau (Wi-Fi và 4G):
- Lệnh ở bước 2 in ra IP Internet của từng máy, không còn địa chỉ nội bộ ở các request mới. Vẫn ra địa chỉ nội bộ thì `TUNNEL_IP` chưa đúng địa chỉ.
- Đăng nhập, mở DevTools → Application → Cookies: `elearning_rt` có dấu ở cột Secure. F5 vẫn còn đăng nhập.
- Audit log của lần đăng nhập đó hiện đúng IP.
- Thử giả IP từ một máy khác (không phải máy chủ), trong PowerShell hoặc cmd; trên Linux, macOS gõ `curl` thay cho `curl.exe`. Chép nguyên văn, giữ nháy kép. Lệnh đầu là đối chứng, lệnh sau tự nhận một IP giả:

  ```
  curl.exe -s "https://<tên miền>/health/ready?thu=1"
  curl.exe -s -H "CF-Connecting-IP: 203.0.113.99" "https://<tên miền>/health/ready?thu=2"
  ```

  Rồi xem trên máy chủ: `docker compose logs web --no-log-prefix --since 10m | grep 'ready?thu='`. IP thật của máy thử là dòng `ip=` khi mở `https://<tên miền>/cdn-cgi/trace` trên máy đó.

  | Dòng `thu=1` | Lệnh thứ hai | Nghĩa là |
  |---|---|---|
  | Bắt đầu bằng IP thật | Dòng `thu=2` cũng bắt đầu bằng IP thật | Đạt |
  | Bắt đầu bằng IP thật | Không có dòng `thu=2`, lệnh in trang lỗi của Cloudflare | Đạt: Cloudflare từ chối header giả |
  | Bất kỳ | Dòng `thu=2` bắt đầu bằng `203.0.113.99` | **Khách giả được IP:** lùi lại và báo người phát triển |
  | Không có dòng này, hoặc không phải IP thật | Bất kỳ | Chưa kiểm được gì: tunnel lỗi, Cloudflare chặn vì lý do khác, hoặc `TUNNEL_IP` chưa đúng |

  Kết quả khác bảng này thì coi như chưa kiểm được, làm lại.

**Lùi lại:** xóa giá trị sau `TUNNEL_IP=` trong `.env` (có đặt `HTTP_BIND` mà trang không vào được thì xóa cả dòng đó), rồi `docker compose up -d`. Dùng được cả khi trang đang ngừng vì địa chỉ sai. Hệ thống trở về cách chạy cũ, không mất dữ liệu hay phiên đăng nhập.

**Trên Cloudflare:**
- SSL/TLS → Edge Certificates: bật **Always Use HTTPS**. Không bật thì ai gõ `http://` sẽ gửi mật khẩu không mã hóa tới Cloudflare; người đã có cookie `Secure` mà vào bằng `http://` thì F5 là bị đăng xuất.
- Rules → Transform Rules → Managed Transforms: **Remove visitor IP headers** phải tắt, vì nó xóa `CF-Connecting-IP`.
- Network → Pseudo IPv4 không để "Overwrite Headers", vì IP của khách dùng IPv6 sẽ bị thay bằng số giả.

**`HTTP_BIND=127.0.0.1`** (chỉ khi `cloudflared` cài thẳng trên máy chủ): cổng `HTTP_PORT` chỉ còn nhận kết nối từ chính máy chủ. Trên Linux, kết nối IPv6 từ ngoài vào cổng này cũng có thể mang địa chỉ gateway và giả được IP. Sau khi đặt, `http://<IP máy chủ>:<cổng>` không vào được nữa. **Không đặt** khi `cloudflared` chạy trong container hoặc ở máy khác mà trỏ tới cổng này: trang sẽ ngừng chạy.

### 5.11 Dữ liệu so trùng câu hỏi (D-104, D-105)

- **Cập nhật:** không cần thao tác. Migration chỉ tạo bảng rỗng; API khởi động xong tự tính cho các câu có sẵn, mỗi lô 100 câu, không khóa bảng. Trong lúc đó mọi chức năng chạy bình thường, riêng cảnh báo trùng có thể thiếu và màn "Rà câu trùng" hiện tiến độ dò. Migration `QuestionPairs` tạo extension `pg_trgm` bằng tài khoản quản trị; tài khoản của API không cần thêm quyền.
- **Thời gian:** đo trên máy dev, tính dữ liệu so trùng cho 10.000 câu mất khoảng 7 giây, cộng thời gian nghỉ giữa các lô là hơn 1 phút; trong giờ thi mỗi phút 100 câu. Dữ liệu so trùng và các cặp chiếm khoảng 30 MB.
- **Dò cặp lâu hơn nhiều, vì job cố ý chạy chậm để nhường CPU cho bài thi.** Lần đầu với 10.000 câu, ngoài giờ thi: ước tính 40 phút đến 2 giờ, tùy kho có nhiều câu giống nhau hay không (tính từ thời gian mỗi lô, chưa đo trọn một lượt). Câu mới và câu vừa sửa được dò trước, không phải chờ cả kho.
  - **Khi có từ 30 lượt đang làm bài** (bắt đầu trong 3 giờ gần đây, chưa hết giờ), mỗi phút chỉ dò một câu; bớt người làm thì tự chạy lại như trên.
  - Muốn xong nhanh thì đặt biến môi trường `QuestionSimilarity__RestFactor=0` cho container `api` lúc không có ai thi: khoảng 5–20 phút. Bỏ biến này trước giờ thi: PostgreSQL chỉ có một CPU mà job chạy liền tay thì lưu bài chậm đi nhiều lần.
  - PostgreSQL một CPU với khoảng 300 học sinh làm bài cùng lúc là sát giới hạn: tắt hẳn job thì vẫn có lúc lưu bài mất hơn 1 giây. Nên có từ 2 CPU.
- **Xong khi** màn "Rà câu trùng" không còn hiện tiến độ dò. Log API ghi `Đã tính dữ liệu so trùng cho {n} câu hỏi` và `Đã dò cặp câu giống nhau cho {n} câu hỏi` sau mỗi lượt, trong giờ thi là mỗi phút một dòng. Lỗi thì log `Lỗi khi {việc}, sẽ thử lại sau {n} giây`.
- **Lùi về bản trước D-104:** chỉ đổi image API, không lùi migration (lùi là mất nhóm biến thể). **Ngay khi API cũ đã chạy**, dọn dữ liệu so trùng:

  ```bash
  docker compose exec -T postgres psql -U postgres -d elearning_db -v ON_ERROR_STOP=1 -1 \
    -c 'DELETE FROM "QuestionFingerprints";' \
    -c 'DELETE FROM "QuestionPairs" WHERE "DismissedAt" IS NULL;' \
    -c 'UPDATE "QuestionPairs" SET "DismissedBy" = NULL;'
  ```

  Không xóa thì bản cũ báo lỗi khi xóa câu hỏi hoặc chuyên đề (khóa ngoại), và câu sửa bằng bản cũ sẽ giữ dữ liệu so trùng sai khi cập nhật lại. Lên lại bản mới thì API tự tính lại.
  - **Quyết định "không trùng" được giữ**, còn hiệu lực với câu không bị sửa trong lúc chạy bản cũ. Tên người đánh dấu bị bỏ khỏi bảng (bản cũ không biết cột này nên sẽ không xóa được tài khoản đó), nhật ký vẫn còn.
  - Đổi lại, ở bản cũ **không xóa được câu có quyết định "không trùng"** và chuyên đề chứa câu đó. Tắt câu thay cho xóa, hoặc chạy `DELETE FROM "QuestionPairs";` và chấp nhận mất các quyết định.
  - Nhóm biến thể không bị ảnh hưởng, nhưng bản cũ bốc câu không xét nhóm. Xóa ở bản cũ một câu của nhóm hai câu thì còn nhóm một câu, vẫn dùng và thêm câu được.

### 5.12 Phòng học Zoom trong trang web (D-109)
**Cách nên dùng (D-110):** quản trị viên tự nhập mã ở **Cấu hình hệ thống → Cài đặt Zoom**, trang có sẵn hướng dẫn; không phải sửa `.env` hay khởi động lại. Client Secret được mã hóa bằng khóa dẫn xuất từ `JWT_SIGNING_KEY`: đổi khóa này, hoặc khôi phục database sang máy có khóa khác, thì phải nhập lại. Máy chủ cần gọi ra được `https://zoom.us` để nút kiểm tra hoạt động.

Cách khai báo trong `.env` dưới đây vẫn dùng được khi trang trên chưa có mã.

Không cấu hình thì lớp vẫn đặt được phòng, nhưng chỉ mở bằng ứng dụng Zoom. Muốn học ngay trong trang web:

1. Đăng nhập https://marketplace.zoom.us bằng tài khoản Zoom **của trung tâm** (chủ tài khoản hoặc quản trị).
2. **Develop → Build App → General App**. Ở mục **Features → Embed**, bật **Meeting SDK**.
3. Ở **Basic Information**, chép **Client ID** và **Client Secret** vào `.env`: `ZOOM_CLIENT_ID=…`, `ZOOM_CLIENT_SECRET=…`, rồi `docker compose up -d`. Không gửi Client Secret qua chat, không commit.
4. Phòng của mọi lớp phải do người dùng **thuộc cùng tài khoản Zoom đó** tạo. Phòng của tài khoản khác báo lỗi 4011 / 4012 tới khi Zoom duyệt ứng dụng.

Lưu ý vận hành:
- Cần HTTPS để trình duyệt cho dùng camera và micro.
- Đồng hồ máy chủ phải đúng giờ, lệch nhiều thì Zoom từ chối chữ ký (3705, 3712).
- Zoom ngừng hỗ trợ bản SDK cũ theo lịch: nâng `VERSION` trong `frontend/elearning-web/public/zoom/room.js`.
- Máy học sinh phải tải được `source.zoom.us` và `*.zoom.us`.

## 6. Backup và khôi phục

Script chạy trên máy chủ, ở thư mục gốc của bản cài (`/opt/elearning`). Mục tiêu: mất tối đa 15 phút dữ liệu (5 phút trong ngày thi), khôi phục trong 1 giờ *(cần xác nhận)*.

> **Có script chưa có nghĩa là đã an toàn.** Trên mỗi server phải làm đủ ba việc: đặt lịch (6.1), đặt nơi chép ra ngoài máy (6.2), khôi phục thử từ bản sao ở máy khác (6.3).

`deploy/scripts/backup.sh` (không nhận tham số), mỗi lần chạy:
1. Xóa file dở `.<database>_auto_*.dump.partial` mà lần trước để lại khi máy mất điện hoặc bị `kill -9`. Dừng và báo lỗi nếu ổ đĩa còn trống dưới `BACKUP_MIN_FREE_MB` (1024).
2. `pg_dump` ra `BACKUP_DIR/<database>_auto_<giờ UTC>.dump`. File chỉ mang tên thật sau khi đọc lại được toàn bộ.
3. Xóa bớt bản cũ: giữ mọi bản trong `BACKUP_KEEP_HOURS` (48) giờ, sau đó mỗi ngày một bản trong `BACKUP_KEEP_DAYS` (30) ngày. Tuổi tính theo bản mới nhất, nên sao lưu ngừng chạy thì bản cũ không bị xóa dần. `before-update-*.dump` và file khác không bị đụng tới.
4. Chép ảnh mới từ `MEDIA_DIR` (ảnh đề và `answers/`) sang `BACKUP_DIR/media`. Cùng ổ đĩa thì dùng hard link nên không tốn thêm dung lượng. Ảnh trong bản sao không tự xóa.
5. Chép sang `BACKUP_OFFSITE_TARGET` nếu có đặt.

`DB_NAME` chỉ dùng chữ không dấu, số và `_` `.` `-`, tối đa 63 ký tự. Tên khác thì `backup.sh` báo lỗi và không sao lưu, vì script khôi phục không nhận tên đó.

Bước nào lỗi thì gửi webhook (mục 7.1, tối đa mỗi giờ một lần) và thoát khác 0. Một lần dump lâu hơn 1 phút thì cân nhắc chuyển sang lưu WAL.

### 6.1 Đặt lịch

**Linux**, chạy bằng `root`:

```bash
cat > /etc/cron.d/elearning-backup <<'EOF'
PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
*/15 * * * * root cd /opt/elearning && deploy/scripts/backup.sh >> backups/backup.log 2>&1
EOF
```

Ngày thi đổi `*/15` thành `*/5`, thi xong đổi lại. Sau 15 phút, `tail /opt/elearning/backups/backup.log` phải có dòng `xong`.

**Windows** (Docker Desktop, cần Git Bash): `powershell -ExecutionPolicy Bypass -File deploy\scripts\windows\register-backup-tasks.ps1`, thêm `-IntervalMinutes 5` trong ngày thi. Task chỉ chạy khi người dùng đã đăng nhập.

**Máy từng chạy bản SQL Server** còn ba task cũ `Backup full`, `Backup diff`, `Backup log`. Chúng gọi `backup.sh` kèm tham số nên bị từ chối (mã 2), không sao lưu gì. Lệnh trên tự gỡ chúng; máy không cần sao lưu thì chạy với `-RemoveOnly`.

### 6.2 Chép ra ngoài máy

Đặt `BACKUP_OFFSITE_TARGET` trong `.env` theo một trong hai dạng. Cả hai chỉ thêm file, không ghi đè bản đã có, và dọn bản cũ theo cùng thời hạn giữ.

- **Máy khác qua SSH**, ví dụ `backup@10.0.0.5:/srv/elearning`. Cài `rsync` ở cả hai máy, rồi trên server:

  ```bash
  ssh-keygen -t ed25519 -N '' -f /root/.ssh/elearning_backup
  ssh-copy-id -i /root/.ssh/elearning_backup.pub -p 22 backup@10.0.0.5   # lần đầu trả lời yes để nhớ máy kia
  ssh -i /root/.ssh/elearning_backup -p 22 backup@10.0.0.5 'mkdir -p /srv/elearning && echo ok'
  ```

  Đặt `BACKUP_OFFSITE_SSH_KEY=/root/.ssh/elearning_backup` và `BACKUP_OFFSITE_SSH_PORT` nếu khác 22.
- **NAS hoặc ổ rời đã gắn vào máy**, ví dụ `/mnt/nas/elearning`. Tạo sẵn thư mục này **trên ổ đó**: script báo lỗi khi không thấy thư mục, để không chép nhầm vào ổ của máy khi ổ kia chưa được gắn.

Bản sao có thông tin cá nhân, mã băm mật khẩu và ảnh bài làm: máy hoặc ổ chứa phải hạn chế người đọc và nên mã hóa ổ đĩa. Dịch vụ lưu trữ đám mây chưa được hỗ trợ trực tiếp.

### 6.3 Thử khôi phục

Mỗi tháng một lần, không làm trong giờ thi, và ghi thời gian vào sổ vận hành:

```bash
deploy/scripts/restore-test.sh             # bản mới nhất trong BACKUP_DIR
deploy/scripts/restore-test.sh <file.dump> # một bản cụ thể
```

Script khôi phục vào `<database>_restore_test`, đếm bảng và số dòng, kiểm tra mọi ảnh mà database nhắc tới đều có trong `BACKUP_DIR/media`, rồi xóa database thử. Database đang chạy không bị đụng tới. Bản sao chưa từng khôi phục thử thì chưa tính là sao lưu.

**Từ bản sao ở máy khác** (bắt buộc ít nhất một lần): trên một máy có Docker và mã nguồn, chép `.env.example` thành `.env`, đặt `BACKUP_DIR` là thư mục chứa bản sao, rồi:

```bash
docker compose up -d postgres
deploy/scripts/restore-test.sh
```

### 6.4 Khôi phục thật

```bash
docker compose stop api
deploy/scripts/restore.sh --target elearning_db --replace --with-media <file.dump>
docker compose up -d   # server HTTPS trực tiếp: .env phải có COMPOSE_FILE (mục 5.1)
```

- `<file.dump>` là tên file trong `BACKUP_DIR` hoặc một đường dẫn; dùng được cả `before-update-*.dump`. Mọi thay đổi sau thời điểm của bản sao lưu sẽ không còn.
- Script khôi phục vào database tạm rồi mới đổi tên, nên file hỏng không làm mất dữ liệu đang có. Database cũ được giữ với tên `elearning_db_truoc_<thời gian>`; script in lệnh xóa khi không cần nữa.
- Bản sao lưu không mang theo quyền; script tự tạo lại tài khoản của API và cấp quyền theo `.env` của máy đang khôi phục. Đừng dùng `pg_restore` trực tiếp: máy chưa có tài khoản đó sẽ báo lỗi giữa chừng.
- `--with-media` chép ảnh còn thiếu từ `BACKUP_DIR/media` về `MEDIA_DIR`, không ghi đè.
- Sự cố giữa giờ thi: khôi phục xong thì admin **gia hạn** cho các lượt thi bị ảnh hưởng, vì `ExpiredAt` không tự dừng khi hệ thống ngừng.

## 7. Giám sát

**Tối thiểu cho MVP:**
- Log có cấu trúc (JSON), có `traceId`, gom về một nơi (Seq, Elastic hoặc file + công cụ đọc).
- Health check:
  - `/health/live`: tiến trình còn sống.
  - `/health/ready`: kết nối được PostgreSQL.
- Chỉ số theo dõi: thời gian xử lý request (p50 / p95 theo endpoint), số lỗi 5xx, số lần xác thực thất bại, số lỗi chấm điểm, số lỗi DB, số lượt `IN_PROGRESS`, số lượt được tự nộp mỗi vòng worker, **độ trễ worker** (lượt thi quá hạn lâu nhất chưa được xử lý).
- **Cảnh báo:**
  - Tỉ lệ 5xx > 1% trong 5 phút.
  - `/health/ready` lỗi.
  - Có lượt thi quá hạn hơn 5 phút mà chưa được nộp.
  - Backup thất bại.

**Sau MVP:** OpenTelemetry (trace + metrics), dashboard Grafana.

### 7.1 Cách làm (M10, D-26)

**Chỉ số** — `OperationalMetrics` (Application) ghi ra meter `ELearning` và giữ tổng trong cửa sổ trượt 5 phút:

| Chỉ số | Nguồn |
|---|---|
| Thời gian xử lý request p50 / p95 theo endpoint, số request theo status | Meter có sẵn `Microsoft.AspNetCore.Hosting` (`http.server.request.duration`, tag `http.route`, `http.response.status_code`) và log request của Serilog |
| `elearning.http.server_errors` | Response 5xx (middleware ngoài cùng, không tính `/health/*`) |
| `elearning.auth.login_failures` | Đăng nhập sai mật khẩu, tài khoản không tồn tại hoặc bị khóa |
| `elearning.grading.failures` | `GradingService` ném lỗi |
| `elearning.db.errors` | Exception từ database dẫn tới 500 (không tính trùng khóa / xung đột dữ liệu) |
| `elearning.attempts.auto_submitted`, `…auto_submit_failures`, `…sweep.duration` | Mỗi vòng `AttemptExpirationWorker` |
| `elearning.attempts.in_progress`, `…overdue`, `…oldest_overdue` (giây) | Đo mỗi phút; `oldest_overdue` là **độ trễ worker** |

- Đọc trực tiếp: `dotnet-counters monitor -n ELearning.Api --counters ELearning,Microsoft.AspNetCore.Hosting`.
- **Chậm do máy chủ hay do mạng?** Mọi response có header `Server-Timing: app;dur=<ms>` (thời gian API tự xử lý, `ServerTimingMiddleware`): xem ở DevTools → Network → Timing, hoặc `performance.getEntriesByType("resource")[i].serverTiming`. Thời gian chờ trên trình duyệt trừ `app;dur` là phần đường mạng (Cloudflare, tunnel). Dòng log request của Serilog ghi mức **Warning** khi xử lý quá 500 ms (`RequestLogLevel`), mức Error khi 5xx; lọc request chậm trên server: `docker compose logs api --no-log-prefix --since 24h | Select-String '"@l":"Warning"' | Select-String 'responded'`.
- Mỗi `Monitoring:SnapshotIntervalSeconds` (60 giây) API ghi một dòng log `Monitoring: …` có cấu trúc với các số trên, để công cụ gom log vẽ biểu đồ. Khi có điều kiện cảnh báo, ghi thêm dòng `ALERT <mục>` ở mức Warning.

**Cảnh báo** — `/health/alerts` trả 503 khi một check lỗi, kèm số liệu từng check:

| Check | Lỗi khi |
|---|---|
| `database` | Không kết nối được PostgreSQL (giống `/health/ready`) |
| `error-rate` | 5xx > `ErrorRatePercent` (1%) trong `ErrorRateWindowMinutes` (5 phút), khi có ít nhất `ErrorRateMinRequests` (50) request |
| `attempt-backlog` | Lượt `IN_PROGRESS` quá hạn (đã hết ân hạn) lâu nhất đã quá `ExpiredAt` hơn `OverdueAttemptMinutes` (5 phút) |
| `expiration-worker` | Job tự nộp chạy trên instance này nhưng không xong vòng quét nào trong 3 chu kỳ (`Exam:ExpirationSweepIntervalSeconds`) |

- `/health/alerts` **bị Nginx chặn** (404) từ bên ngoài; chỉ gọi trong mạng nội bộ (`http://api:8080`).
- Container `monitor` (`deploy/scripts/monitor.sh`, image `curlimages/curl`) mỗi phút kiểm tra `/health/ready`, `/health/alerts`, trang chủ qua Nginx, và:

  | Mục | Lỗi khi |
  |---|---|
  | `backup` | Không có `<database>_auto_*.dump` mới trong `BACKUP_MAX_AGE_MINUTES` phút. Không khai biến này thì là 45; khai mà để trống thì không kiểm tra |
  | `backup-offsite` | Có đặt `BACKUP_OFFSITE_TARGET` nhưng chưa chép được ra ngoài trong khoảng trên |
  | `disk-docker`, `disk-backup` | Ổ chứa dữ liệu Docker, hoặc ổ chứa `BACKUP_DIR`, dùng từ `DISK_MAX_USED_PERCENT` (85) phần trăm |

  Khi một mục chuyển sang lỗi, còn lỗi sau mỗi 30 phút, hoặc hết lỗi, nó gửi webhook `ALERT_WEBHOOK_URL` (Slack, Mattermost, Google Chat, Teams; Discord đặt `ALERT_WEBHOOK_FIELD=content`). Không đặt webhook thì cảnh báo chỉ nằm trong `docker compose logs monitor`.
- `BACKUP_FULL_MAX_AGE_HOURS` và `BACKUP_LOG_MAX_AGE_MINUTES` của bản cũ không còn tác dụng, xóa khỏi `.env`.
- `deploy/scripts/notify.sh` gửi một cảnh báo qua webhook (dùng được độc lập). `backup.sh` và `restore-test.sh` dùng script này khi lỗi.
- Kiểm tra nhanh: `docker compose run --rm -e MONITOR_ONCE=1 monitor` (thoát 1 nếu có mục lỗi; CI chạy bước này).

### 7.2 Kiểm tra từ bên ngoài

`monitor` chạy trên chính máy chủ: máy mất điện, mất mạng hoặc hết ổ đĩa thì nó cũng không báo được. Cần một dịch vụ ở nơi khác (UptimeRobot, Better Stack hoặc tương đương):

1. Tạo một kiểm tra HTTP(S) tới `https://<tên miền>/health/ready`, mỗi 1 đến 5 phút, coi là lỗi khi mã trả về khác 200 hoặc quá 10 giây.
2. Gửi cảnh báo tới ít nhất hai người, qua kênh đọc được ngoài giờ làm việc.
3. Đặt `ALERT_WEBHOOK_URL` trong `.env` để nhận cả cảnh báo của `monitor`, rồi `docker compose up -d monitor`. Gửi thử: `docker compose exec monitor sh /scripts/notify.sh "thử cảnh báo"`.
4. Thử thật ngoài giờ học: `docker compose stop web`, chờ cảnh báo tới, rồi `docker compose start web`.

Đường dẫn này không trả dữ liệu người dùng. RAM và số kết nối database chưa có cảnh báo tự động; xem bằng `docker stats --no-stream`.

## 7b. Gửi tin Zalo cho phụ huynh (D-45)

Mặc định **tắt** (`Zalo:Provider = Disabled`): nút "Gửi Zalo tự động" chỉ hiện hướng dẫn. Bật thật cần những thứ không nằm trong code:

1. **Zalo Official Account** đã xác thực, có đăng ký **ZNS** và nạp tiền (mỗi tin tính phí theo bảng giá của Zalo).
2. **Ứng dụng Zalo** (developers.zalo.me) liên kết với OA: lấy `AppId`, `SecretKey`; cấp quyền gửi ZNS; lấy **refresh token** của OA.
3. **Mẫu ZNS** đã được Zalo duyệt cho hai loại tin. Mỗi mẫu có các tham số (tên do mẫu quy định); khai ánh xạ tên tham số → trường của hệ thống ở `Zalo:Templates`. Trường có sẵn: `parentName`, `studentName`, `className`, `date`, `attendance`, `score`, `topic`, `homework`, `deadline`, `attention`, `note`, `content`. Để trống `Params` thì tên tham số phải trùng tên trường. Tham số dài hơn `Zalo:MaxParamLength` (200) bị cắt; kiểm giới hạn từng tham số trong mẫu đã duyệt.

```json
"Zalo": {
  "Provider": "Zns",
  "Templates": {
    "DailyReport": { "TemplateId": "123456", "Params": { "customer_name": "parentName", "student_name": "studentName", "class_name": "className", "date": "date", "attendance": "attendance", "score": "score", "content": "topic", "homework": "homework" } },
    "Announcement": { "TemplateId": "123457", "Params": { "customer_name": "parentName", "class_name": "className", "content": "content" } }
  }
}
```
Bí mật đặt bằng biến môi trường, không commit: `Zalo__AppId`, `Zalo__SecretKey`, `Zalo__RefreshToken`. Thêm `Zalo__Mode=development` để gửi thử trong chế độ phát triển của Zalo (tin chỉ tới tài khoản thử nghiệm); bỏ biến này khi chạy thật.

- **Provider:** `Disabled` (tắt) / `Log` (không gửi gì ra ngoài, chỉ ghi log — để thử luồng giao diện) / `Zns` (gửi thật; thiếu `AppId` / `SecretKey` thì ứng dụng không khởi động).
- **Token:** access token Zalo sống khoảng 25 giờ và refresh token **dùng một lần** (mỗi lần đổi Zalo cấp cặp mới). `ZaloTokenProvider` đổi token khi gần hết hạn (hoặc khi Zalo trả lỗi token) và lưu cặp mới ngay vào `SystemSettings` khóa `Zalo.OaToken`. `Zalo:RefreshToken` chỉ để khởi tạo; đổi giá trị này thì hệ thống bỏ cặp cũ và dùng giá trị mới (cách lấy lại khi refresh token hết hạn / bị thu hồi — lỗi `ZALO_AUTH`). Token nằm **dạng rõ** trong DB (không giống refresh token người dùng, không có băm vì phải gửi lại cho Zalo): hạn chế quyền đọc bảng `SystemSettings` và backup; API không bao giờ trả giá trị này.
- **Job** `ZaloSendWorker` chạy mỗi `Zalo:PollSeconds` (5 giây), mỗi lượt tối đa `Zalo:BatchSize` (50) tin, nghỉ `Zalo:SendIntervalMs` (250 ms) giữa hai tin. `Zalo:WorkerEnabled = false` tắt job trên một instance. Chạy nhiều instance API vẫn an toàn: tin được nhận bằng `UPDATE … WHERE Status = 'PENDING'` nên mỗi tin chỉ một instance gửi.
- **Không tự thử lại** tin lỗi (tránh phụ huynh nhận trùng khi Zalo đã nhận mà phản hồi bị mất). Tin `SENDING` quá 5 phút → `FAILED` / `INTERRUPTED`. Theo dõi: log `Zalo` (không có số điện thoại đầy đủ), truy vấn `SELECT "ErrorCode", count(*) FROM "ZaloMessages" WHERE "Status" = 'FAILED' GROUP BY 1`.
- **Phần chưa thử với Zalo thật** (code viết theo tài liệu công khai của Zalo, chưa chạy với OA thật): endpoint đổi token `https://oauth.zaloapp.com/v4/oa/access_token`, endpoint gửi `https://business.openapi.zalo.me/message/template`, mã lỗi token `-124`. Lần đầu bật phải gửi thử bằng `Zalo__Mode=development` tới số quản trị, đối chiếu với tài liệu ZNS hiện hành và các mã lỗi `ZNS_<mã>` ở trang "Đã gửi".

## 7c. Quên mật khẩu cấp 2 của trang lương và trang Kế toán (D-67, D-85)

Hai trang dùng chung một mật khẩu, nên người quên có thể chỉ có quyền Kế toán. Người đặt lại phải là **người khác có `Payroll.Manage`**: mở khóa trang Chấm công & lương rồi vào **Mật khẩu cấp 2** → **Đặt lại**. Không có ai như vậy thì xóa dòng trong CSDL. Người quên sẽ được hỏi đặt mật khẩu mới ở lần mở trang tiếp theo:

```bash
docker compose exec -T postgres psql -U postgres -d elearning_db -c "DELETE FROM \"PayrollPasswords\" WHERE \"UserId\" = (SELECT \"Id\" FROM \"Users\" WHERE \"UserName\" = '<tên đăng nhập>');"
```

## 8. CI/CD

GitHub Actions, 4 workflow trong `.github/workflows/`, chạy theo đường dẫn file thay đổi (push lên `main` và mọi PR):

| Workflow | Nội dung |
|---|---|
| `backend.yml` | `dotnet restore` → build Release (warnings as errors) → `dotnet format --verify-no-changes` → `dotnet ef migrations has-pending-model-changes` → `dotnet test` (PostgreSQL bằng Testcontainers) → `dotnet list package --vulnerable` |
| `frontend.yml` | `npm ci` → lint → typecheck → unit test → build → `npm audit --audit-level=high --omit=dev` |
| `docker.yml` | Kiểm tra các file compose, build image, dựng cả stack, smoke test, một vòng `monitor`, 4 kịch bản k6 chế độ smoke |
| `release.yml` | Build và đẩy 4 image (`elearning-api`, `-migrator`, `-web`, `-monitor`) lên `ghcr.io/phongthans/*`: tag `latest` và `sha-<7 ký tự>` khi push `main`, `x.y.z` khi push tag `v*` |

**Hiện trạng cần biết:**
- `release.yml` chạy **độc lập** với ba workflow kiểm tra: image `latest` được đẩy kể cả khi test của commit đó thất bại. `update.ps1` chỉ chờ `release.yml` thành công. Trước khi cập nhật máy chủ, tự xem tab Actions để chắc `backend` / `frontend` / `docker` của commit đó đều xanh.
- Không có môi trường Staging tự động và không có bước duyệt: "deploy" là người vận hành chạy `update.cmd` trên máy chủ.
- E2E Playwright chưa chạy trong CI (`08-kiem-thu.md` mục 8).

## 9. Definition of Done — Production

- HTTPS và HSTS hoạt động; bí mật nằm ngoài repo; options được validate khi khởi động.
- Migration được áp dụng bằng bundle / script, không áp lúc khởi động.
- Backup chạy theo lịch và **đã thử khôi phục** ít nhất một lần. *(Script đã có; đạt khi server làm xong mục 6.1 đến 6.3.)*
- Log và health check hoạt động; có cảnh báo tối thiểu.
- Rate limit hoạt động; CORS bị giới hạn (hoặc không cần vì cùng origin).
- Build production của frontend hoạt động; Nginx proxy đúng; trang lỗi an toàn.
- Toàn bộ test tự động đều đạt; load test đạt ngưỡng.

## 10. Quyết định / Giả định

- **(M2) Seed:**
  - Development tự seed khi khởi động: role, permission, admin, `student01`/`student02`, nhóm DEMO.
  - Môi trường khác chạy `dotnet ELearning.Api.dll --seed` sau bước migration. Lệnh này chỉ seed role, permission và admin khởi tạo (mật khẩu lấy từ `Seed__AdminPassword`, bắt buộc đổi ở lần đăng nhập đầu), rồi thoát.
- **(M2) `appsettings.Development.json` chứa khóa JWT và mật khẩu demo dùng riêng cho dev** (có thể ghi đè bằng user-secrets). `appsettings.json` để trống `Jwt:SigningKey`; thiếu khóa thì ứng dụng không khởi động.
- **(M2) Thứ tự middleware:** Authentication chạy trước RateLimiter, để rate limit phân vùng được theo UserId.

- **Không gọi `Database.Migrate()` khi khởi động.** Spec gốc chỉ ghi "migration được kiểm soát".
- **Chốt một domain, Nginx route `/api`**, để cookie `SameSite=Strict` hoạt động và không cần CORS.
- **Lịch backup, RPO / RTO và ngưỡng cảnh báo** là giả định *(cần xác nhận)* với đơn vị vận hành.
- **Seq / Elastic** là gợi ý; công cụ gom log cụ thể tùy hạ tầng.
- **(M10) Docker Compose là cách triển khai tham chiếu** (một máy chủ). Kubernetes / nhiều instance API chưa làm; khi cần xem mục 5 (cache permission, rate limit dùng chung).
- **(D-101, CS-115) API dùng tài khoản DB riêng, không phải superuser** (mục 4). Tài khoản được tạo bằng một service trong compose thay vì migration, vì mật khẩu nằm trong `.env` và quyền phải cấp lại sau mỗi migration. Dùng image `postgres` thay vì image API, để lùi về image API cũ vẫn chạy được.
- **(D-35) Việc còn nợ sau khi chuyển PostgreSQL:** (1) sửa connection string mặc định của `e2e/scripts/start-api.mjs`; (2) xóa các gói / hằng SQL Server còn sót.
- **(M10) `ReverseProxy:KnownNetworks` (CIDR)** được thêm bên cạnh `KnownProxies`, vì IP container Nginx thay đổi mỗi lần tạo lại.
- **(M10) Lịch backup chạy bằng cron / Task Scheduler của máy chủ**, không thêm container scheduler (không thêm hạ tầng khi chưa có quyết định). Người vận hành phải tự đặt lịch (mục 6.1).
- **(D-100, CS-101) Sao lưu bằng `pg_dump` mỗi 15 phút, chưa dùng WAL**, vì database còn nhỏ. Thời hạn giữ (48 giờ, 30 ngày) là giả định *(cần xác nhận)*.
- **(D-102, CS-110, CS-111) Cỡ bộ nhớ và số kết nối mặc định giả định máy 4 GB RAM** *(cần xác nhận với server thật)*.
- **(D-103, CS-109, CS-113) `TUNNEL_IP` để trống mặc định**, không tự tin địa chỉ gateway, vì trên Docker Desktop mọi máy trong mạng LAN cũng hiện ra dưới địa chỉ đó. Giá trị viết sai thì Nginx cảnh báo và chạy như chưa đặt, để một lỗi gõ không làm trang ngừng.
- **(D-27) Ảnh lưu trên đĩa (bind mount `MEDIA_DIR`)**, không dùng object storage để không thêm hạ tầng; chạy nhiều instance API thì `MEDIA_DIR` phải là thư mục dùng chung (NFS / SMB) hoặc chuyển sang object storage (cần quyết định mới).
- **(M10) D-26 — Giám sát không thêm hạ tầng:** chỉ số qua `System.Diagnostics.Metrics` + dòng log `Monitoring` mỗi phút; cảnh báo qua health check `/health/alerts` + container `monitor` gửi webhook. Chưa dùng Prometheus / OpenTelemetry / Grafana (sau MVP); khi thêm, meter `ELearning` dùng lại được nguyên vẹn.
- **(M10) Tổng trong cửa sổ trượt là của từng instance.** Chạy nhiều instance API thì mỗi instance tự tính tỉ lệ 5xx; `attempt-backlog` đọc từ database nên đúng cho cả hệ thống.
- **(M10) `error-rate` cần tối thiểu 50 request trong cửa sổ**, để lúc vắng (ví dụ 1 lỗi / 10 request) không báo nhầm. Các ngưỡng là giả định *(cần xác nhận)*, đổi ở section `Monitoring`.
