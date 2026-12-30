// Kiểu dữ liệu khớp hợp đồng API (docs/05-api.md). Enum dạng UPPER_SNAKE_CASE; thời gian là chuỗi ISO UTC có "Z".

export interface ApiErrorItem {
  field: string | null;
  code: string;
  message: string;
}

export interface ApiEnvelope<T> {
  success: boolean;
  data: T | null;
  message: string | null;
  errors: ApiErrorItem[];
  traceId: string | null;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface PageQuery {
  page?: number;
  pageSize?: number;
  sortBy?: string;
  sortDir?: "asc" | "desc";
}

// ----- Auth / identity -----

/** Kết quả khóa / mở khóa hàng loạt: skipped = tài khoản của chính mình / không tồn tại / đã ẩn danh. */
export interface BulkUserStatusResult {
  changed: number;
  unchanged: number;
  skipped: number;
}

export interface AuthUser {
  id: string;
  userName: string;
  email: string;
  fullName: string;
  roles: string[];
  permissions: string[];
  mustChangePassword: boolean;
}

export interface AuthResponse {
  accessToken: string;
  expiresAt: string;
  user: AuthUser;
}

export interface RegistrationStatus {
  allowSelfRegistration: boolean;
}

export interface RefItem {
  id: string;
  code: string;
  name: string;
}

export interface UserListItem {
  id: string;
  userName: string;
  email: string;
  fullName: string;
  isActive: boolean;
  isLockedOut: boolean;
  roles: string[];
  lastLoginAt: string | null;
  createdAt: string;
  /** Lớp học viên đang học và lớp giáo viên chủ nhiệm. */
  classes?: { id: string; code: string; name: string }[];
}

export interface UserDetail {
  id: string;
  userName: string;
  email: string;
  fullName: string;
  isActive: boolean;
  mustChangePassword: boolean;
  lockoutEnd: string | null;
  lastLoginAt: string | null;
  anonymizedAt: string | null;
  createdAt: string;
  updatedAt: string | null;
  roles: RefItem[];
  groups: RefItem[];
  rowVersion: string;
  /** Liên hệ (D-43): SĐT học sinh, tên và SĐT phụ huynh. */
  studentPhone?: string | null;
  parentName?: string | null;
  parentPhone?: string | null;
}

export interface UserWithPassword {
  user: UserDetail;
  temporaryPassword: string | null;
}

export interface Group {
  id: string;
  code: string;
  name: string;
  description: string | null;
  isActive: boolean;
  memberCount: number;
  createdAt: string;
  rowVersion: string;
}

export interface GroupMember {
  userId: string;
  userName: string;
  fullName: string;
  email: string;
  isActive: boolean;
  addedAt: string;
}

/** Lớp học (D-28): học viên ↔ lớp nhiều-nhiều. Ngày học dạng "yyyy-MM-dd". */
export interface Classroom {
  id: string;
  code: string;
  name: string;
  schoolYear: string | null;
  startDate: string | null;
  endDate: string | null;
  description: string | null;
  isActive: boolean;
  studentCount: number;
  examCount: number;
  createdAt: string;
  rowVersion: string;
  homeroomTeacherId?: string | null;
  homeroomTeacherName?: string | null;
  homeroomTeacherEmail?: string | null;
}

export interface ClassroomStudent {
  userId: string;
  userName: string;
  fullName: string;
  email: string;
  isActive: boolean;
  joinedAt: string;
}

/** Phòng học Zoom của lớp (D-109). `passcode` chỉ có với người quản lý phòng. */
export interface LiveRoom {
  classroomId: string;
  classroomName: string;
  hasRoom: boolean;
  meetingNumber: string | null;
  joinUrl: string | null;
  canManage: boolean;
  /** Máy chủ đã khai báo ứng dụng Zoom: học được ngay trong trang web. */
  embedded: boolean;
  passcode: string | null;
}

export interface LiveRoomJoin {
  signature: string;
  meetingNumber: string;
  passcode: string;
  userName: string;
}

/** Kết nối ứng dụng Zoom (D-110); server không bao giờ trả Client Secret. */
export interface ZoomSetting {
  connected: boolean;
  clientId: string | null;
  fromServer: boolean;
  secretUnreadable: boolean;
  updatedAt: string | null;
}

export interface MyLiveRoom {
  classroomId: string;
  classroomName: string;
}

export interface MyClassroom {
  id: string;
  code: string;
  name: string;
  schoolYear: string | null;
  startDate: string | null;
  endDate: string | null;
  description: string | null;
  studentCount: number;
  examCount: number;
  joinedAt: string;
}

export interface StudentClassExamItem {
  examId: string;
  code: string;
  name: string;
  startAt: string | null;
  endAt: string | null;
  durationMinutes: number;
  questionCount: number;
  maxAttempts: number;
  usedAttempts: number;
  officialScore: number | null;
  percentage: number | null;
  passed: boolean | null;
  lastSubmittedAt: string | null;
  isSubmitted: boolean;
  isInProgress: boolean;
  inProgressAttemptId: string | null;
  statusText: string;
  latestAttemptId?: string | null;
  examVersionId?: string | null;
}

export interface StudentClassProgress {
  userId: string;
  userName: string;
  fullName: string;
  email: string;
  classroomId: string;
  classroomCode: string;
  classroomName: string;
  totalAssignedExams: number;
  completedExams: number;
  inProgressExams: number;
  notStartedExams: number;
  exams: StudentClassExamItem[];
}

export interface Role {
  id: string;
  code: string;
  name: string;
  isSystem: boolean;
  isActive: boolean;
  permissions: string[];
}

export interface Permission {
  id: string;
  code: string;
  name: string;
}

// ----- Ngân hàng câu hỏi -----

/** Chấm câu tự luận của phiên bản đề (D-80): NONE = không tính điểm, MANUAL = giáo viên chấm tay. */
export type EssayGradingMode = "NONE" | "MANUAL";

/** Email bài nộp gửi giáo viên chủ nhiệm (D-80). */
export type SubmissionEmailStatus = "PENDING" | "SENDING" | "SENT" | "FAILED" | "SKIPPED";

/** Ảnh bài làm câu tự luận (D-80); url đã ký, dùng được 1–2 giờ. */
export interface AnswerImage {
  id: string;
  url: string;
  sizeBytes: number;
  order: number;
}

export type QuestionType = "SINGLE_CHOICE" | "MULTIPLE_CHOICE" | "TRUE_FALSE" | "FILL_IN" | "ESSAY";
export type AnswerDataType = "TEXT" | "NUMBER";
/** Mức độ (độ khó) 1–5: Mức 1 nhận biết … Mức 4 vận dụng cao, Mức 5 nâng cao. */
export type QuestionDifficulty =
  | "LEVEL1" | "LEVEL2" | "LEVEL3" | "LEVEL4" | "LEVEL5"
  | "LEVEL6" | "LEVEL7" | "LEVEL8" | "LEVEL9" | "LEVEL10";
export type ContentFormat = "PLAIN" | "MARKDOWN";

export interface Category {
  id: string;
  code: string;
  name: string;
  isActive: boolean;
  /** Câu trực thuộc chính chuyên đề. */
  questionCount: number;
  createdAt: string;
  updatedAt: string | null;
  rowVersion: string;
  /** Chuyên đề cha; null = chuyên đề gốc (2 cấp). */
  parentId: string | null;
  parentName: string | null;
  childCount: number;
  /** Gồm cả câu của các chuyên đề con. */
  totalQuestionCount: number;
}

export interface QuestionListItem {
  id: string;
  code: string;
  contentPreview: string;
  questionType: QuestionType;
  answerDataType: AnswerDataType | null;
  categoryId: string | null;
  categoryName: string | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string | null;
  difficulty: QuestionDifficulty | null;
  tags: string[];
}

export interface QuestionOption {
  id?: string;
  optionCode: string;
  content: string;
  isCorrect: boolean;
  displayOrder?: number;
}

export interface QuestionDetail {
  id: string;
  code: string;
  categoryId: string | null;
  categoryName: string | null;
  content: string;
  contentFormat: ContentFormat;
  questionType: QuestionType;
  answerDataType: AnswerDataType | null;
  correctAnswerNumber: number | null;
  numericTolerance: number | null;
  caseSensitive: boolean;
  ignoreAccent: boolean;
  explanation: string | null;
  theoryBasis: string | null;
  isActive: boolean;
  options: QuestionOption[];
  acceptedAnswers: string[];
  createdAt: string;
  updatedAt: string | null;
  rowVersion: string;
  difficulty: QuestionDifficulty | null;
  tags: string[];
  partialScoring: boolean;
  /** Ảnh trong nội dung: id → URL đã ký, chỉ gồm ảnh của các trường được trả về (D-27). */
  media?: MediaUrlMap;
  /** Nhóm biến thể (D-105); null: không thuộc nhóm nào. */
  variantGroupId?: string | null;
  variantGroupSize?: number | null;
}

export interface QuestionInput {
  categoryId: string | null;
  difficulty: QuestionDifficulty | null;
  tags: string[];
  code?: string | null;
  content: string;
  contentFormat: ContentFormat;
  questionType: QuestionType;
  answerDataType: AnswerDataType | null;
  explanation: string | null;
  theoryBasis: string | null;
  options: { optionCode: string; content: string; isCorrect: boolean }[];
  acceptedAnswers: string[];
  correctAnswerNumber: number | null;
  numericTolerance: number | null;
  caseSensitive: boolean;
  ignoreAccent: boolean;
  rowVersion?: string;
  partialScoring: boolean;
}

/** Hai câu giống nhau tới mức nào (D-104), theo thứ tự nặng trước. SIMILAR chỉ có ở màn "Rà câu trùng". */
export type QuestionPairKind = "ANSWER_CONFLICT" | "EXACT" | "CASE_ONLY" | "SAME_FORM" | "SIMILAR";

/** Kết quả so hình; UNKNOWN: chưa so được (ảnh chưa đính kèm hoặc không tính được mã). */
export type QuestionImageCheck = "NONE" | "SAME" | "DIFFERENT" | "UNKNOWN";

/** Một câu giống với câu đang thêm. Không có nội dung câu trong kho: người thêm câu chưa chắc có quyền xem kho. */
export interface QuestionMatch {
  /** FILE: giống câu khác trong cùng file nhập, khi đó questionId / code / isActive là null. */
  source: "BANK" | "FILE";
  questionId: string | null;
  code: string | null;
  isActive: boolean | null;
  /** Số thứ tự câu (Markdown) hoặc số dòng (Excel); chỉ có khi source = FILE. */
  fileIndex: number | null;
  kind: QuestionPairKind;
  imageCheck: QuestionImageCheck;
}

export interface DuplicateCheckResult {
  /** false: kho chưa chuẩn bị xong dữ liệu so trùng, kết quả có thể chưa đủ. */
  ready: boolean;
  total: number;
  /** Tối đa 5 câu. */
  matches: QuestionMatch[];
}

/** Phần so trùng của kết quả nhập file; server chỉ điền khi dryRun = true. */
export interface ImportDuplicateSummary {
  duplicateCheckReady?: boolean | null;
  /** Số câu có ít nhất một cảnh báo EXACT, ANSWER_CONFLICT hoặc CASE_ONLY. */
  duplicateCount?: number | null;
}

/** Cảnh báo trùng của một câu / dòng trong file nhập: chỉ để báo, không phải lỗi (không nằm trong issues). */
export interface ImportDuplicates {
  duplicates?: QuestionMatch[] | null;
  duplicateTotal?: number | null;
}

// ----- Rà câu trùng và nhóm biến thể (D-105) -----

/** OPEN: chưa xử lý; NOT_DUPLICATE: đã đánh dấu không trùng; SAME_GROUP: hai câu cùng nhóm biến thể. */
export type SimilarPairStatus = "OPEN" | "NOT_DUPLICATE" | "SAME_GROUP";

export interface SimilarPairQuestion {
  id: string;
  code: string;
  contentPreview: string;
  questionType: QuestionType;
  categoryName: string | null;
  isActive: boolean;
}

export interface SimilarPair {
  id: string;
  kind: QuestionPairKind;
  /** Phần trăm nguyên; loại SIMILAR tối đa 99. */
  similarity: number;
  imageCheck: QuestionImageCheck;
  left: SimilarPairQuestion;
  right: SimilarPairQuestion;
}

export interface SimilarPairSide {
  question: QuestionDetail;
  createdByName: string | null;
  usage: {
    /** Có thể ít hơn draftExamCount. */
    draftExams: { id: string; name: string }[];
    draftExamCount: number;
    publishedExamCount: number;
  };
}

export interface SimilarPairDetail {
  id: string;
  kind: QuestionPairKind;
  similarity: number;
  imageCheck: QuestionImageCheck;
  left: SimilarPairSide;
  right: SimilarPairSide;
}

/** Tiến độ tính dữ liệu so trùng của cả kho. */
export interface SimilarPairProgress {
  totalQuestions: number;
  processedQuestions: number;
  openPairs: number;
}

export interface PairRowVersions {
  leftRowVersion: string;
  rightRowVersion: string;
}

/** Nhóm biến thể: các câu chỉ khác số liệu. Đề bốc ngẫu nhiên lấy tối đa một câu mỗi nhóm (D-106). */
export interface VariantGroup {
  /** null: câu không còn thuộc nhóm nào, danh sách rỗng. */
  groupId: string | null;
  size: number;
  questions: SimilarPairQuestion[];
}

/** Ngân hàng nhỏ (D-81): các câu của một file .md đã đẩy lên. */
export interface QuestionSetItem {
  id: string;
  name: string;
  sourceFileName: string | null;
  /** Số câu đang bật. */
  questionCount: number;
  createdAt: string;
  createdByName: string;
}

// ----- Đề thi -----

export type ExamStatus = "DRAFT" | "PUBLISHED" | "CLOSED";
export type ExamVersionStatus = "DRAFT" | "PUBLISHED" | "ARCHIVED";
export type AccessMode = "PUBLIC" | "ASSIGNED";
export type RetakeScoringPolicy = "HIGHEST" | "LATEST";
export type ScoreVisibility = "IMMEDIATE" | "AFTER_EXAM_END" | "HIDDEN";
export type ReviewPolicy = "NEVER" | "AFTER_SUBMIT" | "AFTER_EXAM_END" | "AFTER_LAST_ATTEMPT";

/** Loại đề (D-33): GRADED = đề tính điểm; PRACTICE = đề luyện, làm lại không giới hạn, không tính giờ. */
export type ExamKind = "GRADED" | "PRACTICE";

export interface ExamListItem {
  kind?: ExamKind;
  id: string;
  /** Địa chỉ theo tên của trang đề phía học viên (D-91); null: đề nháp hoặc đề luyện cá nhân. */
  slug?: string | null;
  code: string;
  name: string;
  status: ExamStatus;
  startAt: string | null;
  endAt: string | null;
  maxAttempts: number;
  accessMode: AccessMode;
  publishedVersionNumber: number | null;
  hasDraftVersion: boolean;
  attemptCount: number;
  createdAt: string;
  updatedAt: string | null;
  /** Chuyên đề của đề (D-30). */
  categoryId?: string | null;
  categoryName?: string | null;
}

export interface VersionSummary {
  id: string;
  versionNumber: number;
  status: ExamVersionStatus;
  questionCount: number;
  maxScore: number;
  publishedAt: string | null;
  archivedAt: string | null;
  createdAt: string;
  reviewPolicy?: ReviewPolicy | null;
  essayGradingMode?: EssayGradingMode;
}

export interface ExamDetail {
  kind?: ExamKind;
  id: string;
  slug?: string | null;
  code: string;
  name: string;
  description: string | null;
  instructions: string | null;
  status: ExamStatus;
  startAt: string | null;
  endAt: string | null;
  maxAttempts: number;
  accessMode: AccessMode;
  retakeScoringPolicy: RetakeScoringPolicy;
  publishedVersionId: string | null;
  draftVersionId: string | null;
  assignmentCount: number;
  hasAttempts: boolean;
  versions: VersionSummary[];
  createdAt: string;
  updatedAt: string | null;
  closedAt: string | null;
  rowVersion: string;
  publishedReviewPolicy?: ReviewPolicy | null;
  /** Chuyên đề của đề (D-30): có thì mọi câu trong đề thuộc chuyên đề này. */
  categoryId?: string | null;
  categoryName?: string | null;
}

export interface VersionOption {
  optionCode: string;
  content: string;
  isCorrect: boolean;
  displayOrder: number;
}

export interface VersionQuestion {
  id: string;
  order: number;
  sourceQuestionId: string | null;
  sourceCode: string | null;
  sourceChanged: boolean;
  content: string;
  contentFormat: ContentFormat;
  questionType: QuestionType;
  answerDataType: AnswerDataType | null;
  /** 0 = chưa có điểm (D-82). */
  score: number;
  isVoided: boolean;
  options: VersionOption[];
  acceptedAnswers: string[];
  correctAnswerNumber: number | null;
  numericTolerance: number | null;
  caseSensitive: boolean;
  ignoreAccent: boolean;
  explanation: string | null;
  theoryBasis: string | null;
  /** Khác null: câu ứng viên của quy tắc pool ngẫu nhiên. */
  poolRuleId: string | null;
  /** Nhóm biến thể chụp lúc thêm câu, làm mới quy tắc hoặc đồng bộ (D-106). */
  variantGroupId?: string | null;
}

/** Quy tắc pool ngẫu nhiên: mỗi lượt thi bốc drawCount câu trong candidateCount câu ứng viên. */
export interface PoolRule {
  id: string;
  order: number;
  categoryIds: string[];
  categoryNames: string[];
  difficulties: QuestionDifficulty[];
  /** Câu mang một trong các tag; rỗng = không lọc theo tag. */
  tags: string[];
  questionType: QuestionType | null;
  drawCount: number;
  scorePerQuestion: number;
  candidateCount: number;
  /** Số câu khác nhóm biến thể còn dùng được, đã trừ nhóm của câu cố định (D-106). */
  distinctCandidateCount?: number;
  /** Nhóm trong ngân hàng đã khác bản chụp của đề: cần bấm "Làm mới". */
  variantGroupsChanged?: boolean;
  /** Chỉ lấy câu của ngân hàng nhỏ này (D-81); null = không lọc. */
  questionSetId: string | null;
  questionSetName: string | null;
}

export interface PoolRuleInput {
  /** Rỗng = mọi chuyên đề / mọi mức / mọi tag. */
  categoryIds: string[];
  difficulties: QuestionDifficulty[];
  tags: string[];
  questionType: QuestionType | null;
  drawCount: number;
  scorePerQuestion: number;
  questionSetId?: string | null;
}

/** Lưu điểm nhiều câu / quy tắc pool một lần (D-82): tất cả hoặc không. */
export interface VersionScoresInput {
  questions: { examQuestionId: string; score: number }[];
  poolRules: { poolRuleId: string; scorePerQuestion: number }[];
}

export type MatrixDrawMode = "STATIC" | "POOL";

export interface MatrixStatsQuery {
  categoryId?: string | null;
  tag?: string | null;
  questionType?: QuestionType | null;
}

export interface CategoryMatrixStats {
  categoryId: string | null;
  totalCandidates: number;
  level1Candidates: number;
  level2Candidates: number;
  level3Candidates: number;
  level4Candidates: number;
  level5Candidates?: number;
  level6Candidates?: number;
  level7Candidates?: number;
  level8Candidates?: number;
  level9Candidates?: number;
  level10Candidates?: number;
  unspecifiedCandidates: number;
}

export interface MatrixStats {
  totalCandidates: number;
  level1Candidates: number;
  level2Candidates: number;
  level3Candidates: number;
  level4Candidates: number;
  level5Candidates?: number;
  level6Candidates?: number;
  level7Candidates?: number;
  level8Candidates?: number;
  level9Candidates?: number;
  level10Candidates?: number;
  unspecifiedCandidates: number;
  byCategory?: CategoryMatrixStats[];
}

export interface MatrixTopicItem {
  categoryId: string | null;
  level1Count: number;
  level2Count: number;
  level3Count: number;
  level4Count: number;
  level5Count: number;
  level6Count?: number;
  level7Count?: number;
  level8Count?: number;
  level9Count?: number;
  level10Count?: number;
  scorePerQuestion?: number | null;
}

export interface MatrixDrawInput {
  categoryId?: string | null;
  tag?: string | null;
  questionType?: QuestionType | null;
  level1Count?: number;
  level2Count?: number;
  level3Count?: number;
  level4Count?: number;
  level5Count?: number;
  level6Count?: number;
  level7Count?: number;
  level8Count?: number;
  level9Count?: number;
  level10Count?: number;
  scorePerQuestion?: number | null;
  mode: MatrixDrawMode;
  topics?: MatrixTopicItem[];
}

export interface VersionDetail {
  id: string;
  examId: string;
  versionNumber: number;
  status: ExamVersionStatus;
  durationMinutes: number;
  passPercentage: number | null;
  scoreVisibility: ScoreVisibility;
  reviewPolicy: ReviewPolicy;
  shuffleQuestions: boolean;
  shuffleOptions: boolean;
  hintsEnabled: boolean;
  /** null = hiện hết gợi ý khi xem lại bài. */
  maxHints: number | null;
  questionCount: number;
  maxScore: number;
  publishedAt: string | null;
  archivedAt: string | null;
  questions: VersionQuestion[];
  rowVersion: string;
  essayGradingMode?: EssayGradingMode;
  poolRules: PoolRule[];
  /** Số câu cố định chưa có điểm: còn thì không publish được (D-82). */
  missingScoreCount: number;
  /** Số câu khác nhóm biến thể còn thiếu khi xếp mọi quy tắc pool cùng lúc (D-106). */
  poolVariantShortage?: number;
  /** Ảnh trong nội dung: id → URL đã ký, chỉ gồm ảnh của các trường được trả về (D-27). */
  media?: MediaUrlMap;
}

export interface PublishIssue {
  code: string;
  message: string;
  field: string | null;
}

export interface PublishValidation {
  isValid: boolean;
  issues: PublishIssue[];
}

export interface PlayerOption {
  code: string;
  content: string;
}

export interface PlayerQuestion {
  id: string;
  order: number;
  content: string;
  contentFormat: ContentFormat;
  type: QuestionType;
  answerDataType: AnswerDataType | null;
  score: number;
  options: PlayerOption[];
  expectedLength?: number | null;
}

export interface ExamPreview {
  examId: string;
  versionId: string;
  examName: string;
  instructions: string | null;
  durationMinutes: number;
  questionCount: number;
  maxScore: number;
  questions: PlayerQuestion[];
  /** Ảnh trong nội dung: id → URL đã ký, chỉ gồm ảnh của các trường được trả về (D-27). */
  media?: MediaUrlMap;
}

export interface Assignments {
  accessMode: AccessMode;
  groups: { id: string; code: string; name: string; memberCount: number }[];
  users: AssignedUser[];
  classrooms: AssignedClassroom[];
  /**
   * Giờ đóng cuối của đề (D-78): "Xem sau khi đóng đề" chỉ mở sau giờ này và khi `inProgressCount` = 0.
   * null = còn dòng không có giờ đóng nên đáp án chưa mở được.
   */
  lastCloseAt: string | null;
  /** Số lượt đang làm ở mọi phiên bản của đề. */
  inProgressCount: number;
}

/** Cài đặt riêng của một dòng gán (D-78); `closeAt`, `reviewPolicy` null = theo đề. */
export interface AssignedClassroom {
  id: string;
  code: string;
  name: string;
  schoolYear: string | null;
  studentCount: number;
  closeAt: string | null;
  reviewPolicy: ReviewPolicy | null;
  /** Của dòng gán, không phải của lớp; gửi lại khi PATCH. */
  rowVersion: string;
}

export interface AssignedUser {
  id: string;
  userName: string;
  fullName: string;
  /** Mã các lớp đang hoạt động của học viên. */
  classCodes: string[];
  /** null = theo lớp được gán của học viên, không có thì theo đề. */
  closeAt: string | null;
  reviewPolicy: ReviewPolicy | null;
  note: string | null;
  rowVersion: string;
}

/** Body PATCH một dòng gán: gửi đủ mọi trường, null = xóa cài đặt riêng. */
export interface AssignedClassroomInput {
  closeAt: string | null;
  reviewPolicy: ReviewPolicy | null;
  rowVersion: string;
}

export interface AssignedUserInput extends AssignedClassroomInput {
  /** Tối đa 500 ký tự. */
  note: string | null;
}

/** Sửa chữ của một câu trong đề đang phát hành (D-79). Phương án không gửi thì giữ nguyên chữ cũ. */
export interface QuestionContentRevision {
  examQuestionId: string;
  content: string;
  options: { optionCode: string; content: string }[];
}

// ----- Học viên -----

export type ExamAvailability = "NOT_STARTED" | "AVAILABLE" | "IN_PROGRESS" | "NO_ATTEMPTS_LEFT" | "ENDED" | "CLOSED";
export type AttemptStatus = "IN_PROGRESS" | "SUBMITTED" | "AUTO_SUBMITTED" | "CANCELLED";
export type SubmitReason = "STUDENT" | "TIME_EXPIRED" | "FORCED_BY_ADMIN";
export type AttemptEventType =
  | "VISIBILITY_HIDDEN"
  | "VISIBILITY_VISIBLE"
  | "WINDOW_BLUR"
  | "WINDOW_FOCUS"
  | "FULLSCREEN_EXIT"
  | "OFFLINE"
  | "ONLINE"
  | "MULTI_TAB_DETECTED"
  | "PAGE_RELOAD"
  | "PASTE";

/** Điểm gộp theo chuyên đề của đề (categoryId null = đề chưa gắn chuyên đề). */
export interface StudentCategoryScore {
  categoryId: string | null;
  categoryName: string | null;
  parentName: string | null;
  examCount: number;
  averagePercentage: number;
  bestPercentage: number;
}

/** Một mục của Phòng luyện nhìn từ học viên (D-49); examCount chỉ đếm đề học viên thấy được. */
export interface StudentPracticeSection {
  id: string;
  name: string;
  description: string | null;
  examCount: number;
  /** Mục con của mục gốc này (D-52); null = mục gốc. */
  parentId: string | null;
  /** Số đề trong mục học viên đã nộp ít nhất một lượt (thanh tiến độ, D-75). */
  doneCount?: number;
}

/** Một mục của Phòng luyện ở trang quản lý. */
export interface PracticeSection extends StudentPracticeSection {
  isActive: boolean;
  sortOrder: number;
  rowVersion: string;
}

/** Đề trong trang quản lý Phòng luyện (đề trong mục, hoặc đề để chọn thêm). */
export interface PracticeRoomExam {
  examId: string;
  slug?: string | null;
  code: string;
  name: string;
  kind: ExamKind;
  status: ExamStatus;
  accessMode: AccessMode;
  assignmentCount: number;
  categoryName: string | null;
  startAt: string | null;
  endAt: string | null;
  added: boolean;
  position: number | null;
  otherSections: string[];
}

export interface PracticeSectionChange {
  changed: number;
  examCount: number;
}

export interface StudentExamItem {
  kind?: ExamKind;
  examId: string;
  code: string;
  name: string;
  startAt: string | null;
  endAt: string | null;
  durationMinutes: number;
  questionCount: number;
  maxAttempts: number;
  usedAttempts: number;
  remainingAttempts: number;
  inProgressAttemptId: string | null;
  officialScore: number | null;
  availability: ExamAvailability;
  latestAttemptId?: string | null;
  examVersionId?: string | null;
  /** Tên chuyên đề của đề; null = đề không gắn chuyên đề. */
  categoryName?: string | null;
  /** Thang điểm của kết quả chính thức; null khi chưa có điểm hoặc chưa được xem điểm (D-09). */
  officialMaxScore?: number | null;
  /** Người giao / ngày giao của dòng gán áp dụng cho học viên (D-76); null = đề công khai không gán cho mình. */
  assignedByName?: string | null;
  assignedAt?: string | null;
}

export interface StudentAttemptSummary {
  attemptId: string;
  attemptNumber: number;
  status: AttemptStatus;
  startedAt: string;
  expiredAt: string;
  submittedAt: string | null;
  scoreVisible: boolean;
  totalScore: number | null;
  maxScore: number | null;
  percentage: number | null;
  passed: boolean | null;
  pendingManualGrading: boolean;
}

export interface StudentExamDetail extends Omit<StudentExamItem, never> {
  /** Địa chỉ theo tên (D-91); null: chỉ mở được bằng mã. */
  slug?: string | null;
  description: string | null;
  instructions: string | null;
  maxScore: number;
  passPercentage: number | null;
  attempts: StudentAttemptSummary[];
}

export interface AnswerState {
  selectedOptions: string[];
  answerText: string | null;
  isMarkedForReview: boolean;
  clientSeq: number;
}

export interface AttemptQuestion extends PlayerQuestion {
  answer: AnswerState;
  /** Chỉ có khi đã mở gợi ý của câu này (đề luyện, D-63). */
  theoryBasis?: string | null;
  /** Câu có gợi ý nhưng chưa mở. */
  hintAvailable?: boolean;
  /** Số giây đã đo được (để tiếp tục cộng dồn khi tải lại trang); null = chưa ghi nhận. */
  timeSpentSeconds?: number | null;
  /** Ảnh bài làm đã tải lên của câu tự luận (D-80). */
  images?: AnswerImage[] | null;
}

export interface Attempt {
  kind?: ExamKind;
  attemptId: string;
  examId: string;
  examName: string;
  attemptNumber: number;
  status: AttemptStatus;
  resumed: boolean;
  startedAt: string;
  expiredAt: string;
  serverTime: string;
  questions: AttemptQuestion[];
  /** Ảnh trong nội dung: id → URL đã ký, chỉ gồm ảnh của các trường được trả về (D-27). */
  media?: MediaUrlMap;
  /** Số câu được mở gợi ý trong lượt thi; null = không giới hạn. */
  hintLimit?: number | null;
  hintsUsed?: number;
}

export interface SaveAnswerItem {
  questionId: string;
  clientSeq: number;
  selectedOptions: string[] | null;
  answerText: string | null;
  isMarkedForReview: boolean;
}

export interface SaveAnswersResponse {
  serverTime: string;
  expiredAt: string;
  answers: { questionId: string; applied: boolean; clientSeq: number }[];
}

export interface ReviewQuestion {
  id: string;
  order: number;
  content: string;
  contentFormat: ContentFormat;
  type: QuestionType;
  answerDataType: AnswerDataType | null;
  maxScore: number;
  options: PlayerOption[];
  selectedOptions: string[];
  answerText: string | null;
  correctOptions: string[];
  acceptedAnswers: string[];
  correctAnswerNumber: number | null;
  isCorrect: boolean;
  score: number;
  isVoided: boolean;
  explanation: string | null;
  theoryBasis: string | null;
  /** Nhận xét của người chấm (câu tự luận). */
  manualComment: string | null;
  /** Thời gian câu này hiện trên màn hình khi làm bài (giây); null = chưa ghi nhận. */
  timeSpentSeconds?: number | null;
  /** Ngưỡng "làm lâu" theo loại câu và mức độ (giây); null = không nhắc. */
  slowThresholdSeconds?: number | null;
  images?: AnswerImage[] | null;
  /** Ảnh giáo viên đã chữa (D-95), `order` là số trang; học viên chỉ nhận cùng lúc với nhận xét. */
  gradedImages?: AnswerImage[] | null;
}

/** Đề luyện cá nhân tạo từ một câu làm sai (D-64). */
export interface PersonalPractice {
  examId: string;
  name: string;
  questionCount: number;
  reused: boolean;
}

export interface OpenedHint {
  theoryBasis: string;
  hintsUsed: number;
  hintLimit: number | null;
  media?: MediaUrlMap;
}

export interface StudentResult {
  attemptId: string;
  examId: string;
  examName: string;
  attemptNumber: number;
  status: AttemptStatus;
  submitReason: SubmitReason | null;
  startedAt: string;
  submittedAt: string | null;
  durationSeconds: number | null;
  scoreVisible: boolean;
  totalScore: number | null;
  maxScore: number | null;
  percentage: number | null;
  correctCount: number | null;
  totalQuestion: number;
  passed: boolean | null;
  reviewAvailable: boolean;
  reviewAvailableAt: string | null;
  questions: ReviewQuestion[] | null;
  /** Còn câu tự luận chờ chấm tay: điểm chưa công bố. */
  pendingManualGrading: boolean;
  /** Ảnh trong nội dung: id → URL đã ký, chỉ gồm ảnh của các trường được trả về (D-27). */
  media?: MediaUrlMap;
  /** Điểm phần tự động chấm (trừ câu tự luận), có cả khi còn chờ chấm tay; null = chưa được xem điểm. */
  autoScore?: number | null;
  autoMaxScore?: number | null;
}

export interface StudentHistoryItem {
  attemptId: string;
  examId: string;
  examCode: string;
  examName: string;
  attemptNumber: number;
  status: AttemptStatus;
  startedAt: string;
  submittedAt: string | null;
  scoreVisible: boolean;
  totalScore: number | null;
  maxScore: number | null;
  percentage: number | null;
  passed: boolean | null;
  pendingManualGrading: boolean;
  /** Thời gian làm bài (giây), có khi đã nộp và chấm. */
  durationSeconds?: number | null;
  /** Số câu đúng / tổng số câu: chỉ có khi được xem điểm. */
  correctCount?: number | null;
  totalQuestion?: number | null;
}

/** Thẻ Điểm tháng ở trang Thông tin của học viên (D-75). */
export interface StudentMonthSummary {
  classroomId: string;
  classroomCode: string;
  classroomName: string;
  year: number;
  month: number;
  monthScore: number | null;
  finalScore: number | null;
  assessmentAverage: number | null;
  homeworkAverage: number | null;
  rank: number | null;
  studentCount: number;
  top: { rank: number; fullName: string; monthScore: number }[];
}

export interface LeaderboardEntry {
  rank: number;
  studentId: string;
  fullName: string;
  examCount: number;
  averageScore: number | null;
}

/** Bảng xếp hạng tháng của Phòng luyện trong các bạn cùng lớp (D-75). */
export interface StudentLeaderboard {
  year: number;
  month: number;
  top: LeaderboardEntry[];
  me: LeaderboardEntry | null;
  studentCount: number;
}

// ----- Admin -----

export interface AdminAttemptRow {
  attemptId: string;
  userId: string;
  userName: string;
  fullName: string;
  attemptNumber: number;
  versionNumber: number;
  status: AttemptStatus;
  submitReason: SubmitReason | null;
  startedAt: string;
  expiredAt: string;
  submittedAt: string | null;
  timeExtensionMinutes: number;
  totalScore: number | null;
  maxScore: number | null;
  percentage: number | null;
  passed: boolean | null;
  eventCount: number;
  pendingManualCount?: number;
  /** null = không có email (chưa bật gửi, đề luyện, lượt chưa nộp). */
  emailStatus?: SubmissionEmailStatus | null;
  emailErrorCode?: string | null;
}

export interface AdminOptionDto {
  optionCode: string;
  content: string;
  isCorrect: boolean;
}

export interface AdminAnswer {
  attemptQuestionId: string;
  order: number;
  content: string;
  type: QuestionType;
  answerDataType: AnswerDataType | null;
  maxScore: number;
  selectedOptions: string[];
  answerText: string | null;
  isAnswered: boolean;
  isMarkedForReview: boolean;
  answeredAt: string | null;
  saveCount: number;
  correctOptions: string[];
  acceptedAnswers: string[];
  correctAnswerNumber: number | null;
  isCorrect: boolean | null;
  score: number | null;
  isVoided: boolean;
  options?: AdminOptionDto[];
  explanation?: string | null;
  theoryBasis?: string | null;
  /** Thời gian câu này hiện trên màn hình khi làm bài (giây); null = chưa ghi nhận. */
  timeSpentSeconds?: number | null;
  /** Ngưỡng "làm lâu" theo loại câu và mức độ (giây); null = không nhắc. */
  slowThresholdSeconds?: number | null;
  /** Thứ tự gốc của câu trong phiên bản đề (`order` là thứ tự trong lượt thi, có thể đã xáo). */
  questionOrder: number;
  images?: AnswerImage[] | null;
  /** Ảnh giáo viên đã chữa (D-95), `order` là số trang; học viên chỉ nhận cùng lúc với nhận xét. */
  gradedImages?: AnswerImage[] | null;
  manualScore?: number | null;
  manualComment?: string | null;
}

export type ResultCellState = "CORRECT" | "WRONG" | "BLANK" | "ESSAY";

export interface ResultMatrixQuestion {
  examQuestionId: string;
  /** Thứ tự gốc của câu trong phiên bản. */
  order: number;
  type: QuestionType;
  isVoided: boolean;
  contentPreview: string;
  /** Số lượt chính thức có câu này (đề rút ngẫu nhiên có thể ít hơn tổng số lượt). */
  attemptCount: number;
  /** Số lượt làm đúng; null với câu đã hủy và câu tự luận của đề không chấm tay. */
  correctCount: number | null;
  averageTimeSeconds: number | null;
}

export interface ResultMatrixRow {
  attemptId: string;
  userId: string;
  userName: string;
  fullName: string;
  attemptNumber: number;
  submittedAt: string;
  durationSeconds: number;
  totalScore: number;
  maxScore: number;
  /** Cùng thứ tự với `questions`; null = lượt này không có câu đó. */
  cells: ({ state: ResultCellState; timeSpentSeconds: number | null; score?: number | null } | null)[];
}

/** Bảng học sinh × câu (D-76): lượt chính thức của một phiên bản; tổng theo câu tính trên mọi lượt, không chỉ trang đang xem. */
export interface ResultMatrix {
  versionId: string;
  versionNumber: number;
  versions: { versionId: string; versionNumber: number; resultCount: number }[];
  questions: ResultMatrixQuestion[];
  rows: Paged<ResultMatrixRow>;
}

export interface AdminAttemptDetail {
  attemptId: string;
  examId: string;
  examCode: string;
  examName: string;
  examVersionId: string;
  versionNumber: number;
  userId: string;
  userName: string;
  fullName: string;
  attemptNumber: number;
  status: AttemptStatus;
  submitReason: SubmitReason | null;
  startedAt: string;
  expiredAt: string;
  submittedAt: string | null;
  timeExtensionMinutes: number;
  cancelledAt: string | null;
  cancelReason: string | null;
  startedIp: string | null;
  startedUserAgent: string | null;
  submittedIp: string | null;
  totalScore: number | null;
  maxScore: number | null;
  percentage: number | null;
  correctCount: number | null;
  passed: boolean | null;
  gradingRevision: number | null;
  answers: AdminAnswer[];
  events: { type: AttemptEventType; clientTime: string | null; serverTime: string; ipAddress: string | null; detail: string | null }[];
  /** Ảnh trong nội dung: id → URL đã ký, chỉ gồm ảnh của các trường được trả về (D-27). */
  media?: MediaUrlMap;
}

export interface AdminResultRow {
  attemptId: string;
  userId: string;
  userName: string;
  fullName: string;
  email: string;
  attemptNumber: number;
  status: AttemptStatus;
  startedAt: string;
  submittedAt: string;
  durationSeconds: number;
  totalScore: number;
  maxScore: number;
  percentage: number;
  correctCount: number;
  totalQuestion: number;
  passed: boolean | null;
  isOfficial: boolean;
  /** Số câu tự luận chờ chấm tay; điểm đang là tạm tính khi khác 0. */
  pendingManualCount: number;
}

export interface RegradeSummary {
  correctionId: string;
  affectedAttempts: number;
  changedResults: number;
}

export interface Dashboard {
  totalUsers: number;
  totalStudents: number;
  totalExams: number;
  openExams: number;
  attemptsToday: number;
  inProgressAttempts: number;
  averagePercentage30Days: number | null;
  passRate30Days: number | null;
  upcomingExams: { examId: string; code: string; name: string; startAt: string | null; endAt: string | null; inProgressAttempts: number }[];
}

export interface QuestionStat {
  examQuestionId: string;
  order: number;
  contentPreview: string;
  type: QuestionType;
  attemptCount: number;
  answeredCount: number;
  correctCount: number;
  wrongCount: number;
  blankCount: number;
  correctRate: number | null;
  averageScore: number | null;
  maxScore: number;
  isVoided: boolean;
  optionDistribution: { optionCode: string; selectedCount: number }[];
}

export interface AuditLog {
  id: number;
  createdAt: string;
  userId: string | null;
  userName: string | null;
  action: string;
  entityName: string | null;
  entityId: string | null;
  oldValue: string | null;
  newValue: string | null;
  reason: string | null;
  ipAddress: string | null;
  traceId: string | null;
}

/** Số lượt cấp thêm cho một học viên ở một đề (ExamUserOverrides). */
export interface UserOverride {
  userId: string;
  userName: string;
  fullName: string;
  extraAttempts: number;
  note: string | null;
  updatedAt: string;
}

export type AnswerKeyCorrectionType = "ANSWER_KEY" | "VOID";

/** Lịch sử sửa đáp án / hủy câu (D-11). */
export interface AnswerKeyCorrection {
  id: string;
  examQuestionId: string;
  versionNumber: number;
  questionOrder: number;
  correctionType: AnswerKeyCorrectionType;
  oldKeyJson: string;
  newKeyJson: string;
  reason: string;
  affectedAttemptCount: number;
  correctedBy: string;
  correctedByName: string;
  correctedAt: string;
}

export interface QuestionImportIssue {
  field: string | null;
  code: string;
  message: string;
}

export interface QuestionImportRow extends ImportDuplicates {
  rowNumber: number;
  code: string | null;
  questionType: QuestionType | null;
  contentPreview: string;
  issues: QuestionImportIssue[];
}

export interface UserImportRow {
  rowNumber: number;
  userName: string | null;
  fullName: string | null;
  roles: string[];
  classes: string[];
  /** Chỉ có sau khi import thật, với dòng để trống mật khẩu (hiện một lần). */
  temporaryPassword: string | null;
  issues: QuestionImportIssue[];
}

export interface VideoImportRow {
  rowNumber: number;
  title: string | null;
  videoUrl: string | null;
  categoryName: string | null;
  classes: string[];
  practiceExamNames: string[];
  issues: QuestionImportIssue[];
}

/** Kết quả thêm video từ Excel (D-44); imported = false thì không video nào được thêm. */
export interface VideoImportResult {
  dryRun: boolean;
  imported: boolean;
  totalRows: number;
  validRows: number;
  importedCount: number;
  rows: VideoImportRow[];
}

/** Kết quả import tài khoản từ Excel; imported = false thì không tài khoản nào được tạo. */
export interface UserImportResult {
  dryRun: boolean;
  imported: boolean;
  totalRows: number;
  validRows: number;
  importedCount: number;
  rows: UserImportRow[];
}

/** Kết quả import câu hỏi từ Excel; imported = false thì không câu nào được tạo. */
export interface QuestionImportResult extends ImportDuplicateSummary {
  dryRun: boolean;
  imported: boolean;
  totalRows: number;
  validRows: number;
  importedCount: number;
  rows: QuestionImportRow[];
}

/** Một câu tự luận cần / đã chấm tay. */
export interface ManualGradingItem {
  attemptId: string;
  attemptQuestionId: string;
  userId: string;
  userName: string;
  fullName: string;
  attemptNumber: number;
  submittedAt: string | null;
  questionOrder: number;
  examQuestionId: string;
  content: string;
  contentFormat: ContentFormat;
  explanation: string | null;
  theoryBasis: string | null;
  maxScore: number;
  answerText: string | null;
  manualScore: number | null;
  manualComment: string | null;
  manualGradedAt: string | null;
  /** Ảnh trong nội dung: id → URL đã ký, chỉ gồm ảnh của các trường được trả về (D-27). */
  media?: MediaUrlMap;
  images?: AnswerImage[] | null;
  /** Ảnh giáo viên đã chữa (D-95), `order` là số trang; học viên chỉ nhận cùng lúc với nhận xét. */
  gradedImages?: AnswerImage[] | null;
}

/** Lọc bài chấm tay theo trạng thái. */
export type GradingStatus = "PENDING" | "GRADED" | "ALL";

/** Trang Chấm tự luận (D-90). Một "bài" = một học sinh ở một đề, dù nộp mấy lượt. */
export interface EssayGradingExam {
  examId: string;
  code: string;
  name: string;
  endAt: string | null;
  submissionCount: number;
  essayQuestionCount: number;
  gradedCount: number;
}

export interface EssayGradingOverview {
  examCount: number;
  submissionCount: number;
  pendingCount: number;
  gradedCount: number;
  /** Luôn true từ D-92 (mọi người có quyền chấm thấy mọi lớp); giữ cho bản giao diện cũ còn mở trên trình duyệt. */
  seesAllClasses: boolean;
  exams: Paged<EssayGradingExam>;
}

export interface EssayGradingStudent {
  userId: string;
  userName: string;
  fullName: string;
  /** Lần nộp gần nhất. */
  submittedAt: string | null;
  attemptCount: number;
  questionCount: number;
  gradedQuestionCount: number;
}

export interface EssayGradingStudents extends EssayGradingExam {
  pendingCount: number;
  students: Paged<EssayGradingStudent>;
}

export interface ManualGradeResult {
  attemptId: string;
  totalScore: number;
  maxScore: number;
  percentage: number;
  passed: boolean | null;
  pendingManualCount: number;
  /** Giờ chấm của câu vừa lưu, gửi lại ở lần tự lưu sau (D-96). */
  manualGradedAt: string | null;
}

/** id ảnh (GUID chữ thường) → URL đã ký, xem MarkdownView. */
export type MediaUrlMap = Record<string, string>;

export interface MediaUpload {
  id: string;
  contentType: string;
  sizeBytes: number;
  url: string;
  /** Chuỗi chèn vào nội dung: ![](media:<id>) */
  markdown: string;
}

// ----- Video bài giảng -----

export interface VideoLesson {
  id: string;
  title: string;
  videoUrl: string;
  /** Tài liệu PDF trên Google Drive, xem song song với video. */
  documentUrl?: string | null;
  youtubeVideoId?: string | null;
  thumbnailUrl?: string | null;
  description?: string | null;
  categoryId?: string | null;
  categoryName?: string | null;
  /** Lớp được xem; rỗng = bài giảng chung (mọi học viên). */
  classrooms: VideoClassroom[];
  durationMinutes?: number | null;
  displayOrder: number;
  isActive: boolean;
  createdAt: string;
  updatedAt?: string | null;
  rowVersion: string;
  /** Các đề luyện đi kèm (D-38, D-66), theo thứ tự đã gắn: học viên bấm "Luyện đề" để làm. */
  practiceExams?: VideoPracticeExam[];
  /** Bài tập về nhà (D-39): link PDF Google Drive / Docs. */
  homeworkUrl?: string | null;
}

export interface VideoPracticeExam {
  id: string;
  code: string;
  name: string;
}

/** Kết quả bấm "Luyện đề" ở video. Ready = false và AlreadyAttempted = true: hỏi học viên có làm lại không. */
export interface VideoPractice {
  examId: string;
  examCode: string;
  examName: string;
  alreadyAttempted: boolean;
  attemptCount: number;
  ready: boolean;
}

export interface VideoClassroom {
  id: string;
  code: string;
  name: string;
}

export interface YoutubeVideoInfo {
  videoId: string;
  title: string;
  authorName: string | null;
  thumbnailUrl: string;
}

export interface CreateVideoInput {
  title: string;
  videoUrl: string;
  documentUrl?: string | null;
  description?: string | null;
  categoryId?: string | null;
  classroomIds?: string[];
  durationMinutes?: number | null;
  displayOrder?: number;
  practiceExamIds?: string[];
  homeworkUrl?: string | null;
}

export interface UpdateVideoInput {
  title: string;
  videoUrl: string;
  documentUrl?: string | null;
  description?: string | null;
  categoryId?: string | null;
  classroomIds?: string[];
  durationMinutes?: number | null;
  displayOrder: number;
  isActive: boolean;
  rowVersion: string;
  /** Luôn gửi: rỗng = bỏ hết đề luyện. */
  practiceExamIds: string[];
  /** Luôn gửi: null = bỏ bài tập về nhà. */
  homeworkUrl: string | null;
}

export interface VideoListQuery extends PageQuery {
  categoryId?: string;
  classroomId?: string;
  keyword?: string;
  isActive?: boolean;
  /** yyyy-MM: chỉ bài tạo trong tháng (giờ Việt Nam). */
  month?: string;
}

// ----- Nhập đề từ file Markdown "elearning-exam/1" (D-29) -----

export interface MarkdownImportIssue {
  line: number | null;
  field: string | null;
  code: string;
  message: string;
}

/** Câu hỏi đọc được (cùng cấu trúc body tạo câu hỏi); chỉ admin thấy, có đáp án để xem trước. */
export interface MarkdownImportQuestionInput {
  code: string | null;
  categoryId: string | null;
  content: string;
  contentFormat: ContentFormat;
  questionType: QuestionType;
  answerDataType: AnswerDataType | null;
  explanation: string | null;
  theoryBasis: string | null;
  options: { optionCode: string | null; content: string; isCorrect: boolean }[] | null;
  acceptedAnswers: string[] | null;
  correctAnswerNumber: number | null;
  numericTolerance: number | null;
  caseSensitive: boolean;
  ignoreAccent: boolean;
  difficulty: QuestionDifficulty | null;
  partialScoring: boolean;
  tags: string[] | null;
}

export interface MarkdownImportQuestion extends ImportDuplicates {
  index: number;
  line: number;
  label: string;
  part: string | null;
  questionId: string | null;
  code: string | null;
  question: MarkdownImportQuestionInput | null;
  issues: MarkdownImportIssue[];
  /** Điểm của câu trong đề, lấy từ @score (D-82); null = file không ghi. */
  score: number | null;
  /** Mã chuyên đề ghi ở @topic: trong file (null = không ghi). */
  topicCode?: string | null;
}

export interface DocxImage {
  name: string;
  contentType: string;
  dataBase64: string;
  part: number;
  question: number | null;
  bytes: number;
}

export interface DocxSkippedImage {
  name: string | null;
  part: number;
  question: number | null;
  reason: string;
}

export interface DocxImageResult {
  images: DocxImage[];
  skipped: DocxSkippedImage[];
  /** Số công thức MathType / Equation 3.0 (đối tượng OLE) trong file Word — AI không đọc được trong .docx. */
  mathTypeFormulas: number;
  /** Văn bản cho AI (như docx-for-ai), chỉ có khi gọi với withText; null khi không đọc được. */
  aiText?: string | null;
}

/** Đề Word đã chuyển thành văn bản cho AI đọc: công thức (cả MathType) thành LaTeX, hình đặt tên sẵn. */
export interface DocxAiTextResult {
  text: string;
  formulas: number;
  unreadFormulas: number;
  pictures: number;
}

export interface MarkdownImportResult extends ImportDuplicateSummary {
  dryRun: boolean;
  imported: boolean;
  /** Ngân hàng nhỏ vừa tạo (D-81); chỉ có khi imported = true. */
  questionSetId: string | null;
  exam: {
    title: string | null;
    code: string | null;
    durationMinutes: number | null;
    categoryCode: string | null;
    description: string | null;
    instructions: string | null;
  };
  categoryId: string | null;
  totalQuestions: number;
  validQuestions: number;
  totalScore: number;
  questions: MarkdownImportQuestion[];
  fileIssues: MarkdownImportIssue[];
  missingImages: string[];
}

// ----- Điểm danh (D-31) -----

/** ONLINE: học trực tuyến — tính là có tham gia buổi học. */
export type AttendanceStatus = "PRESENT" | "LATE" | "ONLINE" | "EXCUSED" | "UNEXCUSED";

export type HomeworkStatus = "EXCELLENT" | "DONE" | "PARTIAL" | "MISSING";

export interface AttendanceClass {
  id: string;
  code: string;
  name: string;
  schoolYear: string | null;
  isActive: boolean;
  studentCount: number;
  homeroomTeacherName: string | null;
}

export interface AttendanceEntry {
  status: AttendanceStatus | null;
  homeworkStatus: HomeworkStatus | null;
  homeworkScore: number | null;
  /** Điểm KTĐG (kiểm tra đánh giá) trong buổi, thang 10; giáo viên nhập tay. */
  assessmentScore?: number | null;
  note: string | null;
  /** Phân loại 1..5 trong buổi (D-47); null = không phân loại. */
  level?: number | null;
}

export interface AttendanceStudent extends AttendanceEntry {
  studentId: string;
  userName: string;
  fullName: string;
  parentName: string | null;
  parentPhone: string | null;
  studentPhone?: string | null;
  /** false: học sinh đã rời lớp nhưng còn dữ liệu ở buổi này. */
  inClass: boolean;
  /** Đã được đánh dấu "Cần chú ý" trong lớp (D-73). */
  needsAttention?: boolean;
}

export interface AttendanceSession {
  classroomId: string;
  classroomCode: string;
  classroomName: string;
  sessionDate: string;
  saved: boolean;
  topic: string | null;
  nextHomework: string | null;
  homeworkDeadline?: string | null;
  parentNote?: string | null;
  updatedAt: string | null;
  updatedByName: string | null;
  students: AttendanceStudent[];
  /** Nhận xét chung theo phân loại, phần tử 0 là loại 1 (D-47). */
  levelComments?: (string | null)[];
  /**
   * Buổi mới (D-77): học sinh đã chọn nhóm vẫn nhập được nhận xét riêng và báo cáo in cả hai.
   * false = buổi cũ, giữ cách của D-55. Server quyết định, frontend không tự so ngày.
   */
  combinesComments: boolean;
}

export interface SaveAttendanceInput {
  topic: string | null;
  nextHomework: string | null;
  homeworkDeadline: string | null;
  parentNote: string | null;
  records: (AttendanceEntry & { studentId: string })[];
  /** 5 nhận xét chung theo phân loại (D-47); bỏ qua = giữ nguyên. */
  levelComments?: (string | null)[];
}

export interface SaveAttendanceResult {
  updatedAt: string;
  savedRecords: number;
}

export interface StudentContact {
  studentId: string;
  parentName: string | null;
  parentPhone: string | null;
  studentPhone?: string | null;
  /** Họ tên học sinh sau khi lưu (giáo viên / quản trị đổi; học sinh không tự đổi). */
  fullName?: string | null;
}

export interface AttendanceHistoryItem {
  sessionDate: string;
  topic: string | null;
  status: AttendanceStatus | null;
  homeworkStatus: HomeworkStatus | null;
  homeworkScore: number | null;
  note: string | null;
  /** Điểm kiểm tra đầu giờ (KTĐG). */
  assessmentScore?: number | null;
}

export interface AttendanceStudentHistory {
  studentId: string;
  userName: string;
  fullName: string;
  parentName: string | null;
  parentPhone: string | null;
  classroomName: string;
  year: number;
  month: number;
  averageScore: number | null;
  classRank: number | null;
  rankedCount: number;
  items: AttendanceHistoryItem[];
}

// ---------------------------------------------------------------- Gửi tin Zalo cho phụ huynh (D-45)

export type ZaloMessageKind = "DAILY_REPORT" | "ANNOUNCEMENT";
export type ZaloMessageStatus = "PENDING" | "SENDING" | "SENT" | "FAILED" | "CANCELLED";
/** Lý do bỏ qua một phụ huynh khi lập danh sách gửi. */
export type ZaloSkipReason = "NO_PHONE" | "INVALID_PHONE" | "NOT_MARKED" | "DUPLICATE_PHONE" | "NOT_SELECTED";

export interface ZaloStatus {
  enabled: boolean;
  provider: string;
  sandboxMode: boolean;
  missingTemplates: string[];
}

export interface ZaloBroadcastInput {
  kind: ZaloMessageKind;
  sessionDate?: string | null;
  content?: string | null;
  deadline?: string | null;
  attention?: string | null;
  studentIds?: string[] | null;
  force?: boolean;
}

export interface ZaloRecipient {
  studentId: string;
  studentName: string;
  parentName: string | null;
  parentPhone: string | null;
  skipReason: ZaloSkipReason | null;
  data: Record<string, string> | null;
}

export interface ZaloPreview {
  kind: ZaloMessageKind;
  sendableCount: number;
  alreadySent: boolean;
  recipients: ZaloRecipient[];
}

export interface ZaloBroadcast {
  id: string;
  kind: ZaloMessageKind;
  sessionDate: string | null;
  content: string | null;
  createdAt: string;
  createdByName: string | null;
  total: number;
  pending: number;
  sent: number;
  failed: number;
  cancelled: number;
}

export interface ZaloBroadcastCreated {
  broadcast: ZaloBroadcast;
  skipped: ZaloRecipient[];
}

export interface ZaloMessage {
  id: string;
  studentId: string;
  studentName: string;
  recipientName: string | null;
  phone: string;
  status: ZaloMessageStatus;
  attempts: number;
  sentAt: string | null;
  errorCode: string | null;
  errorMessage: string | null;
}

export interface ZaloBroadcastDetail {
  broadcast: ZaloBroadcast;
  messages: ZaloMessage[];
}

/* ---------- Báo câu hỏi lỗi (D-46) ---------- */

export type QuestionReportReason = "WRONG_ANSWER" | "WRONG_CONTENT" | "TYPO" | "MISSING_MEDIA" | "OTHER";
export type QuestionReportStatus = "OPEN" | "RESOLVED" | "REJECTED";

export interface MyQuestionReport {
  id: string;
  questionOrder: number;
  reason: QuestionReportReason;
  note: string | null;
  status: QuestionReportStatus;
  createdAt: string;
  resolutionNote: string | null;
}

export interface ReportedQuestion {
  examQuestionId: string;
  examId: string;
  examVersionId: string;
  examCode: string;
  examName: string;
  versionNumber: number;
  questionOrder: number;
  contentPreview: string;
  questionType: QuestionType;
  sourceQuestionId: string | null;
  isVoided: boolean;
  reportCount: number;
  openCount: number;
  lastReportedAt: string;
  reasons: QuestionReportReason[];
  /** Số báo lỗi đã kết luận "Đã sửa"; hết chờ mà bằng 0 thì câu không lỗi. */
  resolvedCount: number;
}

export interface QuestionReportItem {
  id: string;
  attemptId: string;
  userId: string;
  userName: string;
  fullName: string;
  questionOrder: number;
  reason: QuestionReportReason;
  note: string | null;
  status: QuestionReportStatus;
  createdAt: string;
  resolvedAt: string | null;
  resolvedByName: string | null;
  resolutionNote: string | null;
}

export interface ReportedQuestionDetail {
  summary: ReportedQuestion;
  content: string;
  contentFormat: ContentFormat;
  answerDataType: string | null;
  score: number;
  options: { code: string; content: string; isCorrect: boolean }[];
  acceptedAnswers: string[];
  correctAnswerNumber: number | null;
  explanation: string | null;
  theoryBasis: string | null;
  reports: QuestionReportItem[];
  media: Record<string, string>;
}

/** Kiểm tra trước khi xóa đề (D-54). */
export interface ExamDeleteCheck {
  id: string;
  code: string;
  name: string;
  status: ExamStatus;
  attemptCount: number;
  studentCount: number;
  activeAttemptCount: number;
}

/* ---------- Chấm công & lương giáo viên, thời khóa biểu (D-57) ---------- */

export type TimesheetSheet = "THCS" | "THPT" | "TC";
export type SchoolLevel = "THCS" | "THPT";

export interface PayrollTeacher {
  id: string;
  userName: string;
  fullName: string;
  roles: string[];
  isActive: boolean;
  mainRate: number;
  tcRate: number;
  title: string | null;
  note: string | null;
  hasCustomRate: boolean;
  /** Lương cứng / tháng (VNĐ), cộng thẳng vào thực lĩnh. */
  baseSalary: number;
}

/** Phiên mở khóa trang lương (D-67). */
export interface PayrollUnlock {
  token: string;
  expiresAt: string;
}

/** Quản trị khác đã đặt mật khẩu cấp 2. */
export interface PayrollLockUser {
  userId: string;
  userName: string;
  fullName: string;
}

export interface PayrollDefaults {
  mainRate: number;
  tcRate: number;
}

export interface TimesheetCell {
  teacherId: string;
  date: string;
  sheet: TimesheetSheet;
  value: string;
}

export interface TimesheetAdjustment {
  teacherId: string;
  substituteShifts: number;
  bonus: number;
  note: string | null;
}

export interface TimesheetMonth {
  year: number;
  month: number;
  days: string[];
  teachers: PayrollTeacher[];
  cells: TimesheetCell[];
  adjustments: TimesheetAdjustment[];
  defaults: PayrollDefaults;
}

export interface Payslip {
  teacherId: string;
  userName: string;
  fullName: string;
  title: string | null;
  thcsShifts: number;
  thptShifts: number;
  substituteShifts: number;
  tcShifts: number;
  leaveDays: number;
  mainRate: number;
  tcRate: number;
  thcsAmount: number;
  thptAmount: number;
  tcAmount: number;
  bonus: number;
  total: number;
  note: string | null;
  /** Lương cứng / tháng (VNĐ). */
  baseSalary: number;
}

export interface PayrollSummary {
  year: number;
  month: number;
  rows: Payslip[];
  totalMainShifts: number;
  totalTcShifts: number;
  totalSubstituteShifts: number;
  totalPayroll: number;
}

export interface MyPayslip {
  year: number;
  month: number;
  payslip: Payslip;
  days: { date: string; thcs: string | null; thpt: string | null; tc: string | null }[];
  /** Trợ giảng: được tự chấm công dòng của mình và ghi chú tháng. */
  canEdit: boolean;
}

export interface StaffMember {
  id: string;
  userName: string;
  fullName: string;
  roles: string[];
}

export interface TimetableShift {
  code: string;
  label: string;
  time: string | null;
}

export interface TimetableSlot {
  id: string;
  /** Thứ 2 của tuần (yyyy-MM-dd). */
  weekStart: string;
  dayOfWeek: number;
  shiftCode: string;
  level: SchoolLevel;
  isTc: boolean;
  subject: string | null;
  className: string;
  room: string | null;
  teacherId: string | null;
  teacherName: string | null;
  assistant1Id: string | null;
  assistant1Name: string | null;
  assistant2Id: string | null;
  assistant2Name: string | null;
}

/** Bố cục do người dùng tự tạo: các thứ (1 = T2 … 7 = CN) và phòng của từng khối. */
export interface TimetableLayout {
  days: number[];
  thcsRooms: string[];
  thptRooms: string[];
}

export interface Timetable {
  weekStart: string;
  shifts: TimetableShift[];
  slots: TimetableSlot[];
  layout: TimetableLayout;
}

export interface TimetableSlotInput {
  weekStart: string;
  dayOfWeek: number;
  shiftCode: string;
  level: SchoolLevel;
  isTc: boolean;
  subject: string | null;
  className: string;
  room: string | null;
  teacherId: string | null;
  assistant1Id: string | null;
  assistant2Id: string | null;
}

/** Báo cáo điểm trung bình tháng của lớp (GET /classes/{id}/score-report): điểm quy về thang 10. */
export interface ClassScoreItem {
  examId: string;
  examCode: string;
  examName: string;
  attemptId: string;
  submittedAt: string;
  /** Ngày nộp theo giờ nghiệp vụ, yyyy-MM-dd. */
  submittedDate: string;
  totalScore: number;
  maxScore: number;
  score10: number;
  /** Còn câu tự luận chờ chấm: hiện nhưng không tính vào trung bình. */
  pendingManual: boolean;
}

export interface ClassScoreStudent {
  userId: string;
  userName: string;
  fullName: string;
  items: ClassScoreItem[];
  countedExams: number;
  totalScore10: number;
  average10: number | null;
}

export interface ClassScoreReport {
  classroomId: string;
  classroomCode: string;
  classroomName: string;
  year: number;
  month: number;
  students: ClassScoreStudent[];
  classAverage10: number | null;
}

/** Bảng tổng hợp điểm BTVN tháng (GET /attendance/classes/{id}/homework-report). */
export interface HomeworkReportSession {
  /** yyyy-MM-dd. */
  sessionDate: string;
  topic: string | null;
}

/** Xếp loại theo TB tháng: ≥ 8,5 xuất sắc, ≥ 7 khá, ≥ 5 đạt, dưới 5 cần cố gắng; chưa có KT tháng = chờ KT. */
export type HomeworkGrade = "EXCELLENT" | "GOOD" | "PASS" | "WEAK" | "PENDING";

export interface HomeworkReportStudent {
  userId: string;
  userName: string;
  fullName: string;
  parentName: string | null;
  parentPhone: string | null;
  /** Hạng (cùng TB tháng thì đồng hạng). */
  rank: number;
  /** Điểm từng buổi, thẳng hàng với sessions; null = không nộp (KP). */
  scores: (number | null)[];
  submittedCount: number;
  totalHomework: number;
  /** TB BTVN = tổng ÷ số buổi của tháng (buổi không nộp tính 0). */
  homeworkAverage: number | null;
  /** KT tháng giáo viên nhập (0–10). */
  finalScore: number | null;
  /** TB tháng = (TB BTVN + KT tháng) ÷ 2. */
  total: number | null;
  grade: HomeworkGrade;
}

export interface HomeworkReport {
  classroomId: string;
  classroomCode: string;
  classroomName: string;
  teacherName: string | null;
  teacherUserName: string | null;
  year: number;
  month: number;
  sessions: HomeworkReportSession[];
  students: HomeworkReportStudent[];
  classAverage: number | null;
}

// ---------------------------------------------------------------------------
// Bảng điểm lớp theo tháng (D-74)

export interface ClassGradebookSession {
  /** yyyy-MM-dd. */
  sessionDate: string;
  topic: string | null;
}

/** Ô một buổi: null = chưa có dòng điểm danh. */
export interface ClassGradebookCell {
  status: AttendanceStatus | null;
  assessmentScore: number | null;
  homeworkScore: number | null;
}

export interface ClassGradebookStudent {
  userId: string;
  userName: string;
  fullName: string;
  /** STT theo tên gọi. */
  order: number;
  cells: (ClassGradebookCell | null)[];
  /** Trung bình mọi đầu điểm KTĐG và BTVN trong tháng, bỏ buổi vắng. */
  sessionAverage: number | null;
  /** Điểm KT tháng nhập tay (dùng chung với báo cáo BTVN). */
  finalScore: number | null;
  /** (TB buổi + KT tháng) ÷ 2; thiếu một trong hai thì lấy cái còn lại. */
  monthScore: number | null;
  rank: number | null;
  absences: number;
}

export interface ClassGradebook {
  classroomId: string;
  classroomCode: string;
  classroomName: string;
  year: number;
  month: number;
  sessions: ClassGradebookSession[];
  students: ClassGradebookStudent[];
  classAverage: number | null;
}

// ---------------------------------------------------------------------------
// Kế toán: học phí và sổ thu – chi (D-72)
// ---------------------------------------------------------------------------

export interface TuitionLevels {
  level1: number;
  level2: number;
  level3: number;
}

export interface AccountingSummary {
  due: number;
  collected: number;
  outstanding: number;
  expense: number;
  ledgerIncome: number;
  studentCount: number;
  debtorCount: number;
}

export interface AccountingClass {
  code: string;
  name: string;
  studentCount: number;
  paidCount: number;
  due: number;
  collected: number;
}

export interface AccountingStudent {
  id: string;
  fullName: string;
  userName: string;
  classCodes: string[];
  discountLevel: number;
  fee: number;
  feeOverridden: boolean;
  isPaid: boolean;
  owedMonths: number[];
  /** Ghi chú chung của học viên, không phải của tháng. */
  note: string | null;
  /** Ngày thu, hình thức, ghi chú của tháng đang xem. Lưu học phí ghi đè cả bản ghi: chỉ sửa số tiền / trạng thái thì gửi lại các giá trị này. */
  paidDate: string | null;
  method: string | null;
  paymentNote: string | null;
}

export type LedgerKind = "INCOME" | "EXPENSE";

export interface LedgerEntry {
  id: string;
  date: string;
  kind: LedgerKind;
  content: string;
  amount: number;
  createdByName: string | null;
}

export interface AccountingOverview {
  year: number;
  month: number;
  levels: TuitionLevels;
  summary: AccountingSummary;
  classes: AccountingClass[];
  students: AccountingStudent[];
  ledger: LedgerEntry[];
}

export interface TuitionMonth {
  year: number;
  month: number;
  fee: number;
  feeOverride: number | null;
  isPaid: boolean;
  paidDate: string | null;
  method: string | null;
  note: string | null;
}

export interface TuitionHistory {
  studentId: string;
  fullName: string;
  userName: string;
  classCodes: string[];
  discountLevel: number;
  note: string | null;
  /** Liên hệ phụ huynh, dùng chung với trang Người dùng và Điểm danh (D-97). */
  parentName: string | null;
  parentPhone: string | null;
  levels: TuitionLevels;
  months: TuitionMonth[];
}

export type TuitionParent = Pick<TuitionHistory, "studentId" | "parentName" | "parentPhone">;

export interface TuitionPaymentInput {
  isPaid: boolean;
  feeOverride: number | null;
  paidDate: string | null;
  method: string | null;
  note: string | null;
}

// ---------------------------------------------------------------------------
// Tổng quan theo tháng (D-73)
// ---------------------------------------------------------------------------

export interface WatchStudent {
  studentId: string;
  fullName: string;
  userName: string;
  classroomId: string;
  classCode: string;
  /** ĐTB ĐGĐG: trung bình điểm KTĐG trong tháng. */
  assessmentAverage: number | null;
  homeworkAverage: number | null;
  monthlyScore: number | null;
  absences: number;
  sessions: number;
  flaggedAt: string;
}

export interface TopStudent {
  studentId: string;
  fullName: string;
  userName: string;
  average: number;
}

export interface TopClass {
  classroomId: string;
  classCode: string;
  top: TopStudent[];
}

export interface NewStudent {
  studentId: string;
  fullName: string;
  userName: string;
  classCodes: string[];
  studentPhone: string | null;
  parentName: string | null;
  parentPhone: string | null;
  createdAt: string;
}

export interface DashboardInsights {
  year: number;
  month: number;
  activeStudents: number;
  activeClasses: number;
  totalExams: number;
  totalQuestions: number;
  watchlist: WatchStudent[];
  topByClass: TopClass[];
  newStudents: NewStudent[];
}
