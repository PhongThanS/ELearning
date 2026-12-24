# 04b — Cơ sở dữ liệu (phần 2): lượt thi, kết quả, audit, index

Quy ước chung xem `04a-csdl-danh-muc-de-thi.md` mục 1. Database là **PostgreSQL**; các khối DDL dưới đây còn viết theo ký hiệu SQL Server, đọc kiểu dữ liệu theo bảng quy đổi ở `04a` mục 1 (`UNIQUEIDENTIFIER` = `uuid`, `DATETIME2(3)` = `timestamptz`, `BIT` = `boolean`, `ROWVERSION` = `bytea` do ứng dụng ghi; `DEFAULT` không có trong DB trừ các cột liệt kê ở `04a` mục 1…).

## 1. Lượt thi

```sql
CREATE TABLE ExamAttempts (
    Id                   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ExamAttempts PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    ExamId               UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamAttempts_Exam    REFERENCES Exams(Id),
    ExamVersionId        UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamAttempts_Version REFERENCES ExamVersions(Id),
    UserId               UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamAttempts_User    REFERENCES Users(Id),
    AttemptNumber        INT            NOT NULL,
    Status               VARCHAR(30)    NOT NULL
        CONSTRAINT CK_ExamAttempts_Status CHECK (Status IN ('IN_PROGRESS','SUBMITTED','AUTO_SUBMITTED','CANCELLED')),
    SubmitReason         VARCHAR(30)    NULL
        CONSTRAINT CK_ExamAttempts_SubmitReason CHECK (SubmitReason IN ('STUDENT','TIME_EXPIRED','FORCED_BY_ADMIN')),
    StartedAt            DATETIME2(3)   NOT NULL,
    ExpiredAt            DATETIME2(3)   NOT NULL,
    TimeExtensionMinutes INT            NOT NULL CONSTRAINT DF_ExamAttempts_TimeExtension DEFAULT 0,
    SubmittedAt          DATETIME2(3)   NULL,
    CancelledAt          DATETIME2(3)   NULL,
    CancelledBy          UNIQUEIDENTIFIER NULL CONSTRAINT FK_ExamAttempts_CancelledBy REFERENCES Users(Id),
    CancelReason         NVARCHAR(500)  NULL,
    QuestionCount        INT            NOT NULL,
    StartedIp            VARCHAR(45)    NULL,
    StartedUserAgent     NVARCHAR(500)  NULL,
    SubmittedIp          VARCHAR(45)    NULL,
    CreatedAt            DATETIME2(3)   NOT NULL CONSTRAINT DF_ExamAttempts_CreatedAt DEFAULT SYSUTCDATETIME(),
    RowVersion           ROWVERSION     NOT NULL,
    CONSTRAINT UQ_ExamAttempts_User_Exam_Number UNIQUE (UserId, ExamId, AttemptNumber),
    CONSTRAINT CK_ExamAttempts_Time CHECK (ExpiredAt > StartedAt),
    CONSTRAINT CK_ExamAttempts_Submitted CHECK (
        (Status IN ('SUBMITTED','AUTO_SUBMITTED') AND SubmittedAt IS NOT NULL AND SubmitReason IS NOT NULL) OR
        (Status IN ('IN_PROGRESS','CANCELLED')))
);
-- D-07: mỗi (UserId, ExamId) tối đa 1 lượt đang làm
CREATE UNIQUE INDEX UX_ExamAttempts_OneInProgress ON ExamAttempts(UserId, ExamId) WHERE Status = 'IN_PROGRESS';
-- Job tự nộp (D-05)
CREATE INDEX IX_ExamAttempts_InProgress_Expired ON ExamAttempts(ExpiredAt) WHERE Status = 'IN_PROGRESS';
CREATE INDEX IX_ExamAttempts_Exam    ON ExamAttempts(ExamId, Status) INCLUDE (UserId, SubmittedAt);
CREATE INDEX IX_ExamAttempts_Version ON ExamAttempts(ExamVersionId, Status);
```

- `UQ_ExamAttempts_User_Exam_Number` đã phục vụ luôn truy vấn "đếm lượt của user cho đề", nên không cần thêm index `(UserId, ExamId)` riêng.
- **Tính nhất quán `ExamId` và `ExamVersionId`:** `ExamId` là cột phi chuẩn hóa để truy vấn nhanh. Domain đảm bảo `ExamVersion.ExamId = ExamId`. Có thể thêm composite FK `(ExamVersionId, ExamId) → ExamVersions(Id, ExamId)` kèm unique `(Id, ExamId)` trên `ExamVersions` nếu muốn DB tự enforce.
- **Spec gốc có `TotalScore` và `CorrectCount` trong bảng này.** Hai cột đã bị bỏ (D-20); dùng `ExamResults`.

