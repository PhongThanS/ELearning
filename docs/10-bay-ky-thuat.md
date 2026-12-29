# 10 — Bẫy kỹ thuật cần tránh

Danh sách các lỗi cụ thể, rất dễ mắc khi triển khai stack này. Mỗi mục gồm: triệu chứng, nguyên nhân, cách làm đúng. **AI agent phải đọc file này trước khi viết code cho phần liên quan.**

## 1. DateTime mất UTC → lệch 7 tiếng

- **Triệu chứng:** đồng hồ đếm ngược sai 7 giờ; đề hiện là "chưa mở" dù đã tới giờ.
- **Nguyên nhân:**
  - `DateTime` mất `Kind` ở đâu đó trên đường đi (đọc qua Dapper, tạo bằng `new DateTime(...)`, parse chuỗi) thành `DateTimeKind.Unspecified`.
  - Chiều ghi: Npgsql **từ chối** ghi `DateTime` có `Kind` khác `Utc` vào cột `timestamptz` (ném `ArgumentException`), nên converter phải ép về UTC trước khi ghi.
  - System.Text.Json serialize thành `"2026-09-26T03:00:00"`, không có `Z`.
  - JS `new Date(...)` hiểu chuỗi không có offset là **giờ địa phương**.
- **Cách làm đúng:**
  ```csharp
  // ELearningDbContext.ConfigureConventions
  configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>().HaveColumnType("timestamp with time zone");
  configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>().HaveColumnType("timestamp with time zone");

  // Ghi: Utc giữ nguyên, Local đổi sang UTC, Unspecified coi là UTC. Đọc: luôn gắn Kind = Utc.
  ```
  (`Infrastructure/Persistence/Converters/UtcDateTimeConverters.cs`.) Kèm một test API khẳng định mọi chuỗi thời gian trong JSON kết thúc bằng `Z`.
- Với Dapper (`ReportQuery`): giá trị `DateTime` đọc ra phải được gắn lại `Kind = Utc` trước khi đưa vào DTO.

## 2. Enum lưu sai định dạng

- **Triệu chứng:** DB chứa `SingleChoice`, còn API trả `1` hoặc `"SingleChoice"`, trong khi spec yêu cầu `SINGLE_CHOICE`. CHECK constraint làm insert thất bại.
- **Nguyên nhân:** `HasConversion<string>()` dùng đúng tên enum trong C#.
- **Cách làm đúng:**
  - EF: một converter chung chuyển `PascalCase` ↔ `UPPER_SNAKE_CASE`, áp dụng trong `ConfigureConventions` cho mọi enum domain.
  - JSON: `options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper));`
  - Frontend: kiểu union literal `"SINGLE_CHOICE" | ...`.
  - Test: round-trip cho mọi enum.

## 3. Parse số kiểu Việt: `"3,5"` thành 35

- **Nguyên nhân:** `decimal.Parse("3,5", CultureInfo.InvariantCulture)` dùng `NumberStyles.Number`, có `AllowThousands`; `,` là dấu phân cách hàng nghìn của invariant culture.
- **Cách làm đúng:** kiểm tra regex `^[+-]?\d{1,20}([.,]\d{1,10})?$`, thay `,` bằng `.`, rồi parse với `NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint` và `InvariantCulture` (`02-nghiep-vu.md` mục 3.3).
- Frontend **không** dùng `parseFloat` để kiểm tra (vì `parseFloat("3,5") = 3`), mà dùng cùng regex.

## 4. So sánh chuỗi tiếng Việt: NFC và NFD

- **Triệu chứng:** học viên gõ đúng "Hà Nội" nhưng bị chấm sai.
- **Nguyên nhân:** chuỗi dựng sẵn (NFC) và chuỗi tổ hợp (NFD, thường gặp khi copy từ Word hoặc macOS) khác nhau về byte.
- **Cách làm đúng:** `Normalize(NormalizationForm.FormC)` cả đáp án lẫn bài làm trước khi so sánh; nên chuẩn hóa NFC ngay khi lưu nội dung.
- Với `IgnoreAccent`: `đ/Đ` không tách được bằng NFD, phải map thủ công.
- Dùng `ToLowerInvariant()`, không dùng `ToLower()`, vì kết quả của `ToLower()` phụ thuộc culture của server.

