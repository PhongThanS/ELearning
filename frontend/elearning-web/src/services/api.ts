import { EXAM_WRITE_TIMEOUT_MS, apiClient, http, request, settleRefresh, toApiError } from "./apiClient";
import type { AnswerImage,
  EssayGradingMode,
  SubmissionEmailStatus,
  ClassGradebook,
  StudentLeaderboard,
  ResultMatrix,
  StudentMonthSummary,
  AccountingOverview,
  DashboardInsights,
  LedgerEntry,
  LedgerKind,
  TuitionHistory,
  TuitionLevels,
  TuitionParent,
  TuitionPaymentInput,
  QuestionContentRevision,
  QuestionDifficulty,
  AccessMode,
  MyPayslip,
  PayrollDefaults,
  PayrollLockUser,
  PayrollUnlock,
  PayrollSummary,
  PayrollTeacher,
  StaffMember,
  Timetable,
  SchoolLevel,
  TimetableLayout,
  TimetableShift,
  TimetableSlot,
  TimetableSlotInput,
  TimesheetAdjustment,
  TimesheetCell,
  TimesheetMonth,
  TimesheetSheet,
  ExamDeleteCheck,
  MyQuestionReport,
  QuestionReportReason,
  QuestionReportStatus,
  ReportedQuestion,
  ReportedQuestionDetail,
  AttendanceClass,
  AttendanceSession,
  AttendanceStudentHistory,
  SaveAttendanceInput,
  SaveAttendanceResult,
  ZaloBroadcast,
  ZaloBroadcastCreated,
  ZaloBroadcastDetail,
  ZaloBroadcastInput,
  ZaloPreview,
  ZaloStatus,
  StudentContact,
  DocxAiTextResult,
  DuplicateCheckResult,
  DocxImageResult,
  YoutubeVideoInfo,
  VideoLesson,
  VideoPractice,
  CreateVideoInput,
  UpdateVideoInput,
  VideoListQuery,
  EssayGradingOverview,
  EssayGradingStudents,
  ManualGradeResult,
  MediaUpload,
  ManualGradingItem,
  PoolRuleInput,
  QuestionSetItem,
  PairRowVersions,
  SimilarPair,
  SimilarPairDetail,
  SimilarPairProgress,
  VariantGroup,
  VersionScoresInput,
  OpenedHint,
  PersonalPractice,
  MatrixDrawInput,
  MatrixStats,
  MatrixStatsQuery,
  QuestionImportResult,
  UserImportResult,
  VideoImportResult,
  MarkdownImportResult,
  AnswerKeyCorrection,
  UserOverride,
  AdminAttemptDetail,
  AdminAttemptRow,
  AdminResultRow,
  AssignedClassroomInput,
  AssignedUserInput,
  Assignments,
  Attempt,
  AttemptEventType,
  AuditLog,
  AuthResponse,
  AuthUser,
  RegistrationStatus,
  Category,
  Classroom,
  ClassroomStudent,
  MyClassroom,
  LiveRoom,
  LiveRoomJoin,
  MyLiveRoom,
  ZoomSetting,
  StudentClassProgress,
  ClassScoreReport,
  HomeworkReport,
  Dashboard,
  ExamDetail,
  ExamListItem,
  ExamPreview,
  Group,
  GroupMember,
  PageQuery,
  Paged,
  Permission,
  PublishValidation,
  QuestionDetail,
  QuestionInput,
  QuestionListItem,
  QuestionStat,
  RegradeSummary,
  ReviewPolicy,
  Role,
  SaveAnswerItem,
  SaveAnswersResponse,
  StudentCategoryScore,
  StudentExamDetail,
  PracticeRoomExam,
  PracticeSection,
  PracticeSectionChange,
  StudentExamItem,
  StudentPracticeSection,
  StudentHistoryItem,
  StudentResult,
  UserDetail,
  BulkUserStatusResult,
  UserListItem,
  UserWithPassword,
  VersionDetail,
} from "../types/api";

type Query = PageQuery & Record<string, string | number | boolean | undefined | null>;

export const authApi = {
  getRegistrationStatus: () => http.get<RegistrationStatus>("/auth/registration-status"),
  login: async (userName: string, password: string, rememberMe: boolean) => {
    await settleRefresh();
    return http.post<AuthResponse>("/auth/login", { userName, password, rememberMe });
  },
  register: (body: { userName: string; email: string; fullName: string; password: string; acceptTerms: boolean }) =>
    http.post<AuthUser>("/auth/register", body),
  logout: async () => {
    await settleRefresh();
    return http.post<void>("/auth/logout");
  },
  me: () => http.get<AuthUser>("/auth/me"),
  changePassword: async (currentPassword: string, newPassword: string) => {
    await settleRefresh();
    return http.post<AuthResponse>("/auth/change-password", { currentPassword, newPassword });
  },
  forgotPassword: (email: string) => apiClient.post("/auth/forgot-password", { email }).then((r) => r.data.message as string),
};