```sql
CREATE TABLE AttemptQuestions (                    -- D-01: chỉ tham chiếu + thứ tự, không copy nội dung
    Id             UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_AttemptQuestions PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    AttemptId      UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_AttemptQuestions_Attempt      REFERENCES ExamAttempts(Id),
    ExamQuestionId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_AttemptQuestions_ExamQuestion REFERENCES ExamQuestions(Id),
    QuestionOrder  INT            NOT NULL,        -- thứ tự hiển thị trong lượt này
    OptionOrder    VARCHAR(200)   NULL,            -- ví dụ 'C,A,D,B'; NULL = theo ExamQuestionOptions.DisplayOrder
    HintOpenedAt   TIMESTAMPTZ    NULL,            -- D-63: lúc học viên mở gợi ý khi đang làm bài
    TimeSpentSeconds INT          NULL,            -- tổng giây câu hiện trên màn hình (client đo, server chặn ≤ thời gian đã trôi qua); NULL = chưa ghi nhận (02 mục 6.8); CK_AttemptQuestions_TimeSpent >= 0
    CONSTRAINT UQ_AttemptQuestions_Order    UNIQUE (AttemptId, QuestionOrder),
    CONSTRAINT UQ_AttemptQuestions_Question UNIQUE (AttemptId, ExamQuestionId)
);

CREATE TABLE AttemptAnswers (
    Id                UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_AttemptAnswers PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    AttemptQuestionId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_AttemptAnswers_Question REFERENCES AttemptQuestions(Id),
    AnswerText        NVARCHAR(MAX)  NULL,         -- chuỗi gốc của FILL_IN (TEXT / NUMBER) và chữ của bài tự luận (≤ 20.000 ký tự; giao diện không còn ô gõ từ D-89)
    ManualScore       DECIMAL(10,2)  NULL,         -- điểm chấm tay (ESSAY); giữ nguyên khi chấm lại tự động
    ManualComment     NVARCHAR(2000) NULL,
    ManualGradedBy    UNIQUEIDENTIFIER NULL REFERENCES Users(Id),
    ManualGradedAt    DATETIME2(3)   NULL,
    ImageCount        INT            NOT NULL DEFAULT 0,  -- D-80: số dòng AttemptAnswerImages; CK_AttemptAnswers_ImageCount 0–10
    AnswerNumber      DECIMAL(30,10) NULL,         -- giá trị đã parse khi NUMBER
    IsAnswered        BIT            NOT NULL CONSTRAINT DF_AttemptAnswers_IsAnswered DEFAULT 0,
    IsMarkedForReview BIT            NOT NULL CONSTRAINT DF_AttemptAnswers_IsMarked DEFAULT 0,
    ClientSeq         BIGINT         NOT NULL CONSTRAINT DF_AttemptAnswers_ClientSeq DEFAULT 0,   -- D-18
    AnsweredAt        DATETIME2(3)   NULL,         -- giờ server lần ghi cuối
    SaveCount         INT            NOT NULL CONSTRAINT DF_AttemptAnswers_SaveCount DEFAULT 0,
    IsCorrect         BIT            NULL,         -- điền khi chấm
    Score             DECIMAL(10,2)  NULL,
    GradedAt          DATETIME2(3)   NULL,
    CONSTRAINT UQ_AttemptAnswers_Question UNIQUE (AttemptQuestionId)
);

CREATE TABLE AttemptAnswerOptions (                -- option đã chọn (SINGLE / MULTIPLE / TRUE_FALSE)
    AttemptAnswerId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_AttemptAnswerOptions_Answer REFERENCES AttemptAnswers(Id),
    OptionCode      VARCHAR(10)    NOT NULL,
    CONSTRAINT PK_AttemptAnswerOptions PRIMARY KEY (AttemptAnswerId, OptionCode)
);

CREATE TABLE AttemptEvents (                       -- ghi nhận để răn đe / đối chiếu, không phải chống gian lận tuyệt đối
    Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AttemptEvents PRIMARY KEY,
    AttemptId  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_AttemptEvents_Attempt REFERENCES ExamAttempts(Id),
    EventType  VARCHAR(40)    NOT NULL CONSTRAINT CK_AttemptEvents_Type CHECK (EventType IN
        ('VISIBILITY_HIDDEN','VISIBILITY_VISIBLE','WINDOW_BLUR','WINDOW_FOCUS',
         'FULLSCREEN_EXIT','OFFLINE','ONLINE','MULTI_TAB_DETECTED','PAGE_RELOAD','PASTE')),
    ClientTime DATETIME2(3)   NULL,                -- chỉ để tham khảo
    ServerTime DATETIME2(3)   NOT NULL CONSTRAINT DF_AttemptEvents_ServerTime DEFAULT SYSUTCDATETIME(),
    IpAddress  VARCHAR(45)    NULL,
    Detail     NVARCHAR(500)  NULL
);
CREATE INDEX IX_AttemptEvents_Attempt ON AttemptEvents(AttemptId, ServerTime);
```

### 1.1 Ảnh bài làm tự luận (D-80, migration `ManualEssayGradingAndSubmissions`)

**AttemptAnswerImages**: mỗi dòng một ảnh.

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| AttemptAnswerId | uuid FK → AttemptAnswers | index `IX_AttemptAnswerImages_Answer` |
| DisplayOrder | int | Thứ tự trang, 1..n |
| StorageKey | varchar(32) | Tên file ngẫu nhiên trong `Media:RootPath/answers/`; duy nhất (`UQ_AttemptAnswerImages_StorageKey`) |
| ContentType | varchar(50) | CHECK `image/jpeg`, `image/png` |
| SizeBytes | int | CHECK > 0 |
| CreatedAt | timestamptz | |

- Thêm / xóa / sắp thứ tự khóa dòng `ExamAttempts` như lưu đáp án (D-21) và ghi lại `AttemptAnswers.ImageCount`, `IsAnswered` trong cùng transaction. Câu chỉ có ảnh vẫn là đã trả lời, kể cả sau lần tự lưu tiếp theo.
- Ngoại lệ của D-16: học sinh xóa được ảnh khi đang làm bài; xóa đề kèm kết quả (D-54) và dọn tài khoản khóa quá hạn (D-41) xóa cả dòng và file. File luôn bị xóa **sau** khi transaction commit; xóa file lỗi thì chỉ ghi cảnh báo.
- Giới hạn 10 MB mỗi ảnh kiểm ở ứng dụng, không có CHECK.