## 5. Retry strategy và transaction tự mở

- **Triệu chứng:** `InvalidOperationException: The configured execution strategy 'NpgsqlRetryingExecutionStrategy' does not support user-initiated transactions.` (DbContext bật `EnableRetryOnFailure(maxRetryCount: 3)`).
- **Cách làm đúng:** bọc toàn bộ khối transaction:
  ```csharp
  var strategy = db.Database.CreateExecutionStrategy();
  await strategy.ExecuteAsync(async () => { await using var tx = await db.Database.BeginTransactionAsync(ct); ... });
  ```
- Khối bên trong phải an toàn khi bị chạy lại: không gửi email, không gọi dịch vụ ngoài bên trong khối (mục 19d).
- **Lỗi lúc commit làm mất dữ liệu mà vẫn báo thành công (CS-103).** `SaveChanges` xong thì EF coi giá trị mới là đã lưu; commit hỏng, database rollback nhưng `ChangeTracker` không. Lần chạy lại đọc trúng entity cũ trong bộ nhớ, thấy không có gì thay đổi nên không ghi.
  - Dùng `db.InTransactionAsync(...)`: từ lần chạy thứ hai nó tự gọi `ChangeTracker.Clear()`. Tự viết `CreateExecutionStrategy()` thì phải tự gọi `Clear()` ở đầu khối.
  - **Entity cần sửa phải được nạp bên trong khối.** Entity nạp từ trước bị bỏ theo dõi ở lần chạy lại, sửa nó sẽ không được lưu. Entity mới tạo từ trước thì được, miễn là `Add` nằm trong khối.
  - Không gọi `Clear()` vô điều kiện trong hàm dùng chung: nơi gọi có thể đang giữ thay đổi chưa lưu.
  - Test: `CommitRetryTests` ép lỗi `40001` đúng lúc commit (`ProbedApiFactory`). Thêm thao tác ghi quan trọng thì thêm ca ở đó.

## 6. Khóa dòng khi nộp bài / lưu đáp án (D-21)

- EF Core không có API cho `SELECT ... FOR UPDATE`. Dùng `IAttemptLock.LockAsync` (`Infrastructure/Persistence/AttemptLock.cs`):
  ```csharp
  await db.Database.ExecuteSqlInterpolatedAsync(
      $"SELECT 1 FROM \"ExamAttempts\" WHERE \"Id\" = {attemptId} FOR UPDATE", ct);
  // sau đó mới đọc attempt bằng EF trong cùng transaction
  ```
  Câu lệnh phải nằm **bên trong** transaction; `LockAsync` ném lỗi nếu chưa mở transaction. Khóa giữ tới khi commit / rollback.
- Hoặc với job tự nộp, dùng chuyển trạng thái nguyên tử:
  ```csharp
  var claimed = await db.ExamAttempts
      .Where(a => a.Id == id && a.Status == AttemptStatus.InProgress)
      .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AttemptStatus.AutoSubmitted) /* ... */, ct);
  if (claimed == 0) return; // người khác đã xử lý
  ```
- Không đọc trạng thái rồi kiểm tra ở C# mà không khóa, vì sẽ bị race condition.
- **Chấm điểm và sửa đáp án phải khóa nhau** (`IAttemptLock.LockAnswerKeyAsync`, khóa advisory theo phiên bản đề). Khóa dòng lượt thi không đủ: lượt đang nộp đọc đáp án cũ nhưng chưa ghi kết quả, nên lần chấm lại không thấy nó và bài giữ điểm sai.
  - `GradingService` giữ khóa chung từ trước khi đọc đáp án tới lúc commit. Mọi nơi ghi điểm phải đi qua service này, trong cùng transaction với việc lưu kết quả.
  - Sửa đáp án / hủy câu giữ khóa riêng ở bước 1, đọc câu hỏi **sau** khi có khóa. Danh sách lượt cần chấm lại lấy sau khi bước 1 commit.
  - Thứ tự cố định: khóa lượt thi trước, khóa đáp án sau. Đang giữ khóa riêng thì không khóa lượt thi, nếu không sẽ deadlock.

## 7. Unique index có điều kiện và lỗi trùng khóa

