namespace ELearning.Shared;

/// <summary>Danh mục mã lỗi dùng chung (docs/05-api.md mục 4).</summary>
public static class ErrorCodes
{
    // 400 / 405
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string InvalidValue = "INVALID_VALUE";
    public const string ScoreInvalid = "SCORE_INVALID";
    public const string QuestionSetNotFound = "QUESTION_SET_NOT_FOUND";
    public const string InsufficientPoolCandidates = "INSUFFICIENT_POOL_CANDIDATES";
    public const string InsufficientVariantGroups = "INSUFFICIENT_VARIANT_GROUPS";
    public const string VariantGroupTooLarge = "VARIANT_GROUP_TOO_LARGE";
    public const string MediaFileRequired = "MEDIA_FILE_REQUIRED";
    public const string MediaTooLarge = "MEDIA_TOO_LARGE";
    public const string MediaTypeNotAllowed = "MEDIA_TYPE_NOT_ALLOWED";
    public const string TooManyAnswerImages = "TOO_MANY_ANSWER_IMAGES";
    public const string GradingFileInvalid = "GRADING_FILE_INVALID";
    public const string GradingFileWrongExam = "GRADING_FILE_WRONG_EXAM";
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";

    // 401
    public const string Unauthenticated = "UNAUTHENTICATED";
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string AccountLocked = "ACCOUNT_LOCKED";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string TokenInvalid = "TOKEN_INVALID";

    // 403
    public const string Forbidden = "FORBIDDEN";
    public const string RegistrationDisabled = "REGISTRATION_DISABLED";
    public const string PasswordChangeRequired = "PASSWORD_CHANGE_REQUIRED";
    public const string CsrfCheckFailed = "CSRF_CHECK_FAILED";

    // 404
    public const string NotFound = "NOT_FOUND";
    public const string ExamNotFound = "EXAM_NOT_FOUND";
    public const string AttemptNotFound = "ATTEMPT_NOT_FOUND";
    public const string ClassroomNotFound = "CLASSROOM_NOT_FOUND";
    public const string ClassroomInUse = "CLASSROOM_IN_USE";
    public const string LiveRoomNotFound = "LIVE_ROOM_NOT_FOUND";
    public const string ZoomNotConfigured = "ZOOM_NOT_CONFIGURED";
    public const string QuestionNotFound = "QUESTION_NOT_FOUND";
    public const string SimilarPairNotFound = "SIMILAR_PAIR_NOT_FOUND";
    public const string MediaNotFound = "MEDIA_NOT_FOUND";
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string PracticeSectionNotFound = "PRACTICE_SECTION_NOT_FOUND";
    public const string PracticeSectionExamNotFound = "PRACTICE_SECTION_EXAM_NOT_FOUND";

    // 409
    public const string ConcurrencyConflict = "CONCURRENCY_CONFLICT";
    public const string DuplicateCode = "DUPLICATE_CODE";
    public const string PracticeSectionNameExists = "PRACTICE_SECTION_NAME_EXISTS";
    public const string PracticeSectionLimit = "PRACTICE_SECTION_LIMIT";
    public const string PracticeSectionParentInvalid = "PRACTICE_SECTION_PARENT_INVALID";
    public const string PracticeSectionHasChildren = "PRACTICE_SECTION_HAS_CHILDREN";
    public const string PracticeRoomExamNotAllowed = "PRACTICE_ROOM_EXAM_NOT_ALLOWED";
    public const string AttemptNotInProgress = "ATTEMPT_NOT_IN_PROGRESS";
    public const string VersionImmutable = "VERSION_IMMUTABLE";
    public const string ExamNotDraft = "EXAM_NOT_DRAFT";
    public const string ExamHasAttempts = "EXAM_HAS_ATTEMPTS";
    public const string ExamHasActiveAttempts = "EXAM_HAS_ACTIVE_ATTEMPTS";
    public const string DraftVersionExists = "DRAFT_VERSION_EXISTS";
    public const string RetakePolicyLocked = "RETAKE_POLICY_LOCKED";
    public const string UserNameTaken = "USERNAME_TAKEN";
    public const string EmailTaken = "EMAIL_TAKEN";
    public const string GradeChanged = "GRADE_CHANGED";
    public const string PairAlreadyResolved = "PAIR_ALREADY_RESOLVED";
    public const string VariantGroupMergeRequired = "VARIANT_GROUP_MERGE_REQUIRED";