### 1.1a Ảnh đã chữa (D-95, migration `GradedAnswerImages`)

**AttemptAnswerGradedImages**: mỗi dòng một ảnh giáo viên đã chữa. Tách khỏi `AttemptAnswerImages` vì bảng đó được đếm là ảnh của học sinh (`ImageCount`, email, màn làm bài).

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| AttemptAnswerId | uuid FK → AttemptAnswers | index `IX_AttemptAnswerGradedImages_Answer` |
| PageNumber | int | Trang của ảnh gốc, CHECK 1–10; không cần liên tục |
| StorageKey | varchar(32) | Tên file ngẫu nhiên, chung thư mục `answers/`; duy nhất (`UQ_AttemptAnswerGradedImages_StorageKey`) |
| ContentType | varchar(50) | CHECK `image/jpeg`, `image/png` |
| SizeBytes | int | CHECK > 0 |
| CreatedBy | uuid NULL FK → Users | Người nạp; NULL khi tài khoản đó bị xóa (D-41) |
| CreatedAt | timestamptz | |
| ReplacedAt | timestamptz NULL | NULL: đang dùng. Có giá trị: đã có bộ ảnh mới thay |

- `UX_AttemptAnswerGradedImages_Answer_Page`: duy nhất (`AttemptAnswerId`, `PageNumber`) với điều kiện `ReplacedAt IS NULL`.
- Ghi trong khóa lượt thi, cùng transaction với điểm. Dòng và file cũ không bị xóa khi thay ảnh.
- Xóa đề kèm kết quả (D-54) và dọn tài khoản học sinh (D-41) xóa mọi dòng và file, kể cả ảnh đã bị thay.

### 1.2 Ghi chú

- Mỗi lượt thi ghi tối đa **1.000 sự kiện**; vượt ngưỡng thì bỏ qua và chỉ tăng một bộ đếm trong log.
- **Lưu đáp án:**
  - Câu trắc nghiệm: xóa `AttemptAnswerOptions` cũ rồi chèn mới, cùng transaction với việc cập nhật `AttemptAnswers`.
  - Câu điền: chỉ cập nhật `AnswerText` và `AnswerNumber`.
  - Cả hai trường hợp chỉ thực hiện khi `@ClientSeq > ClientSeq`.

## 2. Kết quả

```sql
-- (sau MVP) ExamResults có thêm PendingManualCount INT NOT NULL: số câu tự luận chờ chấm tay (02-nghiep-vu mục 2.3)
CREATE TABLE ExamResults (                         -- D-20: nguồn điểm duy nhất
    Id              UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ExamResults PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
    AttemptId       UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamResults_Attempt REFERENCES ExamAttempts(Id),
    ExamId          UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamResults_Exam    REFERENCES Exams(Id),
    ExamVersionId   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamResults_Version REFERENCES ExamVersions(Id),
    UserId          UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamResults_User    REFERENCES Users(Id),
    TotalQuestion   INT            NOT NULL,
    AnsweredCount   INT            NOT NULL,
    CorrectCount    INT            NOT NULL,
    TotalScore      DECIMAL(10,2)  NOT NULL,
    MaxScore        DECIMAL(10,2)  NOT NULL CONSTRAINT CK_ExamResults_MaxScore CHECK (MaxScore > 0),
    Percentage      DECIMAL(5,2)   NOT NULL,
    Passed          BIT            NULL,           -- NULL khi version không có PassPercentage
    StartedAt       DATETIME2(3)   NOT NULL,
    SubmittedAt     DATETIME2(3)   NOT NULL,
    DurationSeconds INT            NOT NULL,       -- SubmittedAt − StartedAt, giới hạn bởi ExpiredAt
    GradingRevision INT            NOT NULL CONSTRAINT DF_ExamResults_GradingRevision DEFAULT 1,
    GradedAt        DATETIME2(3)   NOT NULL,
    RegradedAt      DATETIME2(3)   NULL,
    CONSTRAINT UQ_ExamResults_Attempt UNIQUE (AttemptId)
);
CREATE INDEX IX_ExamResults_Exam ON ExamResults(ExamId) INCLUDE (UserId, TotalScore, Percentage, Passed, SubmittedAt);
CREATE INDEX IX_ExamResults_User ON ExamResults(UserId, SubmittedAt DESC);

CREATE TABLE ExamResultHistory (                   -- D-11: điểm trước mỗi lần chấm lại
    Id                 BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ExamResultHistory PRIMARY KEY,
    ExamResultId       UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ExamResultHistory_Result REFERENCES ExamResults(Id),
    GradingRevision    INT            NOT NULL,
    CorrectCount       INT            NOT NULL,
    TotalScore         DECIMAL(10,2)  NOT NULL,
    Percentage         DECIMAL(5,2)   NOT NULL,
    Passed             BIT            NULL,
    AnswerKeyCorrectionId UNIQUEIDENTIFIER NOT NULL
        CONSTRAINT FK_ExamResultHistory_Correction REFERENCES AnswerKeyCorrections(Id),
    RecordedAt         DATETIME2(3)   NOT NULL
);
CREATE INDEX IX_ExamResultHistory_Result ON ExamResultHistory(ExamResultId);
```