- Khi 2 request `start` chạy song song, request thua nhận `PostgresException` có `SqlState = "23505"` (`PostgresErrorCodes.UniqueViolation`), được bọc trong `DbUpdateException`.
- **Cách làm đúng:** nhận biết qua `IAttemptLock.IsUniqueViolation(ex)` tại `IAttemptService.StartAsync`, rồi trả về lượt đang làm. Không để lỗi lọt ra thành 500.
- Lỗi trùng `Code` không được bắt riêng thì `GlobalExceptionHandler` chuyển mọi `23505` thành 409 `DUPLICATE_CODE`.
- EF: khai báo partial index bằng `.HasFilter("\"Status\" = 'IN_PROGRESS'")` — tên cột trong filter phải nháy kép kiểu PostgreSQL, không dùng `[Status]`.
- **Unique index có cột cho phép NULL:** mặc định PostgreSQL coi các NULL là khác nhau, nên hai dòng `(X, NULL)` không bị chặn. Cần chặn thì thêm `.AreNullsDistinct(false)` (`NULLS NOT DISTINCT`), như `UQ_SubmissionEmails_Attempt_Recipient` và `UX_PracticeSections_Parent_Name`.
- **Sau một lỗi trong transaction, PostgreSQL hủy cả transaction** (`25P02: current transaction is aborted`): không chạy tiếp được câu lệnh nào trên transaction đó. Phải rollback rồi làm lại trên transaction mới.

## 8. Sắp xếp lại thứ tự vi phạm unique

- **Triệu chứng:** đổi chỗ câu 1 và câu 2 thì vi phạm `UQ_ExamQuestions_Order`.
- **Nguyên nhân:** unique index của PostgreSQL được kiểm tra ngay ở từng dòng được ghi (không trì hoãn tới cuối transaction), còn EF gửi nhiều câu `UPDATE` riêng lẻ.
- **Cách làm đúng:** trong một transaction, bước 1 đặt `QuestionOrder = QuestionOrder + 100000` (hoặc giá trị âm) cho mọi dòng bằng `ExecuteUpdateAsync`, bước 2 ghi thứ tự cuối cùng.

## 9. Multiple cascade paths

- **Triệu chứng (bản SQL Server):** migration lỗi `may cause cycles or multiple cascade paths`. PostgreSQL không báo lỗi này, nhưng quy tắc dưới đây vẫn giữ: không để DB tự xóa dây chuyền dữ liệu lượt thi / kết quả.
- **Nguyên nhân:** convention của EF đặt `Cascade` cho FK bắt buộc; `ExamAttempts → Exams` và `ExamAttempts → ExamVersions → Exams` tạo thành hai đường cascade.
- **Cách làm đúng:** trong `ConfigureConventions` / `OnModelCreating`, đặt mọi FK thành `DeleteBehavior.Restrict` (D-16):
  ```csharp
  foreach (var fk in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
      fk.DeleteBehavior = DeleteBehavior.Restrict;
  ```

## 10. Khóa chính GUID

- Khóa cấu hình `ValueGeneratedOnAdd()`: EF Core (Npgsql) tự sinh `uuid` tuần tự theo thời gian phía client khi `Add`. Đây là cách đúng.
- **Không** tự gán `Guid.NewGuid()` cho khóa chính (ngẫu nhiên, làm index B-tree phân mảnh).
- Entity cần Id ngay trong domain (ví dụ `ExamPoolRule`) dùng `Guid.CreateVersion7()` kèm `ValueGeneratedNever()` (mục 19b). PostgreSQL sắp xếp `uuid` theo byte từ trái sang nên UUIDv7 vẫn tuần tự — hạn chế "không dùng UUIDv7" của bản SQL Server không còn áp dụng.
- Nếu cần Id trước khi `SaveChanges`: gọi `db.Add(entity)` rồi đọc `entity.Id` (EF sinh ngay khi Add).

## 11. `DateTime.UtcNow` rải rác trong code

- Không test được logic hết giờ.
- **Cách làm đúng:** inject `TimeProvider`; dùng `_time.GetUtcNow().UtcDateTime`. Test dùng `FakeTimeProvider` và `Advance(...)`.
- `BackgroundService` dùng `PeriodicTimer` dựa trên `TimeProvider` để test được worker.