export const usersApi = {
  getRegistrationSetting: () => http.get<RegistrationStatus>("/users/registration-setting"),
  setRegistrationSetting: (allowSelfRegistration: boolean) =>
    http.patch<RegistrationStatus>("/users/registration-setting", { allowSelfRegistration }),
  list: (q: Query) => http.get<Paged<UserListItem>>("/users", q),
  get: (id: string) => http.get<UserDetail>(`/users/${id}`),
  create: (body: { userName: string; email: string; fullName: string; password?: string | null; roleIds?: string[]; groupIds?: string[] }) =>
    http.post<UserWithPassword>("/users", body),
  update: (id: string, body: { email: string; fullName: string; rowVersion: string }) => http.put<UserDetail>(`/users/${id}`, body),
  setStatus: (id: string, isActive: boolean, reason?: string) => http.patch<UserDetail>(`/users/${id}/status`, { isActive, reason }),
  /** Khóa / mở khóa hàng loạt (D-40). */
  bulkSetStatus: (userIds: string[], isActive: boolean, reason?: string) =>
    http.post<BulkUserStatusResult>("/users/bulk-status", { userIds, isActive, reason }),
  /** SĐT học sinh, tên và SĐT phụ huynh (D-43). */
  updateContact: (id: string, body: { studentPhone: string | null; parentName: string | null; parentPhone: string | null }) =>
    http.put<UserDetail>(`/users/${id}/contact`, body),
  setRoles: (id: string, roleIds: string[]) => http.put<UserDetail>(`/users/${id}/roles`, { roleIds }),
  resetPassword: (id: string) => http.post<UserWithPassword>(`/users/${id}/reset-password`),
  anonymize: (id: string, reason: string) => http.post<UserDetail>(`/users/${id}/anonymize`, { reason }),
  exams: (id: string, q?: Query) => http.get<Paged<StudentExamItem>>(`/users/${id}/exams`, q),
  history: (id: string, q?: Query) => http.get<Paged<StudentHistoryItem>>(`/users/${id}/history`, q),
  importTemplate: () => downloadFile("/users/import/template", undefined, "mau-import-tai-khoan.xlsx"),
  /** Import tài khoản từ .xlsx; dryRun = true chỉ kiểm tra, không tạo tài khoản. */
  import: (file: File, dryRun: boolean) => {
    const form = new FormData();
    form.append("file", file);
    return http.post<UserImportResult>(`/users/import?dryRun=${dryRun}`, form);
  },
};

export const groupsApi = {
  list: (q: Query) => http.get<Paged<Group>>("/groups", q),
  get: (id: string) => http.get<Group>(`/groups/${id}`),
  create: (body: { code: string; name: string; description?: string | null }) => http.post<Group>("/groups", body),
  update: (id: string, body: { name: string; description: string | null; isActive: boolean; rowVersion: string }) =>
    http.put<Group>(`/groups/${id}`, body),
  remove: (id: string) => http.delete<void>(`/groups/${id}`),
  members: (id: string, q: Query) => http.get<Paged<GroupMember>>(`/groups/${id}/members`, q),
  addMembers: (id: string, userIds: string[]) => http.post<Group>(`/groups/${id}/members`, { userIds }),
  removeMember: (id: string, userId: string) => http.delete<Group>(`/groups/${id}/members/${userId}`),
};

export interface ClassroomInput {
  name: string;
  schoolYear: string | null;
  startDate: string | null;
  endDate: string | null;
  description: string | null;
  homeroomTeacherId?: string | null;
}

export const classesApi = {
  list: (q: Query) => http.get<Paged<Classroom>>("/classes", q),
  /** Toàn bộ lớp học: lấy lần lượt từng trang 100 lớp (pageSize tối đa 100). */
  listAll: async (q: Query = {}): Promise<Classroom[]> => {
    const all: Classroom[] = [];
    for (let page = 1; ; page++) {
      const result = await http.get<Paged<Classroom>>("/classes", { ...q, page, pageSize: 100 });
      all.push(...result.items);
      if (page >= result.totalPages || result.items.length === 0) return all;
    }
  },
  get: (id: string) => http.get<Classroom>(`/classes/${id}`),
  create: (body: ClassroomInput & { code: string }) => http.post<Classroom>("/classes", body),
  update: (id: string, body: ClassroomInput & { isActive: boolean; rowVersion: string }) => http.put<Classroom>(`/classes/${id}`, body),
  setStatus: (id: string, isActive: boolean) => http.patch<Classroom>(`/classes/${id}/status`, { isActive }),
  remove: (id: string) => http.delete<void>(`/classes/${id}`),
  students: (id: string, q: Query) => http.get<Paged<ClassroomStudent>>(`/classes/${id}/students`, q),
  addStudents: (id: string, userIds: string[]) => http.post<Classroom>(`/classes/${id}/students`, { userIds }),
  removeStudent: (id: string, userId: string) => http.delete<Classroom>(`/classes/${id}/students/${userId}`),
  studentProgress: (classroomId: string, userId: string) =>
    http.get<StudentClassProgress>(`/classes/${classroomId}/students/${userId}/progress`),
  /** Báo cáo điểm trung bình tháng (month = yyyy-MM). */
  scoreReport: (id: string, month: string) => http.get<ClassScoreReport>(`/classes/${id}/score-report`, { month }),
  exportScoreReport: (id: string, month: string) =>
    downloadFile(`/classes/${id}/score-report/export`, { month }, `diem-trung-binh-${month}.xlsx`),
};

/** Phòng học Zoom của lớp (D-109). */
export const liveRoomsApi = {
  mine: () => http.get<MyLiveRoom[]>("/live-rooms"),
  get: (classroomId: string) => http.get<LiveRoom>(`/live-rooms/${classroomId}`),
  set: (classroomId: string, body: { link: string; passcode: string }) => http.put<LiveRoom>(`/live-rooms/${classroomId}`, body),
  remove: (classroomId: string) => http.delete<LiveRoom>(`/live-rooms/${classroomId}`),
  join: (classroomId: string) => http.post<LiveRoomJoin>(`/live-rooms/${classroomId}/join`),
};

/** Kết nối ứng dụng Zoom (D-110). */
export const zoomSettingApi = {
  get: () => http.get<ZoomSetting>("/admin/zoom-setting"),
  set: (body: { clientId: string; clientSecret: string }) => http.put<ZoomSetting>("/admin/zoom-setting", body),
  remove: () => http.delete<ZoomSetting>("/admin/zoom-setting"),
  check: () => http.post<{ result: "VALID" | "INVALID" | "UNREACHABLE" }>("/admin/zoom-setting/check"),
};

export const rolesApi = {
  list: () => http.get<Role[]>("/roles"),
  permissions: () => http.get<Permission[]>("/permissions"),
  create: (body: { code: string; name: string; permissionIds: string[] }) => http.post<Role>("/roles", body),
  update: (id: string, body: { name: string; isActive: boolean }) => http.put<Role>(`/roles/${id}`, body),
  setPermissions: (id: string, permissionIds: string[]) => http.put<Role>(`/roles/${id}/permissions`, { permissionIds }),
};