- `TotalQuestion` và `MaxScore` không gồm câu tự luận của phiên bản `NONE` (D-70, D-80); `AnsweredCount` vẫn đếm câu tự luận đã làm.
- Còn câu chờ chấm (`PendingManualCount` > 0) thì `TotalScore` là tạm tính và `Passed` = NULL.
- **Chấm tay (D-80)** tính lại điểm tổng trên `ExamResults` nhưng không tăng `GradingRevision` và không ghi `ExamResultHistory`; điểm cũ và mới nằm ở audit `ANSWER_MANUALLY_GRADED`. `ExamResultHistory` chỉ dành cho chấm lại do sửa đáp án / hủy câu. Lần chuyển đổi của D-94 cũng không ghi vào đây, mà lưu ở mục 2.2.

**Điểm chính thức theo `RetakeScoringPolicy` (D-08)** được tính khi truy vấn:

```sql
SELECT r.*
FROM (
    SELECT r.*, ROW_NUMBER() OVER (
        PARTITION BY r.UserId
        ORDER BY CASE WHEN e.RetakeScoringPolicy = 'HIGHEST' THEN r.TotalScore END DESC,
                 r.SubmittedAt DESC) AS rn
    FROM ExamResults r
    JOIN ExamAttempts a ON a.Id = r.AttemptId AND a.Status <> 'CANCELLED'
    JOIN Exams e ON e.Id = r.ExamId
    WHERE r.ExamId = @ExamId
) r
WHERE r.rn = 1;
```

(Câu lệnh trên là minh họa logic; khi chạy trên PostgreSQL phải nháy kép tên bảng / cột. Trong code, điểm chính thức được tính bằng LINQ ở `ResultAdminService` và `AttemptService`.)

Với `LATEST`, biểu thức `CASE` trả về NULL nên thứ tự chỉ còn theo `SubmittedAt DESC`. Với `HIGHEST`, nếu hai lượt bằng điểm thì lấy lượt nộp sau.

### 2.1 Email bài nộp cho giáo viên (D-80, migration `ManualEssayGradingAndSubmissions`)

**SubmissionEmails**: hàng đợi và lịch sử gửi; mỗi (lượt thi, người nhận) một dòng.

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| AttemptId | uuid FK → ExamAttempts | |
| RecipientUserId | uuid FK → Users NULL | NULL khi không có người nhận |
| Status | varchar(20) | CHECK `PENDING`, `SENDING`, `SENT`, `FAILED`, `SKIPPED` |
| Tries | int | Số lần đã thử |
| NextTryAt | timestamptz NULL | Lần thử kế tiếp; khi `SENDING` là hạn coi như bị ngắt |
| ErrorCode | varchar(50) NULL | Mã lỗi hoặc lý do bỏ qua (`02` mục 2.4); không lưu nội dung lỗi của máy chủ mail |
| CreatedAt, SentAt | timestamptz | |

- `UQ_SubmissionEmails_Attempt_Recipient` (`NULLS NOT DISTINCT`) chặn gửi trùng, kể cả dòng không có người nhận. `IX_SubmissionEmails_Queue (NextTryAt)` chỉ trên `PENDING`, `SENDING`.
- `ErrorCode` khi `SKIPPED`: xem `02` mục 2.4. Khi gửi lỗi: `SMTP_NOT_CONFIGURED`, `SMTP_UNAVAILABLE`, `SMTP_TIMEOUT`, `SMTP_AUTH_FAILED`, `SMTP_TLS_FAILED`, `SENDER_REJECTED`, `COMPOSE_ERROR` (thử lại được); `RECIPIENT_REJECTED`, `MESSAGE_REJECTED` (thử lại khi máy chủ mail trả mã dưới 500); `INVALID_ADDRESS` (không thử lại). `INTERRUPTED`: tiến trình dừng giữa chừng.
- Không lưu địa chỉ email: lấy từ `Users` lúc gửi.
- Xóa đề kèm kết quả (D-54) xóa các dòng của lượt thi; dọn tài khoản khóa quá hạn (D-41) xóa dòng của lượt thi và dòng gửi tới tài khoản đó.

### 2.2 Giá trị cũ của lần chuyển đổi đề luyện (D-94, migration `ConvertPracticeEssayGrading`)

Ba bảng do migration dữ liệu `20261224051331_ConvertPracticeEssayGrading` tạo và điền trước khi cập nhật, chỉ dùng để quay lại. Hai file SQL quay lại, `essay-conversion-revert-with-old-code.sql` và `essay-conversion-revert-keep-new-code.sql`, nằm ở `backend/src/ELearning.Infrastructure/Persistence/Migrations/Scripts/`; chạy xong thì ba bảng bị gỡ. Cách chọn và lệnh chạy: `09` mục 5.8, không lùi bằng lệnh EF. Ba bảng không có trong model EF, code ứng dụng không đọc.

| Bảng | Khóa chính | Cột còn lại (giá trị trước khi chuyển) |
|---|---|---|
| `EssayConversionVersions` | `ExamVersionId` | `Status`, `EssayGradingMode`, `MaxScore`, `ConvertedAt` (lúc chuyển) |
| `EssayConversionResults` | `ExamResultId` | `ExamVersionId`, `TotalQuestion`, `CorrectCount`, `TotalScore`, `MaxScore`, `Percentage`, `Passed`, `PendingManualCount`, `GradingRevision`, `GradedAt` |
| `EssayConversionAnswers` | `AttemptAnswerId` | `ExamVersionId`, `Score`, `IsCorrect`, `GradedAt`; chỉ câu tự luận |

- **Cố ý không có FK:** FK `Restrict` sẽ chặn xóa đề (D-54) và dọn tài khoản (D-41). Dòng của lượt thi hoặc đề đã xóa bị bỏ qua khi quay lại.
- Chỉ có mã và điểm, không có tên hay bài làm. Dự kiến xóa ba bảng bằng một migration sau, khi người dùng xác nhận không cần quay lại.