## 12. N+1 và tải thừa dữ liệu

- Query đọc: `AsNoTracking()` và `Select` thẳng sang DTO.
- Tải lượt thi cho học viên: **một** query lấy câu hỏi, option và câu trả lời (projection), không lặp theo từng câu.
- Chấm điểm: tải toàn bộ `ExamQuestions` của version cùng option / đáp án chấp nhận một lần, rồi chấm trong bộ nhớ.
- Gọi `AsSplitQuery()` khi `Include` từ hai collection cùng cấp trở lên. Không tách thì số dòng nhân lên: đề 20 quy tắc bốc × 100 câu × 4 phương án thành 160.000 dòng, mỗi dòng lặp lại nội dung câu hỏi (CS-102). `PoolQueryRowsTests` đếm số dòng của truy vấn lớn nhất.
- Log cảnh báo khi một request thực hiện trên 20 query (dev).

## 13. Lộ đáp án qua serialize

- Không bao giờ trả entity EF ra API.
- DTO của học viên là type riêng; không kế thừa từ DTO của admin.
- Không dùng `[JsonIgnore(Condition = ...)]` để "ẩn tạm".
- Có test duyệt JSON (`08-kiem-thu.md` mục 4).

## 14. Frontend

- **Access token trong `localStorage`:** cấm (D-15).
- **Nhiều instance Axios hoặc refresh song song:** dùng một instance duy nhất và một promise refresh dùng chung.
- **`setInterval` làm nguồn thời gian:** timer bị trễ khi tab ở nền. Luôn tính lại từ `expiredAt` và `clockOffsetMs`.
- **Race khi autosave:** mỗi thời điểm chỉ một request lưu đang chạy; dùng `clientSeq`.
- **Autosave không có `clientSeq`** (ô chấm công, `useCellAutosave`): server ghi đè theo thứ tự xử lý, nên mọi lần lưu phải nối đuôi trong một hàng đợi chung, kể cả khi đổi tab hay đổi tháng. Lấy giá trị **lúc tới lượt gửi**, không phải lúc xếp hàng. Số vừa gõ chỉ thôi hiện khi dữ liệu mới đã tải về. Đổi người đăng nhập (`userSession.version()`) thì bỏ phần chưa gửi.
- **Ảnh xem trước dùng `blob:` bị CSP chặn:** `img-src` của Nginx chỉ có `'self'`, `data:` và vài host ảnh, còn dev server không đặt CSP nên lỗi chỉ lộ sau Nginx. Dùng `data:` (`utils/answerImage.ts`).
- **Kiểm tra loại file bằng `file.type`:** Windows thường để trống `type` của file HEIC. Xét thêm phần mở rộng.
- **`parseFloat` cho số kiểu Việt:** xem mục 3.
- **`dangerouslySetInnerHTML` / `rehype-raw`:** cấm với nội dung câu hỏi.
- **Mất dữ liệu form:** React Hook Form với `shouldUnregister: false` khi đổi loại câu hỏi, và hỏi xác nhận trước khi xóa option.

## 15. Thư viện và license (D-19)

- **FluentAssertions ≥ 8** cần license trả phí cho mục đích thương mại. Dùng **AwesomeAssertions**.
- **MediatR, AutoMapper** đã chuyển sang license thương mại. **Không dùng.**
- **Swashbuckle:** chỉ dùng phần `SwaggerUI`; tài liệu OpenAPI do `Microsoft.AspNetCore.OpenApi` sinh ra.
- Thêm package mới: kiểm tra license (MIT / Apache-2.0 / BSD là ổn) và ghi vào `Directory.Packages.props`.

## 16. Migration

