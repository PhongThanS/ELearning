#!/usr/bin/env bash
# Thử khôi phục (mỗi tháng, docs/09-van-hanh.md mục 6): khôi phục bản sao lưu mới nhất vào <database>_restore_test,
# kiểm tra dữ liệu và ảnh, in thời gian, rồi xóa database thử. Không đụng tới database đang chạy.
#   deploy/scripts/restore-test.sh [--keep] [file.dump]
# Chạy được cả trên máy chứa bản sao: ở đó chỉ cần service postgres, BACKUP_DIR trỏ tới thư mục bản sao.
set -euo pipefail

cd "$(dirname "$0")/../.."
# shellcheck source=deploy/scripts/lib.sh
source deploy/scripts/lib.sh
load_config

KEEP=""
FILE=""
for arg in "$@"; do
  case "$arg" in
    --keep) KEEP=1 ;;
    -*) echo "Dùng: $0 [--keep] [file.dump]" >&2; exit 2 ;;
    *) FILE=$arg ;;
  esac
done

check_db_name "$DB"
TARGET="${DB:0:50}_restore_test" # tối đa 63 ký tự; dài hơn thì PostgreSQL tự cắt, có thể thành đúng tên database đang chạy
[[ "$TARGET" != "$DB" ]] || die "DB_NAME trùng tên database thử ($TARGET), script này sẽ xóa mất database đang chạy"
finish() {
  local code=$?
  if [[ -z "$KEEP" ]]; then
    pg_sql postgres -v target="$TARGET" <<<'DROP DATABASE IF EXISTS :"target" WITH (FORCE);' 2>/dev/null || true
  fi
  [[ $code -eq 0 ]] || notify "Thử khôi phục bản sao lưu thất bại (mã $code): ${FILE:-chưa có file}"
}
trap finish EXIT

if [[ -z "$FILE" ]]; then
  # Tên file có mốc thời gian UTC nên sắp xếp theo tên là theo thời gian
  FILE=$(LC_ALL=C ls -1 "$BACKUP_DIR_HOST" | grep -E "^${DB//./\\.}_auto_[0-9]{8}T[0-9]{6}Z\.dump$" | tail -n 1) \
    || die "chưa có bản sao lưu nào trong $BACKUP_DIR_HOST"
fi
[[ "$FILE" == */* ]] || FILE="$BACKUP_DIR_HOST/$FILE"

pg_sql postgres -v target="$TARGET" <<<'DROP DATABASE IF EXISTS :"target" WITH (FORCE);' 2>/dev/null
STARTED=$SECONDS
deploy/scripts/restore.sh --target "$TARGET" "$FILE"
ELAPSED=$((SECONDS - STARTED))

# Số dòng của mọi bảng, mỗi dòng "bảng|số dòng"
row_counts() {
  pg_sql "$1" <<'SQL'
SELECT tablename || '|' || (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', schemaname, tablename), false, true, '')))[1]::text
FROM pg_tables WHERE schemaname = 'public' ORDER BY tablename COLLATE "C";
SQL
}
count_of() { awk -F'|' -v t="$1" '$1 == t { print $2 }' <<<"$RESTORED"; }

RESTORED=$(row_counts "$TARGET")
EXPECTED_TABLES=$(pg_exec pg_restore --list < "$FILE" | grep -c ' TABLE public ' || true)
TABLES=$(grep -c '|' <<<"$RESTORED" || true)
echo "Số bảng: $EXPECTED_TABLES trong file, $TABLES sau khi khôi phục"
[[ "$TABLES" -gt 0 && "$TABLES" == "$EXPECTED_TABLES" ]] || die "thiếu bảng sau khi khôi phục"
for table in Users Questions Exams ExamAttempts AttemptAnswers ExamResults __EFMigrationsHistory; do
  printf '  %-24s %s dòng\n' "$table" "$(count_of "$table")"
done
for table in Users __EFMigrationsHistory; do
  [[ "$(count_of "$table")" -gt 0 ]] || die "bảng $table rỗng sau khi khôi phục"
done

# Khác nhau là bình thường nếu có người dùng sau lúc sao lưu; để người vận hành tự đánh giá
if [[ "$TARGET" != "$DB" ]] && db_exists "$DB"; then
  DIFFERENT=$(diff <(row_counts "$DB") <(echo "$RESTORED") | sed -n 's/^</  đang chạy:/p; s/^>/  bản sao:  /p' || true)
  echo "Bảng có số dòng khác database đang chạy (thay đổi sau lúc sao lưu):"
  echo "${DIFFERENT:-  không có}"
fi

# Mọi ảnh mà bản khôi phục nhắc tới phải có trong bản sao ảnh (D-27, D-80, D-95)
IMAGES=$(pg_sql "$TARGET" <<'SQL'
SELECT left("Sha256", 2) || '/' || "Sha256" FROM "MediaFiles"
UNION ALL SELECT 'answers/' || "StorageKey" FROM "AttemptAnswerImages"
UNION ALL SELECT 'answers/' || "StorageKey" FROM "AttemptAnswerGradedImages";
SQL
)
TOTAL=0
MISSING=0
while IFS= read -r image; do
  [[ -n "$image" ]] || continue
  TOTAL=$((TOTAL + 1))
  if [[ ! -s "$BACKUP_DIR_HOST/media/$image" ]]; then
    MISSING=$((MISSING + 1))
    echo "thiếu ảnh $image trong $BACKUP_DIR_HOST/media" >&2
  fi
done <<<"$IMAGES"
echo "Ảnh: $TOTAL trong database, thiếu $MISSING trong bản sao"
[[ $MISSING -eq 0 ]] || die "bản sao thiếu $MISSING ảnh"

log "THỬ KHÔI PHỤC ĐẠT: $FILE, $ELAPSED giây. Ghi kết quả này vào sổ vận hành."