## 3. Audit log

```sql
CREATE TABLE AuditLogs (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditLogs PRIMARY KEY,
    UserId      UNIQUEIDENTIFIER NULL,             -- không có FK: log phải tồn tại độc lập
    Action      VARCHAR(100)   NOT NULL,
    EntityName  VARCHAR(100)   NULL,
    EntityId    UNIQUEIDENTIFIER NULL,
    OldValue    NVARCHAR(MAX)  NULL,               -- JSON, đã loại bỏ trường nhạy cảm
    NewValue    NVARCHAR(MAX)  NULL,
    Reason      NVARCHAR(1000) NULL,
    IpAddress   VARCHAR(45)    NULL,
    UserAgent   NVARCHAR(500)  NULL,
    TraceId     VARCHAR(64)    NULL,
    CreatedAt   DATETIME2(3)   NOT NULL CONSTRAINT DF_AuditLogs_CreatedAt DEFAULT SYSUTCDATETIME()
);
CREATE INDEX IX_AuditLogs_CreatedAt ON AuditLogs(CreatedAt DESC);
CREATE INDEX IX_AuditLogs_User      ON AuditLogs(UserId, CreatedAt DESC);
CREATE INDEX IX_AuditLogs_Entity    ON AuditLogs(EntityName, EntityId);
```

- Danh sách `Action` và quy tắc loại bỏ trường nhạy cảm: xem `07-bao-mat.md`.
- **Lưu trữ:** giữ ít nhất 2 năm *(cần xác nhận)*; job dọn dẹp chuyển dữ liệu cũ sang bảng lưu trữ hoặc file.

## 3a. Điểm danh (D-31)

**AttendanceSessions** — một buổi học của lớp.

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| ClassroomId | uuid FK → Classrooms | |
| SessionDate | date | ngày học theo lịch Việt Nam |
| Topic | varchar(500) NULL | nội dung bài học |
| NextHomework | varchar(1000) NULL | BTVN giao cho buổi sau |
| HomeworkDeadline | varchar(200) NULL | hạn nộp BTVN (văn bản tự do) |
| ParentNote | varchar(1000) NULL | chú ý chung gửi phụ huynh trong báo cáo |
| LevelComment1 … LevelComment5 | varchar(5000) NULL | nhận xét chung cho học sinh phân loại 1…5 (D-47) |
| CreatedBy / CreatedAt | uuid FK → Users / timestamptz | |
| UpdatedBy / UpdatedAt | uuid FK → Users NULL / timestamptz NULL | |

Index: `UQ_AttendanceSessions_Classroom_Date` (ClassroomId, SessionDate) UNIQUE — vừa chặn trùng buổi vừa phục vụ tra theo tháng.

**AttendanceRecords** — điểm danh + BTVN của một học sinh trong một buổi.

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| SessionId | uuid FK → AttendanceSessions | |
| StudentId | uuid FK → Users | |
| Status | varchar(40) NULL | `PRESENT` / `LATE` / `ONLINE` / `EXCUSED` / `UNEXCUSED`; NULL = chưa điểm danh (CHECK) |
| HomeworkStatus | varchar(40) NULL | `EXCELLENT` / `DONE` / `PARTIAL` / `MISSING` (CHECK) |
| HomeworkScore | decimal(4,2) NULL | 0–10 (CHECK), tối đa 2 chữ số thập phân kiểm ở domain |
| AssessmentScore | decimal(4,2) NULL | điểm KTĐG (kiểm tra đánh giá) giáo viên nhập tay; 0–10 (`CK_AttendanceRecords_AssessmentScore`), tối đa 2 chữ số thập phân kiểm ở domain |
| Note | varchar(5000) NULL | nhận xét riêng |
| Level | int NULL | phân loại 1–5 trong buổi (`CK_AttendanceRecords_Level`); NULL = không phân loại (D-47) |
| UpdatedBy / UpdatedAt | uuid FK → Users NULL / timestamptz NULL | |

Index: `UQ_AttendanceRecords_Session_Student` UNIQUE, `IX_AttendanceRecords_Student`.
"Làm mới buổi" chỉ đặt các cột về NULL (kể cả `Level` và 5 nhận xét phân loại), không xóa dòng.

**MonthlyHomeworkScores** — điểm cuối tháng của báo cáo BTVN (`02` mục 5.2c): `Id` uuid PK, `ClassroomId` uuid NOT NULL (FK → Classrooms), `StudentId` uuid NOT NULL (FK → Users), `Year` int, `Month` int (`CK_MonthlyHomeworkScores_Month` 1–12), `FinalScore` numeric(4,2) NULL (`CK_MonthlyHomeworkScores_Score` 0–10; NULL = chưa nhập / đã xóa), `UpdatedBy` uuid NULL (FK → Users), `UpdatedAt` timestamptz. Unique `UQ_MonthlyHomeworkScores_Class_Month_Student` (`ClassroomId`, `Year`, `Month`, `StudentId`). Lớp có dòng ở bảng này không xóa được (như lớp có buổi điểm danh); dọn tài khoản bị khóa xóa dòng của học sinh và để trống `UpdatedBy`.

**StudentContacts** — liên hệ phụ huynh, PK = `UserId` (FK → Users): `ParentName` varchar(200) NULL, `ParentPhone` varchar(20) NULL, `StudentPhone` varchar(20) NULL (D-43),
`UpdatedBy`, `UpdatedAt`. Tách khỏi `Users` để không đụng luồng tài khoản; ẩn danh hóa user xóa trắng tên và số điện thoại phụ huynh. Sửa từ trang Người dùng (D-43), Điểm danh (D-31) và popup học phí của trang Kế toán (D-97).