export const categoriesApi = {
  list: (q: Query) => http.get<Paged<Category>>("/question-categories", q),
  /** Tải đủ mọi trang (backend giới hạn pageSize ≤ 100); dùng khi cần toàn bộ chuyên đề. */
  listAll: async (q: Query = {}): Promise<Paged<Category>> => {
    const first = await http.get<Paged<Category>>("/question-categories", { ...q, page: 1, pageSize: 100 });
    const items = [...first.items];
    for (let page = 2; items.length < first.totalCount && page <= 100; page++) {
      const next = await http.get<Paged<Category>>("/question-categories", { ...q, page, pageSize: 100 });
      if (next.items.length === 0) break;
      items.push(...next.items);
    }
    return { ...first, items, page: 1, pageSize: items.length };
  },
  create: (body: { code: string; name: string; parentId?: string | null }) => http.post<Category>("/question-categories", body),
  /** Luôn gửi parentId: bỏ trống (null) nghĩa là chuyên đề gốc. */
  update: (id: string, body: { name: string; isActive: boolean; rowVersion: string; parentId: string | null }) =>
    http.put<Category>(`/question-categories/${id}`, body),
  setStatus: (id: string, isActive: boolean) => http.patch<Category>(`/question-categories/${id}/status`, { isActive }),
  remove: (id: string, force = false) => http.delete<void>(`/question-categories/${id}${force ? "?force=true" : ""}`),
};

/** Ngân hàng nhỏ (D-81): mới nhất trước, chỉ gồm ngân hàng còn câu đang bật. */
export const questionSetsApi = {
  list: (q: Query) => http.get<Paged<QuestionSetItem>>("/question-sets", q),
};

export const questionsApi = {
  list: (q: Query) => http.get<Paged<QuestionListItem>>("/questions", q),
  /** Các tag đang dùng (không trùng, A→Z) cho ô lọc tag. */
  tags: () => http.get<string[]>("/questions/tags"),
  get: (id: string) => http.get<QuestionDetail>(`/questions/${id}`),
  create: (body: QuestionInput) => http.post<QuestionDetail>("/questions", body),
  update: (id: string, body: QuestionInput) => http.put<QuestionDetail>(`/questions/${id}`, body),
  /** Câu sắp lưu giống câu nào trong kho (D-104); không ghi gì. id: câu đang sửa, để không so với chính nó. */
  duplicateCheck: (id: string | undefined, body: QuestionInput, timeout?: number) =>
    http.post<DuplicateCheckResult>(id ? `/questions/${id}/duplicate-check` : "/questions/duplicate-check", body, { timeout }),
  setStatus: (id: string, isActive: boolean) => http.patch<QuestionDetail>(`/questions/${id}/status`, { isActive }),
  /** Sửa nhanh chuyên đề / độ khó trên danh sách (không đổi nội dung, đáp án). */
  setClassification: (id: string, body: { categoryId: string | null; difficulty: QuestionDifficulty | null; tags?: string[] }) =>
    http.patch<QuestionDetail>(`/questions/${id}/classification`, body),
  clone: (id: string) => http.post<QuestionDetail>(`/questions/${id}/clone`),
  remove: (id: string, force = false) => http.delete<void>(`/questions/${id}${force ? "?force=true" : ""}`),
  importTemplate: () => downloadFile("/questions/import/template", undefined, "mau-import-cau-hoi.xlsx"),
  /** dryRun: chỉ kiểm tra. Tất cả hoặc không: có dòng lỗi thì không tạo câu nào. */
  import: (file: File, dryRun: boolean) => {
    const form = new FormData();
    form.append("file", file);
    return http.post<QuestionImportResult>(`/questions/import?dryRun=${dryRun}`, form);
  },
  importMarkdown: (body: {
    markdown: string;
    categoryId: string | null;
    dryRun: boolean;
    fileName?: string;
    forExam?: boolean;
    questionCategoryIds?: (string | null)[];
    /** Mã tạm của ảnh chờ → SHA-256 (hex chữ thường), để server so hình với kho trước khi ảnh được tải lên. */
    pendingImageHashes?: Record<string, string>;
  }) => http.post<MarkdownImportResult>("/questions/import-markdown", body),
  /** Ảnh trong file đề Word gốc, đã đặt tên theo phần / câu (hinh-p1-c3.png). Không lưu gì trên server. */
  /** withText: kèm văn bản cho AI (aiText) trong cùng một lần tải file lên, để đối chiếu công thức. */
  docxImages: (file: File, withText = false) => {
    const form = new FormData();
    form.append("file", file);
    return request<DocxImageResult>({
      method: "POST",
      url: "/questions/import-markdown/docx-images",
      data: form,
      params: withText ? { withText: true } : undefined,
    });
  },
  docxForAi: (file: File) => {
    const form = new FormData();
    form.append("file", file);
    return http.post<DocxAiTextResult>("/questions/import-markdown/docx-for-ai", form);
  },
};

/** Rà câu trùng và nhóm biến thể (D-105). Cặp đã đổi hoặc đã có người xử lý thì server trả 404 / 409. */
export const similarPairsApi = {
  list: (q: Query) => http.get<Paged<SimilarPair>>("/questions/similar-pairs", q),
  progress: () => http.get<SimilarPairProgress>("/questions/similar-pairs/status"),
  get: (pairId: string) => http.get<SimilarPairDetail>(`/questions/similar-pairs/${pairId}`),
  /** Tắt một câu của cặp; server từ chối nếu câu kia đã tắt. */
  deactivate: (pairId: string, body: PairRowVersions & { questionId: string }) => http.post<void>(`/questions/similar-pairs/${pairId}/deactivate`, body),
  markNotDuplicate: (pairId: string, body: PairRowVersions) => http.post<void>(`/questions/similar-pairs/${pairId}/not-duplicate`, body),
  unmarkNotDuplicate: (pairId: string) => http.delete<void>(`/questions/similar-pairs/${pairId}/not-duplicate`),
  /** Hai câu đang ở hai nhóm khác nhau: phải có merge = true mới gộp. */
  group: (questionIds: [string, string], merge: boolean) =>
    http.post<{ groupId: string; size: number }>("/questions/variant-groups", { questionIds, merge }),
  groupOf: (questionId: string) => http.get<VariantGroup>(`/questions/${questionId}/variant-group`),
  leaveGroup: (questionId: string) => http.delete<void>(`/questions/${questionId}/variant-group`),
};