- Không gọi `Database.Migrate()` khi khởi động ở Staging / Production (`09-van-hanh.md` mục 4).
- Không sửa migration đã được áp dụng; tạo migration mới.
- Partial index, CHECK constraint và cột `RowVersion` phải được khai báo trong EF configuration (`HasFilter`, `ToTable(t => t.HasCheckConstraint(...))`, `IsConcurrencyToken()`), không chèn tay vào migration, để model và DB không lệch nhau.
- **`RowVersion` không tự tăng trên PostgreSQL** (không có kiểu tương đương `rowversion`; dự án không dùng cột hệ thống `xmin`). Cột là `bytea` + `IsConcurrencyToken()`, và `ELearningDbContext.SaveChanges[Async]` ghi 16 byte mới cho mọi entity `IHasRowVersion` đang `Added` / `Modified`. Hệ quả: `ExecuteUpdateAsync` và SQL tay bỏ qua bước này — nếu cần chặn người đang mở form thì tự gán `RowVersion` mới trong câu lệnh.
- **Thêm `RowVersion` vào bảng đã có dữ liệu:** migration sinh ra điền mảng rỗng cho dòng cũ, còn API từ chối `rowVersion` rỗng nên các dòng đó không sửa được. Migration phải ghi giá trị khác rỗng, ví dụ `UPDATE "ExamAssignments" SET "RowVersion" = uuid_send("Id")` (`ExamAssignmentSettings`).
- Lịch sử migration bắt đầu từ `InitialPostgreSql` (D-35). Database SQL Server cũ không nâng cấp được bằng migration; phải chuyển dữ liệu riêng.

## 17. Phát hiện khi triển khai M1

- **Hai filtered index trên cùng cột bị EF gộp làm một.** `HasIndex(v => v.ExamId)` gọi hai lần trả về cùng một index builder, nên filter và tên của lần gọi sau ghi đè lần trước. Phải dùng overload có tên: `HasIndex(v => v.ExamId, "UX_ExamVersions_OnePublished")`.
- **CHECK constraint trên cột enum:** trên PostgreSQL so sánh chuỗi phân biệt hoa thường nên `'Published'` bị CHECK chặn đúng, không cần collation riêng. (Bản SQL Server từng phải đặt collation nhị phân cho cột enum; hằng `EnumCollation` còn sót trong `ELearningDbContext` không được dùng.) CHECK sinh từ enum bằng `HasEnumCheck<TEnum>()`, tên cột trong biểu thức phải nháy kép.
- **Sắp theo họ tên tiếng Việt:** collation mặc định của image PostgreSQL sắp theo mã ký tự, nên "Âu", "Đặng", "Đỗ" đứng sau "Vũ". Dùng `EF.Functions.Collate(u.FullName, VietnameseText.Collation)` (ICU `vi-x-icu` có sẵn trong PostgreSQL), và thêm khóa phụ duy nhất (`ThenBy(u => u.Id)`) khi có phân trang để người trùng tên không lặp hoặc sót giữa hai trang.
- **DB default với `bool` / `int`:** nếu cấu hình `HasDefaultValue(true)` cho `IsActive`, EF coi giá trị `false` là "chưa gán" và để DB ghi `true`. Không cấu hình DB default cho những cột này; gán giá trị trong constructor của entity. Chỉ an toàn trong hai trường hợp:
  - Default trùng giá trị mặc định của CLR: `ImageCount` 0, `BaseSalary` 0.
  - Enum không có giá trị 0 và khai báo thêm `HasSentinel((TEnum)0)`, để mọi giá trị thật đều được ghi: `EssayGradingMode`.
- **Code do EF sinh (migration) vi phạm analyzer**, ví dụ CA1861. Thư mục `Persistence/Migrations` được đánh dấu `generated_code` trong `.editorconfig`.
- **`dotnet ef migrations script --no-build` dùng bản build cũ**: sau khi thêm migration phải build lại trước khi sinh script.

## 18. Phát hiện khi triển khai M2–M3