## 3b. Gửi tin Zalo cho phụ huynh (D-45)

**ZaloBroadcasts** — một đợt gửi của giáo viên cho một lớp. Không sửa sau khi tạo.

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| ClassroomId | uuid FK → Classrooms | |
| Kind | varchar(40) | `DAILY_REPORT` / `ANNOUNCEMENT` (CHECK) |
| SessionDate | date NULL | ngày buổi học (báo cáo) |
| Content | varchar(400) NULL | nội dung thông báo chung |
| CreatedBy / CreatedAt | uuid FK → Users / timestamptz | |
| CancelledAt | timestamptz NULL | lúc giáo viên hủy các tin đang chờ |

Index: `IX_ZaloBroadcasts_Classroom_CreatedAt` (ClassroomId, CreatedAt).

**ZaloMessages** — một tin tới một phụ huynh (một học sinh), cũng là hàng đợi gửi.

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| BroadcastId | uuid FK → ZaloBroadcasts | |
| StudentId | uuid FK → Users | |
| RecipientName | varchar(200) NULL | tên phụ huynh lúc gửi (bản chụp) |
| Phone | varchar(15) | dạng `84912345678`, không dấu `+` |
| TemplateId | varchar(100) | mã mẫu ZNS lúc tạo (bản chụp) |
| TemplateData | text | JSON `{tham số: giá trị}` đã soạn sẵn |
| TrackingId | varchar(40) | mã gửi cho Zalo, UNIQUE |
| Status | varchar(40) | `PENDING` / `SENDING` / `SENT` / `FAILED` / `CANCELLED` (CHECK); **concurrency token** |
| Attempts | int | số lần đã thử (kể cả gửi lại) |
| CreatedAt / SendingAt / SentAt | timestamptz (2 cột sau NULL) | |
| ProviderMessageId | varchar(100) NULL | `msg_id` Zalo trả về |
| ErrorCode / ErrorMessage | varchar(50) / varchar(500) NULL | `ZNS_<mã Zalo>`, `ZALO_AUTH`, `SEND_ERROR`, `INTERRUPTED` |

Index: `UQ_ZaloMessages_TrackingId`, `IX_ZaloMessages_Broadcast`, `IX_ZaloMessages_Queue` (Status, CreatedAt) có filter `Status IN ('PENDING','SENDING')`.
Token Zalo OA lưu ở `SystemSettings` khóa `Zalo.OaToken` (JSON; xem `09` mục 7b). Không xóa cứng (D-16). Ẩn danh hóa user hủy các tin `PENDING` của học sinh đó, đặt `Phone` = `ANONYMIZED`, xóa `RecipientName` và `TemplateData` (dữ liệu cá nhân). Job xóa tài khoản khóa quá hạn (D-41) xóa `ZaloMessages` của học sinh; tài khoản là người tạo `ZaloBroadcasts` thì được giữ lại như tác giả nội dung chung.

## 3c. Báo câu hỏi lỗi (D-46)

**QuestionReports** — học sinh báo một câu bị lỗi sau khi nộp bài. Không xóa cứng (D-16), trừ khi tài khoản học sinh bị xóa tự động (D-41).

| Cột | Kiểu | Ghi chú |
|---|---|---|
| Id | uuid PK | |
| AttemptId | uuid FK → ExamAttempts | lượt thi đã nộp |
| ExamId | uuid FK → Exams | để lọc theo đề |
| ExamQuestionId | uuid FK → ExamQuestions | câu trong **snapshot đề**, không phải câu ngân hàng |
| QuestionOrder | int | số câu học sinh thấy trong bài của mình |
| ReportedBy | uuid FK → Users | học sinh |
| Reason | varchar(40) | `WRONG_ANSWER` / `WRONG_CONTENT` / `TYPO` / `MISSING_MEDIA` / `OTHER` (CHECK) |
| Note | varchar(1000) NULL | mô tả của học sinh |
| Status | varchar(40) | `OPEN` / `RESOLVED` / `REJECTED` (CHECK) |
| CreatedAt / UpdatedAt | timestamptz | |
| ResolvedBy / ResolvedAt | uuid FK → Users NULL / timestamptz NULL | người xử lý |
| ResolutionNote | varchar(1000) NULL | ghi chú gửi học sinh |

Index: `UQ_QuestionReports_Attempt_Question` (AttemptId, ExamQuestionId) UNIQUE — mỗi lượt báo một câu một lần; `IX_QuestionReports_Status_Question` (Status, ExamQuestionId); `IX_QuestionReports_ExamQuestion`; `IX_QuestionReports_ReportedBy`.

## 3d. Chấm công, lương giáo viên, thời khóa biểu (D-57)