/** Ảnh trong câu hỏi (D-27): PNG / JPEG / GIF / WebP, tối đa 2 MB; server kiểm tra lại. */
export const mediaApi = {
  upload: (file: File) => {
    const form = new FormData();
    form.append("file", file);
    return http.post<MediaUpload>("/media", form);
  },
};

export interface ExamDetailsBody {
  code?: string | null;
  name: string;
  description: string | null;
  instructions: string | null;
  startAt: string | null;
  endAt: string | null;
  maxAttempts: number;
  accessMode: string;
  retakeScoringPolicy: string;
  /** Chuyên đề của đề (D-30); null = không gắn. */
  categoryId?: string | null;
  /** GRADED (mặc định) / PRACTICE (D-33). */
  kind?: string;
}

export const examsApi = {
  list: (q: Query) => http.get<Paged<ExamListItem>>("/exams", q),
  get: (id: string) => http.get<ExamDetail>(`/exams/${id}`),
  create: (body: ExamDetailsBody & { durationMinutes: number; passPercentage: number | null; scoreVisibility: string; reviewPolicy: string }) =>
    http.post<ExamDetail>("/exams", body),
  update: (id: string, body: ExamDetailsBody & { rowVersion: string }) => http.put<ExamDetail>(`/exams/${id}`, body),
  remove: (id: string, force = false) => http.delete<void>(`/exams/${id}${force ? "?force=true" : ""}`),
  clone: (id: string, body: { code?: string; name?: string }) => http.post<ExamDetail>(`/exams/${id}/clone`, body),
  deleteCheck: (examIds: string[]) => http.post<ExamDeleteCheck[]>("/exams/delete-check", { examIds }),
  bulkDelete: (examIds: string[], force: boolean) =>
    http.post<{ deleted: number; deletedAttempts: number }>("/exams/bulk-delete", { examIds, force }),
  close: (id: string, forceSubmitInProgress: boolean) => http.post<ExamDetail>(`/exams/${id}/close`, { forceSubmitInProgress }),
  reopen: (id: string) => http.post<ExamDetail>(`/exams/${id}/reopen`),
  setReviewPolicy: (id: string, reviewPolicy: ReviewPolicy) => http.patch<ExamDetail>(`/exams/${id}/review-policy`, { reviewPolicy }),
  assignments: (id: string) => http.get<Assignments>(`/exams/${id}/assignments`),
  setClassroomReviewPolicy: (id: string, classroomId: string, reviewPolicy: ReviewPolicy | null) =>
    http.patch<Assignments>(`/exams/${id}/classrooms/${classroomId}/review-policy`, { reviewPolicy }),
  /** Gán / bỏ gán một dòng (D-78). Gán dòng đã có: 200, giữ nguyên cài đặt. Bỏ dòng cuối của đề đã phát hành: NO_ASSIGNMENTS. */
  assignClassroom: (id: string, classroomId: string) => http.post<Assignments>(`/exams/${id}/assignments/classrooms/${classroomId}`),
  unassignClassroom: (id: string, classroomId: string) => http.delete<Assignments>(`/exams/${id}/assignments/classrooms/${classroomId}`),
  updateAssignedClassroom: (id: string, classroomId: string, body: AssignedClassroomInput) =>
    http.patch<Assignments>(`/exams/${id}/assignments/classrooms/${classroomId}`, body),
  assignUser: (id: string, userId: string) => http.post<Assignments>(`/exams/${id}/assignments/users/${userId}`),
  unassignUser: (id: string, userId: string) => http.delete<Assignments>(`/exams/${id}/assignments/users/${userId}`),
  updateAssignedUser: (id: string, userId: string, body: AssignedUserInput) =>
    http.patch<Assignments>(`/exams/${id}/assignments/users/${userId}`, body),
  setAccessMode: (id: string, accessMode: AccessMode) => http.patch<Assignments>(`/exams/${id}/assignments/access-mode`, { accessMode }),
  /** Ghi đè cả danh sách gán: chỉ dùng lúc vừa tạo đề. accessMode (tùy chọn): đổi luôn chế độ người được thi trong cùng lần lưu. */
  setAssignments: (id: string, next: { groupIds: string[]; userIds: string[]; classroomIds: string[]; accessMode?: AccessMode }) =>
    http.put<Assignments>(`/exams/${id}/assignments`, next),
  userOverrides: (id: string, q: Query) => http.get<Paged<UserOverride>>(`/exams/${id}/user-overrides`, q),
  setUserOverride: (id: string, userId: string, extraAttempts: number, note?: string) =>
    http.put(`/exams/${id}/user-overrides/${userId}`, { extraAttempts, note }),
  answerKeyCorrections: (id: string) => http.get<AnswerKeyCorrection[]>(`/exams/${id}/answer-key-corrections`),

  createVersion: (id: string, copyFromVersionId?: string) => http.post<VersionDetail>(`/exams/${id}/versions`, { copyFromVersionId }),
  version: (id: string, versionId: string) => http.get<VersionDetail>(`/exams/${id}/versions/${versionId}`),
  /** Sửa chữ của phiên bản đang phát hành: tạo bản nháp mới mang chữ đã sửa và trả về bản nháp đó (D-79). */
  reviseContent: (id: string, versionId: string, questions: QuestionContentRevision[]) =>
    http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/content-revisions`, { questions }),
  updateVersion: (id: string, versionId: string, body: { durationMinutes: number; passPercentage: number | null; scoreVisibility: string; reviewPolicy: string; shuffleQuestions: boolean; shuffleOptions: boolean; essayGradingMode?: EssayGradingMode; rowVersion: string }) =>
    http.put<VersionDetail>(`/exams/${id}/versions/${versionId}`, body),
  deleteVersion: (id: string, versionId: string) => http.delete<void>(`/exams/${id}/versions/${versionId}`),
  addPoolRule: (id: string, versionId: string, body: PoolRuleInput) =>
    http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/pool-rules`, body),
  refreshPoolRule: (id: string, versionId: string, ruleId: string) =>
    http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/pool-rules/${ruleId}/refresh`),
  removePoolRule: (id: string, versionId: string, ruleId: string) =>
    http.delete<VersionDetail>(`/exams/${id}/versions/${versionId}/pool-rules/${ruleId}`),
  getMatrixStats: (id: string, versionId: string, q: MatrixStatsQuery) =>
    http.get<MatrixStats>(`/exams/${id}/versions/${versionId}/matrix-stats`, q),
  matrixDraw: (id: string, versionId: string, body: MatrixDrawInput) =>
    http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/matrix-draw`, body),
  preview: (id: string, versionId: string) => http.get<ExamPreview>(`/exams/${id}/versions/${versionId}/preview`),
  previewPublished: (id: string) => http.get<ExamPreview>(`/exams/${id}/preview`),
  validate: (id: string, versionId: string) => http.post<PublishValidation>(`/exams/${id}/versions/${versionId}/validate`),
  publish: (id: string, versionId: string) => http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/publish`),
  /** score null = chưa có điểm, cân đối sau ở trang soạn đề (D-82). */
  addQuestions: (id: string, versionId: string, questionIds: string[], score?: number | null) =>
    http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/questions`, { questionIds, score }),
  /** Mỗi câu một điểm riêng (nhập đề từ file). */
  addScoredQuestions: (id: string, versionId: string, items: { questionId: string; score: number | null }[]) =>
    http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/questions`, { items }),
  updateScores: (id: string, versionId: string, body: VersionScoresInput) =>
    http.put<VersionDetail>(`/exams/${id}/versions/${versionId}/scores`, body),
  setQuestionScore: (id: string, versionId: string, examQuestionId: string, score: number) =>
    http.patch<VersionDetail>(`/exams/${id}/versions/${versionId}/questions/${examQuestionId}`, { score }),
  removeQuestion: (id: string, versionId: string, examQuestionId: string) =>
    http.delete<VersionDetail>(`/exams/${id}/versions/${versionId}/questions/${examQuestionId}`),
  reorder: (id: string, versionId: string, examQuestionIds: string[]) =>
    http.put<VersionDetail>(`/exams/${id}/versions/${versionId}/questions/order`, { examQuestionIds }),
  sync: (id: string, versionId: string, examQuestionIds?: string[]) =>
    http.post<VersionDetail>(`/exams/${id}/versions/${versionId}/questions/sync`, { examQuestionIds }),
  correctAnswerKey: (id: string, versionId: string, examQuestionId: string, body: { correctOptionCodes?: string[]; acceptedAnswers?: string[]; correctAnswerNumber?: number; numericTolerance?: number; reason: string }) =>
    http.post<RegradeSummary>(`/exams/${id}/versions/${versionId}/questions/${examQuestionId}/answer-key`, body),
  voidQuestion: (id: string, versionId: string, examQuestionId: string, reason: string) =>
    http.post<RegradeSummary>(`/exams/${id}/versions/${versionId}/questions/${examQuestionId}/void`, { reason }),
};

export const studentApi = {
  exams: (q: Query) => http.get<Paged<StudentExamItem>>("/student/exams", q),
  classes: () => http.get<MyClassroom[]>("/student/classes"),
  categories: () => http.get<Category[]>("/student/categories"),
  categoryScores: () => http.get<StudentCategoryScore[]>("/student/category-scores"),
  /** Các mục của Phòng luyện (D-49). */
  practiceRoom: () => http.get<StudentPracticeSection[]>("/student/practice-room"),
  exam: (id: string) => http.get<StudentExamDetail>(`/student/exams/${id}`),
  examBySlug: (slug: string) => http.get<StudentExamDetail>(`/student/exams/by-slug/${encodeURIComponent(slug)}`),
  start: (id: string) => http.post<Attempt>(`/student/exams/${id}/start`),
  attempt: (id: string) => http.get<Attempt>(`/student/attempts/${id}`),
  saveAnswers: (id: string, answers: SaveAnswerItem[]) =>
    http.put<SaveAnswersResponse>(`/student/attempts/${id}/answers`, { answers }, { timeout: EXAM_WRITE_TIMEOUT_MS }),
  events: (id: string, events: { type: AttemptEventType; clientTime: string; detail?: string }[]) =>
    http.post<{ accepted: number }>(`/student/attempts/${id}/events`, { events }),
  /** Tổng thời gian (giây, cộng dồn) từng câu hiện trên màn hình; chỉ để xem lại bài. Có thời gian chờ vì lệnh nộp đợi nó. */
  questionTimes: (id: string, items: { questionId: string; seconds: number }[]) =>
    http.post<{ updated: number }>(`/student/attempts/${id}/question-times`, { items }, { timeout: EXAM_WRITE_TIMEOUT_MS }),
  submit: (id: string) => http.post<StudentResult>(`/student/attempts/${id}/submit`, undefined, { timeout: EXAM_WRITE_TIMEOUT_MS }),
  result: (id: string) => http.get<StudentResult>(`/student/attempts/${id}/result`),
  /** Ảnh bài làm câu tự luận (D-80); mỗi lệnh trả lại toàn bộ ảnh của câu. */
  uploadAnswerImage: (id: string, questionId: string, file: File) => {
    const form = new FormData();
    form.append("file", file);
    return request<AnswerImage[]>({ method: "POST", url: `/student/attempts/${id}/questions/${questionId}/images`, data: form, timeout: 120_000 });
  },
  deleteAnswerImage: (id: string, questionId: string, imageId: string) =>
    http.delete<AnswerImage[]>(`/student/attempts/${id}/questions/${questionId}/images/${imageId}`),
  reorderAnswerImages: (id: string, questionId: string, imageIds: string[]) =>
    http.put<AnswerImage[]>(`/student/attempts/${id}/questions/${questionId}/images/order`, { imageIds }),
  /** File .md bài làm của chính học sinh, không có đáp án hay điểm từng câu. */
  submissionFile: (id: string) => downloadFile(`/student/results/${id}/submission-file`, undefined, "bai-lam.md"),
  openHint: (id: string, questionId: string) => http.post<OpenedHint>(`/student/attempts/${id}/questions/${questionId}/hint`),
  createPractice: (id: string, questionId: string) => http.post<PersonalPractice>(`/student/attempts/${id}/questions/${questionId}/practice`),
  createAttemptPractice: (id: string) => http.post<PersonalPractice>(`/student/attempts/${id}/practice`),
  history: (q: Query) => http.get<Paged<StudentHistoryItem>>("/student/history", q),
  monthSummary: (classId: string, month: string) =>
    http.get<StudentMonthSummary>(`/student/classes/${classId}/month-summary`, { month }),
  leaderboard: (month: string) => http.get<StudentLeaderboard>("/student/leaderboard", { month }),
  questionReports: (attemptId: string) => http.get<MyQuestionReport[]>(`/student/attempts/${attemptId}/question-reports`),
  reportQuestion: (attemptId: string, body: { questionOrder: number; reason: QuestionReportReason; note?: string }) =>
    http.post<MyQuestionReport>(`/student/attempts/${attemptId}/question-reports`, body),
  attendance: (classId: string, month: string) =>
    http.get<AttendanceStudentHistory>(`/student/attendance/classes/${classId}/history`, { month }),
};

export const adminApi = {
  dashboard: () => http.get<Dashboard>("/admin/dashboard"),
  dashboardInsights: (year: number, month: number) => http.get<DashboardInsights>("/admin/dashboard/insights", { year, month }),
  attempts: (examId: string, q: Query) => http.get<Paged<AdminAttemptRow>>(`/admin/exams/${examId}/attempts`, q),
  attempt: (id: string) => http.get<AdminAttemptDetail>(`/admin/attempts/${id}`),
  extend: (id: string, minutes: number, reason: string) => http.post<AdminAttemptDetail>(`/admin/attempts/${id}/extend`, { minutes, reason }),
  forceSubmit: (id: string, reason: string) => http.post<AdminAttemptDetail>(`/admin/attempts/${id}/force-submit`, { reason }),
  cancel: (id: string, reason: string) => http.post<AdminAttemptDetail>(`/admin/attempts/${id}/cancel`, { reason }),
  results: (examId: string, q: Query) => http.get<Paged<AdminResultRow>>(`/admin/exams/${examId}/results`, q),
  resultMatrix: (
    examId: string,
    q: { versionId?: string; sortBy?: "totalScore" | "userName"; sortDir?: "asc" | "desc"; page?: number; pageSize?: number },
  ) => http.get<ResultMatrix>(`/admin/exams/${examId}/results/matrix`, q),
  questionStats: (examId: string, versionId?: string) =>
    http.get<QuestionStat[]>("/admin/reports/question-statistics", { examId, versionId }),
  auditLogs: (q: Query) => http.get<Paged<AuditLog>>("/admin/audit-logs", q),
  essayGrading: (q: Query) => http.get<EssayGradingOverview>("/admin/essay-grading", q),
  essayGradingPendingCount: () => http.get<number>("/admin/essay-grading/pending-count"),
  essayGradingStudents: (examId: string, q: Query) => http.get<EssayGradingStudents>(`/admin/essay-grading/${examId}/students`, q),
  manualGrading: (examId: string, q: Query) => http.get<Paged<ManualGradingItem>>(`/admin/exams/${examId}/manual-grading`, q),
  /** Tự lưu điểm (D-96). `expectedGradedAt`: giờ chấm đang thấy, null = chưa chấm; khác trên server thì trả 409 GRADE_CHANGED. */
  manualGrade: (attemptId: string, attemptQuestionId: string, score: number, comment: string | null, expectedGradedAt: string | null) =>
    http.post<ManualGradeResult>(`/admin/attempts/${attemptId}/questions/${attemptQuestionId}/manual-grade`, { score, comment, autosave: true, expectedGradedAt }),

  /** Gửi lại email bài nộp cho giáo viên chủ nhiệm hiện tại (D-80). */
  resendSubmissionEmail: (attemptId: string) =>
    http.post<{ emailStatus: SubmissionEmailStatus; queuedCount: number }>(`/admin/attempts/${attemptId}/submission-email/resend`),

  exportResults: (examId: string, official: boolean) =>
    downloadFile(`/admin/exams/${examId}/results/export`, { official }, "ket-qua.xlsx"),
};

/** Quản lý Phòng luyện (D-49). */
export const practiceRoomApi = {
  sections: () => http.get<PracticeSection[]>("/practice-room/sections"),
  create: (body: { name: string; description: string | null; isActive: boolean; parentId?: string | null }) =>
    http.post<PracticeSection>("/practice-room/sections", body),
  update: (id: string, body: { name: string; description: string | null; isActive: boolean; rowVersion: string }) =>
    http.put<PracticeSection>(`/practice-room/sections/${id}`, body),
  remove: (id: string) => http.delete<void>(`/practice-room/sections/${id}`),
  /** Thứ tự các mục cùng cấp: parentId null = các mục gốc. */
  reorder: (sectionIds: string[], parentId: string | null = null) =>
    http.put<PracticeSection[]>("/practice-room/sections/order", { sectionIds, parentId }),
  exams: (id: string, q: Query) => http.get<Paged<PracticeRoomExam>>(`/practice-room/sections/${id}/exams`, q),
  candidates: (id: string, q: Query) => http.get<Paged<PracticeRoomExam>>(`/practice-room/sections/${id}/candidates`, q),
  addExams: (id: string, examIds: string[]) =>
    http.post<PracticeSectionChange>(`/practice-room/sections/${id}/exams`, { examIds }),
  removeExams: (id: string, examIds: string[]) =>
    http.post<PracticeSectionChange>(`/practice-room/sections/${id}/exams/remove`, { examIds }),
  /** position tính từ 1. */
  moveExam: (id: string, examId: string, position: number) =>
    http.put<void>(`/practice-room/sections/${id}/exams/${examId}/position`, { position }),
};

export const videosApi = {
  /** File mẫu thêm video từ Excel (D-44). */
  importTemplate: () => downloadFile("/videos/import/template", undefined, "mau-import-video.xlsx"),
  /** dryRun: chỉ kiểm tra. Tất cả hoặc không: có dòng lỗi thì không thêm video nào. */
  import: (file: File, dryRun: boolean) => {
    const form = new FormData();
    form.append("file", file);
    return http.post<VideoImportResult>(`/videos/import?dryRun=${dryRun}`, form);
  },
  list: (query?: VideoListQuery) =>
    http.get<Paged<VideoLesson>>("/videos", query),
  get: (id: string) =>
    http.get<VideoLesson>(`/videos/${id}`),
  create: (data: CreateVideoInput) =>
    http.post<VideoLesson>("/videos", data),
  update: (id: string, data: UpdateVideoInput) =>
    http.put<VideoLesson>(`/videos/${id}`, data),
  delete: (id: string) =>
    http.delete<void>(`/videos/${id}`),
  setStatus: (id: string, isActive: boolean) =>
    http.patch<VideoLesson>(`/videos/${id}/status`, { isActive }),
  listForStudent: (query?: VideoListQuery) =>
    http.get<Paged<VideoLesson>>("/student/videos", query),
  /** Tiêu đề / ảnh bìa của video YouTube (server hỏi YouTube oEmbed) để tự điền form. */
  youtubeInfo: (url: string) => http.get<YoutubeVideoInfo>("/videos/youtube-info", { url }),
  getForStudent: (id: string) =>
    http.get<VideoLesson>(`/student/videos/${id}`),
  /** Học viên bấm "Luyện đề" (D-38); restart = true: làm lại, hủy kết quả cũ. */
  startPractice: (id: string, examId: string, restart: boolean) =>
    http.post<VideoPractice>(`/student/videos/${id}/practice`, { examId, restart }),
};


/** Tải file qua Axios (có Authorization) rồi lưu bằng blob; tên file lấy từ Content-Disposition. */
/** Điểm danh + BTVN theo buổi (D-31). Ngày dạng yyyy-MM-dd. */
export const attendanceApi = {
  classes: () => http.get<AttendanceClass[]>("/attendance/classes"),
  session: (classId: string, date: string) => http.get<AttendanceSession>(`/attendance/classes/${classId}/sessions/${date}`),
  save: (classId: string, date: string, data: SaveAttendanceInput) =>
    http.put<SaveAttendanceResult>(`/attendance/classes/${classId}/sessions/${date}`, data),
  reset: (classId: string, date: string) => http.post<AttendanceSession>(`/attendance/classes/${classId}/sessions/${date}/reset`),
  setAttention: (classId: string, studentId: string, flagged: boolean) =>
    http.put<boolean>(`/attendance/classes/${classId}/students/${studentId}/attention`, { flagged }),
  export: (classId: string, date: string) =>
    downloadFile(`/attendance/classes/${classId}/sessions/${date}/export`, undefined, `diem-danh-${date}.xlsx`),
  /** Báo cáo BTVN tháng (month = yyyy-MM): điểm BTVN các buổi, ĐTB, điểm cuối tháng, tổng kết. */
  homeworkReport: (classId: string, month: string) => http.get<HomeworkReport>(`/attendance/classes/${classId}/homework-report`, { month }),
  /** Bảng điểm lớp theo tháng (month = yyyy-MM, D-74). */
  gradebook: (classId: string, month: string) => http.get<ClassGradebook>(`/attendance/classes/${classId}/gradebook`, { month }),
  setMonthlyScore: (classId: string, year: number, month: number, studentId: string, finalScore: number | null) =>
    http.put<HomeworkReport>(`/attendance/classes/${classId}/homework-report/${year}/${month}/students/${studentId}`, { finalScore }),
  exportHomeworkReport: (classId: string, month: string) =>
    downloadFile(`/attendance/classes/${classId}/homework-report/export`, { month }, `btvn-${month}.xlsx`),
  updateContact: (
    classId: string,
    studentId: string,
    data: { parentName: string | null; parentPhone: string | null; studentPhone: string | null; fullName?: string },
  ) =>
    http.put<StudentContact>(`/attendance/classes/${classId}/students/${studentId}/contact`, data),
  history: (classId: string, studentId: string, month: string) =>
    http.get<AttendanceStudentHistory>(`/attendance/classes/${classId}/students/${studentId}/history`, { month }),
};

export async function downloadFile(url: string, params: object | undefined, fallbackName: string): Promise<void> {
  try {
    const response = await apiClient.get<Blob>(url, { params, responseType: "blob" });
    const disposition = String(response.headers["content-disposition"] ?? "");
    const match = /filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i.exec(disposition);
    const fileName = decodeURIComponent(match?.[1] ?? match?.[2] ?? fallbackName);
    const objectUrl = URL.createObjectURL(response.data);
    const link = document.createElement("a");
    link.href = objectUrl;
    link.download = fileName;
    link.click();
    URL.revokeObjectURL(objectUrl);
  } catch (error) {
    throw toApiError(error);
  }
}


/** Gửi tin Zalo cho phụ huynh cả lớp (D-45). */
export const zaloApi = {
  status: () => http.get<ZaloStatus>("/zalo/status"),
  preview: (classId: string, data: ZaloBroadcastInput) => http.post<ZaloPreview>(`/zalo/classes/${classId}/preview`, data),
  create: (classId: string, data: ZaloBroadcastInput) => http.post<ZaloBroadcastCreated>(`/zalo/classes/${classId}/broadcasts`, data),
  list: (classId: string) => http.get<ZaloBroadcast[]>(`/zalo/classes/${classId}/broadcasts`),
  get: (classId: string, broadcastId: string) => http.get<ZaloBroadcastDetail>(`/zalo/classes/${classId}/broadcasts/${broadcastId}`),
  retry: (classId: string, broadcastId: string) => http.post<ZaloBroadcast>(`/zalo/classes/${classId}/broadcasts/${broadcastId}/retry`),
  cancel: (classId: string, broadcastId: string) => http.post<ZaloBroadcast>(`/zalo/classes/${classId}/broadcasts/${broadcastId}/cancel`),
};

/** Câu hỏi bị học sinh báo lỗi (D-46), quyền QuestionReport.Manage. */
export const questionReportsApi = {
  list: (q: Query) => http.get<Paged<ReportedQuestion>>("/question-reports", q),
  openCount: () => http.get<number>("/question-reports/open-count"),
  get: (examQuestionId: string) => http.get<ReportedQuestionDetail>(`/question-reports/${examQuestionId}`),
  resolve: (examQuestionId: string, body: { status: QuestionReportStatus; note?: string }) =>
    http.post<{ changed: number }>(`/question-reports/${examQuestionId}/resolve`, body),
};

/** Mật khẩu cấp 2 của trang Chấm công & lương (D-67). */
export const payrollLockApi = {
  status: () => http.get<{ hasPassword: boolean }>("/payroll/lock"),
  setup: (loginPassword: string, newPassword: string) =>
    http.post<PayrollUnlock>("/payroll/lock/setup", { loginPassword, newPassword }),
  unlock: (password: string) => http.post<PayrollUnlock>("/payroll/lock/unlock", { password }),
  changePassword: (currentPassword: string, newPassword: string) =>
    http.put<PayrollUnlock>("/payroll/lock/password", { currentPassword, newPassword }),
  users: () => http.get<PayrollLockUser[]>("/payroll/lock/users"),
  reset: (userId: string) => http.delete<void>(`/payroll/lock/users/${userId}`),
};

/** Chấm công và bảng lương giáo viên (D-57). */
export const payrollApi = {
  month: (year: number, month: number) => http.get<TimesheetMonth>(`/payroll/months/${year}/${month}`),
  saveCells: (year: number, month: number, cells: { teacherId: string; date: string; sheet: string; value: string }[]) =>
    http.put<{ saved: number; cells: TimesheetCell[] }>(`/payroll/months/${year}/${month}/cells`, { cells }),
  saveAdjustment: (year: number, month: number, teacherId: string, body: { substituteShifts: number; bonus: number; note: string | null }) =>
    http.put<TimesheetAdjustment>(`/payroll/months/${year}/${month}/teachers/${teacherId}`, body),
  clearMonth: (year: number, month: number) => http.delete<number>(`/payroll/months/${year}/${month}`),
  summary: (year: number, month: number) => http.get<PayrollSummary>(`/payroll/months/${year}/${month}/summary`),
  export: (year: number, month: number) =>
    downloadFile(`/payroll/months/${year}/${month}/export`, undefined, `bang-luong-giao-vien-${year}-${String(month).padStart(2, "0")}.xlsx`),
  saveRate: (teacherId: string, body: { mainRate: number; tcRate: number; baseSalary: number; title: string | null; note: string | null }) =>
    http.put<PayrollTeacher>(`/payroll/rates/${teacherId}`, body),
  saveDefaults: (body: { mainRate: number; tcRate: number; applyToAll: boolean }) => http.put<PayrollDefaults>("/payroll/defaults", body),
  mine: (year: number, month: number) => http.get<MyPayslip>(`/payroll/me/${year}/${month}`),
  saveMyCells: (year: number, month: number, cells: { date: string; sheet: TimesheetSheet; value: string }[]) =>
    http.put<{ saved: number; cells: TimesheetCell[] }>(`/payroll/me/${year}/${month}/cells`, { cells }),
  saveMyNote: (year: number, month: number, note: string | null) =>
    http.put<TimesheetAdjustment>(`/payroll/me/${year}/${month}/note`, { note }),
};

/** Thời khóa biểu giảng dạy (D-57). */
export const timetableApi = {
  get: (week: string) => http.get<Timetable>("/timetable", { week }),
  mine: (week: string) => http.get<Timetable>("/timetable/me", { week }),
  staff: () => http.get<StaffMember[]>("/timetable/staff"),
  create: (body: TimetableSlotInput) => http.post<TimetableSlot>("/timetable/slots", body),
  update: (id: string, body: TimetableSlotInput) => http.put<TimetableSlot>(`/timetable/slots/${id}`, body),
  remove: (id: string) => http.delete<void>(`/timetable/slots/${id}`),
  saveShifts: (shifts: TimetableShift[], fromWeek: string) => http.put<TimetableShift[]>(`/timetable/shifts?fromWeek=${fromWeek}`, { shifts }),
  saveLayout: (layout: TimetableLayout, fromWeek: string) => http.put<TimetableLayout>(`/timetable/layout?fromWeek=${fromWeek}`, layout),
  clear: (week: string, level: SchoolLevel) => http.delete<number>(`/timetable/slots?week=${week}&level=${level}`),
  startWeek: (week: string) => http.post<number>(`/timetable/start-week?week=${week}`),
  copyWeek: (fromWeek: string, toWeek: string, level: SchoolLevel) => http.post<number>("/timetable/copy-week", { fromWeek, toWeek, level }),
};

export const accountingApi = {
  overview: (year: number, month: number) => http.get<AccountingOverview>("/accounting/overview", { year, month }),
  history: (studentId: string, year: number, month: number) =>
    http.get<TuitionHistory>(`/accounting/students/${studentId}/history`, { year, month }),
  updateProfile: (studentId: string, year: number, month: number, body: { discountLevel: number; note: string | null }) =>
    http.put<TuitionHistory>(`/accounting/students/${studentId}/profile?year=${year}&month=${month}`, body),
  /** Chỉ gửi ô vừa sửa: thiếu trường thì server giữ nguyên, chuỗi rỗng thì xóa (D-97). */
  updateParent: (studentId: string, body: { parentName?: string; parentPhone?: string }) =>
    http.patch<TuitionParent>(`/accounting/students/${studentId}/parent`, body),
  updatePayment: (studentId: string, year: number, month: number, view: { year: number; month: number }, body: TuitionPaymentInput) =>
    http.put<TuitionHistory>(`/accounting/students/${studentId}/payments/${year}/${month}?viewYear=${view.year}&viewMonth=${view.month}`, body),
  saveLevels: (body: TuitionLevels) => http.put<TuitionLevels>("/accounting/levels", body),
  export: (year: number, month: number) =>
    downloadFile("/accounting/export", { year, month }, `ke-toan-${year}-${String(month).padStart(2, "0")}.xlsx`),
  createLedger: (body: { date: string; kind: LedgerKind; content: string; amount: number }) => http.post<LedgerEntry>("/accounting/ledger", body),
};