    // 422
    public const string ExamNotAvailable = "EXAM_NOT_AVAILABLE";
    public const string MaxAttemptsExceeded = "MAX_ATTEMPTS_EXCEEDED";
    public const string AttemptExpired = "ATTEMPT_EXPIRED";
    public const string InvalidOption = "INVALID_OPTION";
    public const string InvalidAnswerShape = "INVALID_ANSWER_SHAPE";
    public const string InvalidNumberFormat = "INVALID_NUMBER_FORMAT";
    public const string PublishValidationFailed = "PUBLISH_VALIDATION_FAILED";
    public const string InvalidStateTransition = "INVALID_STATE_TRANSITION";
    public const string ResultNotAvailable = "RESULT_NOT_AVAILABLE";
    public const string HintLimitReached = "HINT_LIMIT_REACHED";
    public const string EssayNotGraded = "ESSAY_NOT_GRADED";
    public const string NotEssayQuestion = "NOT_ESSAY_QUESTION";
    public const string AnswerEmpty = "ANSWER_EMPTY";
    public const string GradingPackageEmpty = "GRADING_PACKAGE_EMPTY";
    public const string EmailNotEnabled = "EMAIL_NOT_ENABLED";
    public const string EmailNoRecipient = "EMAIL_NO_RECIPIENT";
    public const string EmailResendNotAllowed = "EMAIL_RESEND_NOT_ALLOWED";
    public const string PracticeNotAvailable = "PRACTICE_NOT_AVAILABLE";
    public const string PracticeTopicUnknown = "PRACTICE_TOPIC_UNKNOWN";
    public const string PracticeNoQuestions = "PRACTICE_NO_QUESTIONS";
    public const string InvalidCurrentPassword = "INVALID_CURRENT_PASSWORD";

    // Mật khẩu cấp 2 của trang lương (D-67)
    public const string PayrollLocked = "PAYROLL_LOCKED";
    public const string PayrollPasswordIncorrect = "PAYROLL_PASSWORD_INCORRECT";
    public const string PayrollPasswordLockedOut = "PAYROLL_PASSWORD_LOCKED_OUT";
    public const string PayrollPasswordAlreadySet = "PAYROLL_PASSWORD_ALREADY_SET";
    public const string PayrollPasswordNotSet = "PAYROLL_PASSWORD_NOT_SET";
    public const string CannotModifySelf = "CANNOT_MODIFY_SELF";
    public const string UserAnonymized = "USER_ANONYMIZED";
    public const string SystemRoleImmutable = "SYSTEM_ROLE_IMMUTABLE";
    public const string QuestionCategoryMismatch = "QUESTION_CATEGORY_MISMATCH";
    public const string ExamCategoryMismatch = "EXAM_CATEGORY_MISMATCH";
    public const string ZaloNotConfigured = "ZALO_NOT_CONFIGURED";
    public const string ZaloNoRecipients = "ZALO_NO_RECIPIENTS";
    public const string ZaloAlreadySent = "ZALO_ALREADY_SENT";
    public const string QuestionReportNotAllowed = "QUESTION_REPORT_NOT_ALLOWED";
    public const string QuestionReportClosed = "QUESTION_REPORT_CLOSED";
    public const string QuestionReportNotFound = "QUESTION_REPORT_NOT_FOUND";

    // 429 / 500
    public const string RateLimited = "RATE_LIMITED";
    public const string InternalError = "INTERNAL_ERROR";
}