| Bảng | Cột chính | Ghi chú |
|---|---|---|
| **TeacherPayRates** | `TeacherId` PK FK → Users, `MainRate` decimal(12,0), `TcRate` decimal(12,0), `BaseSalary` decimal(12,0) mặc định 0 (lương cứng / tháng), `Title` varchar(100)?, `Note` varchar(500)?, `UpdatedBy`?, `UpdatedAt` | Đơn giá riêng; không có dòng = dùng mặc định |
| **PayrollPasswords** | `UserId` PK FK → Users, `PasswordHash` varchar(500), `Stamp` uuid, `AccessFailedCount`, `LockoutEnd`?, `CreatedAt`, `UpdatedAt` | D-67, D-85: mật khẩu cấp 2 của trang lương và trang Kế toán (migration `PayrollSecondPassword`). `Stamp` đổi mỗi lần đặt mật khẩu để hủy phiên mở khóa cũ |
| **TimesheetEntries** | `Id`, `TeacherId` FK → Users, `WorkDate` date, `Sheet` (`THCS` / `THPT` / `TC`, CHECK), `Value` varchar(10) (số ca dạng `1.5`, `X`, `TC`), `UpdatedBy`, `UpdatedAt` | `UQ_TimesheetEntries_Teacher_Date_Sheet` UNIQUE, `IX_TimesheetEntries_WorkDate`. Ô trống = không có dòng |
| **TimesheetMonths** | PK (`TeacherId`, `Year`, `Month`), `SubstituteShifts` decimal(6,2), `Bonus` decimal(14,0), `Note` varchar(500)?, `UpdatedBy`, `UpdatedAt` | Dạy thay + thưởng theo tháng; `CK_TimesheetMonths_Month`; `IX_TimesheetMonths_Period` (`Year`, `Month`) |
| **TimetableSlots** | `Id`, `WeekStart` date (Thứ 2 của tuần, CHECK `ISODOW = 1`), `DayOfWeek` 1–7 (1 = Thứ 2, 7 = CN, CHECK), `ShiftCode` varchar(30), `Level` (`THCS` / `THPT`, CHECK), `IsTc`, `Subject`?, `ClassName`, `Room`?, `TeacherId`? / `Assistant1Id`? / `Assistant2Id`? FK → Users, `CreatedBy` / `CreatedAt`, `UpdatedBy`? / `UpdatedAt`? | `IX_TimetableSlots_Week_Day_Shift` (`WeekStart`, `DayOfWeek`, `ShiftCode`). Trùng phòng / trùng người kiểm ở ứng dụng |

Cấu hình trong `SystemSettings`: `Payroll.DefaultRates` (`{ mainRate, tcRate }`), `Timetable.Shifts` (`[{ code, label, time }]`, rỗng khi chưa tạo), `Timetable.Layout` (`{ days: [1..7], thcsRooms: [], thptRooms: [] }`). Tài khoản có dữ liệu ở một trong 5 bảng này không bị xóa tự động khi khóa quá 90 ngày (D-41).

## 3d2. Học sinh cần chú ý (D-73)

| Bảng | Cột chính | Ghi chú |
|---|---|---|
| `AttentionFlags` | `ClassroomId` + `StudentId` (PK, FK `Classrooms` / `Users`), `FlaggedBy`, `FlaggedAt` | Bỏ đánh dấu = xóa dòng (cờ làm việc, không phải lịch sử; audit `ATTENTION_FLAG_CHANGED`) |

## 3e. Kế toán: học phí và sổ thu – chi (D-72)

| Bảng | Cột chính | Ghi chú |
|---|---|---|
| `TuitionProfiles` | `StudentId` (PK, FK `Users`), `DiscountLevel` (0–3), `Note`, `UpdatedBy`, `UpdatedAt` | Chưa có dòng = mức 1. `CK_TuitionProfiles_Level` |
| `TuitionPayments` | `Id`, `StudentId`, `Year`, `Month` (1–12), `FeeOverride` (decimal 12,0, null = theo mức CK), `IsPaid`, `PaidDate`, `Method`, `Note`, `RecordedBy`, `UpdatedAt` | `UQ_TuitionPayments_Student_Period` (`StudentId`, `Year`, `Month`) UNIQUE; `IX_TuitionPayments_Period` (`Year`, `Month`); `CK_TuitionPayments_Month`. Không có dòng = chưa thu |
| `LedgerEntries` | `Id`, `EntryDate`, `Kind` (`INCOME` / `EXPENSE`), `Content`, `Amount` (decimal 14,0; > 0 kiểm ở ứng dụng, không có CHECK), `CreatedBy`, `CreatedAt` | Chỉ thêm. `IX_LedgerEntries_EntryDate`, `CK_LedgerEntries_Kind` |

Số tiền của mức CK 1–3 lưu ở `SystemSettings` khóa `Accounting.DiscountLevels` (JSON `{ level1, level2, level3 }`).

**Hiện trạng:** job dọn tài khoản khóa quá hạn (D-41) chưa xử lý các bảng ở mục 3d2 và 3e, trong khi FK tới `Users` là `NO ACTION` (`02` mục 10).

## 4. Tổng hợp index

| Index | Mục đích |
|---|---|
| `UX_ExamVersions_OnePublished`, `UX_ExamVersions_OneDraft` | D-04 |
| `UX_ExamQuestions_Source` | Không thêm trùng câu hỏi vào một version |
| `UX_ExamAttempts_OneInProgress` | D-07; chống race khi 2 request start song song |
| `IX_ExamAttempts_InProgress_Expired` | Job tự nộp |
| `IX_ExamAttempts_Exam`, `IX_ExamAttempts_Version` | Danh sách lượt thi cho admin; chấm lại |
| `UQ_RefreshTokens_TokenHash`, `IX_RefreshTokens_User`, `IX_RefreshTokens_Family` | Refresh, thu hồi, phát hiện dùng lại token |
| `IX_ExamResults_Exam`, `IX_ExamResults_User` | Báo cáo, lịch sử học viên |
| `IX_UserGroupMembers_User`, `IX_ExamAssignments_*` | Lọc đề mà học viên được thi |
| `IX_PracticeSectionExams_Section_SortOrder`, `IX_PracticeSectionExams_ExamId` | Đề theo mục Phòng luyện (D-49) |
| `IX_Questions_QuestionSet`, `IX_ExamPoolRules_QuestionSetId` | Lọc câu và quy tắc pool theo ngân hàng nhỏ (D-81) |
| `IX_AttemptAnswerImages_Answer`, `UQ_AttemptAnswerImages_StorageKey` | Ảnh của một câu; tên file không trùng (D-80) |
| `IX_AttemptAnswerGradedImages_Answer`, `UX_AttemptAnswerGradedImages_Answer_Page`, `UQ_AttemptAnswerGradedImages_StorageKey` | Ảnh đã chữa của một câu; mỗi trang một ảnh đang dùng (D-95) |
| `UQ_SubmissionEmails_Attempt_Recipient`, `IX_SubmissionEmails_Queue` | Chặn gửi trùng; hàng đợi email (D-80) |
| `IX_AuditLogs_*` | Tra cứu audit |