- **Enum trên query string:** `JsonStringEnumConverter` chỉ áp dụng cho body JSON. `?questionType=FILL_IN` không bind được với model binding mặc định (nó chỉ hiểu `FillIn`). Đã thêm `SnakeCaseEnumModelBinderProvider` cho mọi enum ngoài body.
- **Xóa dòng con khi thay collection:** với FK `Restrict`, bỏ một entity con (có khóa riêng) khỏi collection làm EF ném lỗi "relationship severed". Phải dùng `ClientCascade` cho bảng con thuần túy. Bảng nối có khóa ghép chứa FK (`UserRoles`) không bị lỗi này vì EF tự xóa.
- **Đọc sequence:** `CodeGenerator` chạy `SELECT nextval('"QuestionCodeSequence"')` bằng ADO command trực tiếp trên connection của DbContext (gắn transaction hiện tại nếu có). Tên sequence phải nháy kép bên trong chuỗi vì là PascalCase.
- **Khóa theo tên thay cho khóa bảng:** sinh mã câu hỏi theo chuyên đề dùng `SELECT pg_advisory_xact_lock(hashtext(...))`, tự nhả khi transaction kết thúc; phải gọi trong transaction.
- **Hạn của JWT phải kiểm tra bằng cùng `TimeProvider`** với nơi phát token (`LifetimeValidator`). Nếu không, test dùng `FakeTimeProvider` sẽ sinh token "chưa có hiệu lực".
- **`AsSplitQuery` nằm trong gói relational**; tầng Application hiện tham chiếu `Microsoft.EntityFrameworkCore.Relational` và gói Npgsql nên dùng được, nhưng mọi API riêng của provider (`EF.Functions.ILike`…) làm Application phụ thuộc PostgreSQL (D-35).
- **Tìm kiếm không phân biệt hoa thường:** PostgreSQL `LIKE` phân biệt hoa thường. Dùng `EF.Functions.ILike(cột, Like.Contains(keyword))`; `Like.Escape` escape `\`, `%`, `_` bằng `\` (ký tự escape mặc định của PostgreSQL). So sánh bằng `ToLower()` trong LINQ được dịch thành `lower()`.

## 19. Phát hiện khi triển khai M4

- **SQL tay / Dapper trên PostgreSQL** (`ReportQuery`, các câu `ExecuteSql…`):
  - Mọi tên bảng và cột phải **nháy kép** (`"ExamAttempts"."Status"`); quên nháy → `relation "examattempts" does not exist`.
  - `COUNT(*)` và `SUM` của số nguyên trả `bigint`; ánh xạ vào thuộc tính `int` phải ép kiểu `COUNT(*)::int`.
  - Giá trị boolean viết `TRUE` / `FALSE`, không phải `1` / `0`. Giới hạn số dòng dùng `LIMIT n`, không phải `TOP n`. Nối chuỗi dùng `||`.
  - Alias không nháy (`AS TotalUsers`) bị hạ về chữ thường; Dapper ánh xạ không phân biệt hoa thường nên vẫn khớp. Alias trùng từ khóa phải nháy (`AS "Order"`).
- **Publish version mới:** phải lưu (SaveChanges) việc chuyển version cũ sang ARCHIVED trước khi publish version mới, trong cùng transaction. Nếu không, `UX_ExamVersions_OnePublished` bị vi phạm giữa chừng.
- **Unit test domain không có EF:** `Id` của entity là `Guid.Empty` cho tới khi được Add vào DbContext. Test dùng helper `WithId()` để mô phỏng entity đã lưu.

## 19b. Phát hiện khi làm pool ngẫu nhiên

- **Entity mới có Id gán sẵn bị EF coi là entity đã tồn tại.** `ExamPoolRule` sinh Id trong domain (để câu ứng viên tham chiếu ngay). Với khóa cấu hình "sinh khi thêm", EF thấy khóa đã có giá trị trong collection nên sinh UPDATE → `DbUpdateConcurrencyException` (0 dòng). Cách làm: `Property(x => x.Id).ValueGeneratedNever()` cho entity tự sinh Id.
- **Thuộc tính tính toán kiểu `IEnumerable<Entity>`** (ví dụ `ExamVersion.FixedQuestions`) bị EF hiểu là navigation và tạo FK bóng `ExamVersionId1`. Phải `Ignore(...)` trong configuration.
- **Enum mới phải thêm vào `DomainEnums`** của DbContext, nếu không cột thành `int` thay vì `VARCHAR(40)` UPPER_SNAKE_CASE (cột nào cần ngắn hơn thì đặt `HasMaxLength` riêng).

## 19c. Phát hiện khi triển khai Docker / Nginx

- **`location /x/` (có `/` cuối) + `proxy_pass` làm Nginx trả 301 cho request `/x`** (không có `/` cuối). Với `location /api/media/`, `POST /api/media` (upload ảnh) bị chuyển hướng và hỏng — chỉ lộ ra khi đi qua Nginx, không lộ khi dev qua Vite proxy. Cách làm: thêm `location = /api/media` khớp chính xác; bật `absolute_redirect off` để redirect giữ đúng host / cổng (container nghe 80, bên ngoài 8080).
- **Sau Cloudflare Tunnel, `$remote_addr` là địa chỉ của tunnel và `$scheme` là `http`** cho mọi khách. Mọi thứ dựa trên IP hoặc `Request.IsHttps` (rate limit, audit, cờ `Secure`) sai mà không báo lỗi. Trong Nginx dùng `$client_proto` thay cho `$scheme` khi báo cho API; thêm file template mới thì phải định nghĩa biến này. Không lấy IP từ `X-Forwarded-For` của Cloudflare: phần đầu do khách tự gửi (D-103).
- **Biến `${X}` trong template Nginx chỉ được thay khi biến môi trường tồn tại.** Thêm biến mới thì đặt mặc định bằng `ENV` trong Dockerfile, nếu không image mới chạy với file compose cũ sẽ không khởi động. Giá trị người vận hành tự gõ phải được kiểm trong `/docker-entrypoint.d/*.envsh` trước khi render: Nginx gặp giá trị sai là dừng, trong khi `docker compose up -d` vẫn báo thành công.
- **Ảnh `loading="lazy"` không tải khi tab bị ẩn**: kiểm tra tự động trên trình duyệt ẩn sẽ thấy ảnh `complete=false` dù server trả đúng — không phải lỗi.

## 19d. Phát hiện khi làm ảnh bài làm, email và ngân hàng nhỏ (D-80, D-81)

- **File và transaction không cùng commit.** Thêm ảnh: ghi file trước, lưu DB sau, không lưu được thì xóa file. Xóa ảnh: xóa dòng, commit, rồi mới xóa file. Làm ngược lại thì transaction hỏng sẽ mất ảnh của bài vẫn còn.
- **Gửi email không được trùng và không được nằm trong transaction** (`SubmissionEmailService`):
  - Nhận dòng bằng `ExecuteUpdateAsync` có điều kiện `Status = PENDING`; trả 0 dòng nghĩa là tiến trình khác đã nhận.
  - Gửi thư và ghi kết quả bằng `CancellationToken.None`: hủy giữa chừng khi ứng dụng dừng thì không biết thư đã đi hay chưa.
  - Dòng kẹt ở `SENDING` chuyển `FAILED`, không tự gửi lại.
  - Không log exception gốc của máy chủ mail, vì thông báo có thể chứa địa chỉ người nhận.
- **Cắt chuỗi theo độ dài có thể cắt đôi một cặp surrogate** (emoji); PostgreSQL từ chối chuỗi hỏng đó. Kiểm tra `char.IsHighSurrogate` ở ký tự cuối trước khi cắt (`QuestionSet`).
- **`deploy/scripts/media-sync.sh` chỉ chép file ở đúng độ sâu 2** dưới thư mục media. File bài làm phải nằm thẳng trong `answers/`; chia thêm thư mục con thì bản sao lưu bỏ sót.

## 19e. Phát hiện khi làm cảnh báo câu trùng (D-104)

- **Mọi lần `SaveChanges` sửa dòng `Questions` đều đổi `RowVersion`**, và bản nháp so `RowVersion` để báo "Câu gốc đã thay đổi". Job nền ghi thêm cột vào `Questions` sẽ làm mọi bản nháp báo nhầm. Dữ liệu suy ra từ câu phải nằm ở bảng riêng.
- **Sửa nội dung hoặc xóa câu phải khóa dòng rồi mới nạp, kèm `Include(q => q.Fingerprint)`** (`LockQuestionAsync`, `LockCategoryQuestionsAsync`, trong transaction). Thiếu `Include` thì EF chèn dòng thứ hai (trùng khóa) hoặc xóa câu bị khóa ngoại chặn. Thiếu khóa thì job tính bù chen vào giữa, người dùng nhận 409.
- **Đổi quy tắc trong `QuestionTextNormalizer` hoặc `QuestionContentKeys` thì phải tăng `QuestionFingerprint.CurrentRuleVersion`.** Quên thì câu cũ giữ mã băm theo quy tắc cũ và không bao giờ khớp câu mới, không có lỗi nào báo.
- **Cảnh báo trùng không được đưa vào `issues`** của kết quả nhập: giao diện và lần nhập thật coi mọi phần tử của `issues` là lỗi chặn nhập.
- **`NOT EXISTS` trên bảng vừa được ghi hàng loạt có thể rất chậm.** PostgreSQL chưa có thống kê nên chọn nested loop: đo 4 giây với 10.000 câu, so hai phép `COUNT(*)` thì cả request kiểm tra chỉ còn 8–41 ms. Câu truy vấn chạy ngay sau khi nạp dữ liệu phải đo lúc bảng chưa `ANALYZE`.
- **Test lùi migration rồi lưu câu hỏi bằng code hiện tại** sẽ gặp schema chưa có `QuestionFingerprints`. Lùi bằng `SqlServerTestDatabase.MigrateAsync(context, target)`, không gọi thẳng `IMigrator`. Hàm này dựng tạm cả các cột nhóm biến thể và dữ liệu dò cặp.

## 19f. Phát hiện khi làm màn rà câu trùng và nhóm biến thể (D-105, D-106)

- **PostgreSQL không tự dùng index trigram cho phép `%`**, vì coi phép này rẻ như phép so thường. Đo với 10.000 câu: duyệt cả bảng 0,35 giây mỗi câu, qua index 0,03 giây. `QuestionPairScanner` tắt `enable_seqscan` **và** `enable_indexscan` trong đúng transaction dò; chỉ tắt cái đầu thì PostgreSQL chuyển sang duyệt cả khóa chính, vẫn chậm.
- **Điều kiện `A OR NOT EXISTS (...)` làm chi phí ước tính vọt lên**, PostgreSQL bật biên dịch JIT và mất thêm 0,5 giây mỗi truy vấn. Danh sách cặp viết lại thành một `NOT EXISTS` trên các quyết định còn hiệu lực: đếm 49.000 cặp từ 560 ms còn 27 ms.
- **Job nền nặng phải nghỉ theo thời gian vừa chạy, không nghỉ cố định.** Lô 1,5 giây mà nghỉ 0,2 giây thì PostgreSQL một CPU mất gần trọn cho job; lưu bài p50 từ 21 ms lên 153 ms. Job nặng mới thì dùng lại `IExamActivityService` để nhường giờ thi.
- **Đo tải ở PostgreSQL một CPU phải chạy từ 8 phút trở lên và có lượt đối chứng tắt job.** Hàng chờ thỉnh thoảng tự dồn 10–20 giây kể cả khi không có job, nên lượt đo 2 phút cho kết quả đẹp hoặc xấu là do may rủi.
- **`pg_trgm` bỏ qua mọi ký hiệu**, nên `x+1` và `x-1` giống nhau 100%. Phải đổi phép toán thành từ trước (`QuestionTextNormalizer.ToCompareText`). Thêm ký hiệu mới vào bảng `SymbolWords` thì cũng phải tăng `CurrentRuleVersion`.
- **Bốc lần lượt từng quy tắc có thể lấy mất nhóm duy nhất mà quy tắc sau cần.** Mọi chỗ bốc, kiểm tra lúc publish và ma trận phải dùng chung `VariantGroupDraw.Pick`; hai cách tính khác nhau thì đề qua được publish mà học viên lại thiếu câu.
- **Thứ tự khóa:** gắn nhóm và xóa câu lấy khóa chung của nhóm (`LockQuestionRelationsAsync`) trước, rồi khóa câu theo Id tăng dần, rồi mới ghi `QuestionPairs`. Làm ngược thì hai người xóa cùng lúc bị deadlock. Job dò cặp không chờ khóa nào: câu đang bị giữ thì để lượt sau.
- **Đổi nhóm không làm `RowVersion` đổi**, nên `sourceChanged` không phát hiện được. Bản nháp so mã nhóm riêng (`variantGroupsChanged`).

## 20. Quyết định / Giả định

- Mọi mục trong file này là quy tắc bắt buộc. Nếu có lý do để làm khác thì phải ghi lại thành quyết định mới trong `00-muc-luc.md`.