**Đã bỏ so với spec gốc** vì trùng với index mà unique constraint tự tạo:
- `IX_QuestionOptions_Question`
- `IX_ExamVersions_Exam`
- `IX_ExamQuestions_Version`
- `IX_AttemptQuestions_Attempt`
- `IX_AttemptAnswers_Question`

Cũng bỏ `IX_ExamAttempts_Status` (độ chọn lọc thấp), thay bằng partial index (`WHERE "Status" = 'IN_PROGRESS'`). EF Core sẽ không tạo thêm index cho FK khi đã có index bắt đầu bằng cột đó.

## 5. Sơ đồ quan hệ

```text
Users ──< UserRoles >── Roles ──< RolePermissions >── Permissions
  │ ──< UserGroupMembers >── UserGroups ──< ExamAssignments
  │ ──< RefreshTokens
  └──< ExamAttempts

QuestionCategories ──< Questions ──< QuestionOptions
                                 └──< QuestionAcceptedAnswers
QuestionSets ──< Questions            (ngân hàng nhỏ, D-81)
     └──< ExamPoolRules

Exams ──< ExamVersions ──< ExamQuestions ──< ExamQuestionOptions
  │            │              │         └──< ExamQuestionAcceptedAnswers
  │            │              └──< AnswerKeyCorrections
  │            └──< ExamPoolRules ──< ExamQuestions (câu ứng viên)
  ├──< ExamAssignments
  └──< ExamUserOverrides

ExamAttempts ──< AttemptQuestions ──> ExamQuestions   (tham chiếu snapshot, D-01)
     │                 └── AttemptAnswers ──< AttemptAnswerOptions
     │                                    ├──< AttemptAnswerImages
     │                                    └──< AttemptAnswerGradedImages ──> Users (người nạp)
     ├──< SubmissionEmails ──> Users (giáo viên nhận)
     ├──< AttemptEvents
     └── ExamResults ──< ExamResultHistory ──> AnswerKeyCorrections
```

## 6. Các ràng buộc bất biến

1. Version đã publish không bị sửa, trừ `IsCorrect`, đáp án chấp nhận, `CorrectAnswerNumber`, `NumericTolerance` và `IsVoided`, qua `IAnswerKeyService` (D-11); `ReviewPolicy` (D-37); tham chiếu về ngân hàng khi câu / chuyên đề gốc bị xóa (D-36); và một lần đổi `EssayGradingMode`, `MaxScore` của đề luyện bằng migration (D-94). Chi tiết ở `04a` mục 4 "Tính bất biến".
2. Một lượt thi thuộc đúng một user và một version.
3. Mỗi câu cố định của version xuất hiện đúng một lần trong mỗi lượt thi; câu ứng viên của pool xuất hiện tối đa một lần, chỉ khi được bốc.
4. Mỗi câu của lượt thi có đúng một `AttemptAnswers`.
5. Lượt thi đã nộp hoặc đã hủy thì không nhận thêm câu trả lời hay ảnh bài làm.
6. Mỗi lượt thi có tối đa một `ExamResults`.
7. Số thứ tự lượt thi là duy nhất theo user và đề, không được dùng lại.
8. Loại câu hỏi quyết định cấu trúc câu trả lời.
9. Không trả đáp án đúng cho học viên trước khi chính sách hiển thị cho phép.

## 7. Quyết định / Giả định

- **D-20:** bỏ `ExamAttempts.TotalScore` và `CorrectCount` để tránh hai nguồn dữ liệu. `ExamResults` bổ sung `ExamVersionId`, `StartedAt`, `SubmittedAt`, `DurationSeconds`, `AnsweredCount`.
- **Bảng `AttemptQuestionOptions` của spec gốc bị bỏ**, thay bằng cột `OptionOrder`. Khi version bật `ShuffleOptions`, cột lưu thứ tự đã xáo của câu chọn một / chọn nhiều; còn lại là NULL.
- **`AttemptEvents` được thêm vào MVP** vì chi phí thấp và rất hữu ích khi xử lý khiếu nại.
- **Chấm lại chỉ giữ lịch sử điểm tổng** (`ExamResultHistory`). Lịch sử điểm từng câu có thể dựng lại từ `AnswerKeyCorrections` khi cần.
- **(D-31) Điểm danh không có RowVersion:** lưu tự động ghi đè theo từng học sinh, lần lưu sau thắng; xung đột chỉ xảy ra khi tạo buổi mới cùng lúc (UNIQUE → 409, client lưu lại).
- **Không đặt FK trên `AuditLogs.UserId`** để log không bị chặn hoặc bị mất khi dữ liệu user thay đổi.
