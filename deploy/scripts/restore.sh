#!/usr/bin/env bash
# Khôi phục database từ một file .dump (docs/09-van-hanh.md mục 6).
#   deploy/scripts/restore.sh --target <database> [--replace] [--with-media] <file.dump>
# - <file.dump>: tên file trong BACKUP_DIR, hoặc đường dẫn (bản chép từ máy khác về). Nhận cả before-update-*.dump.
# - Khôi phục vào một database tạm trước, xong hết mới đổi tên thành --target: file hỏng thì dữ liệu đang có không bị đụng tới.
# - --target đã tồn tại thì phải có --replace. Database cũ không bị xóa mà đổi tên thành <target>_truoc_<thời gian>.
# - --with-media: chép ảnh còn thiếu từ BACKUP_DIR/media về MEDIA_DIR (chỉ thêm, không ghi đè), rồi đặt lại quyền.
# Đè lên database đang chạy: docker compose stop api, chạy script với --replace --with-media, rồi docker compose up -d,
# sau đó dùng chức năng gia hạn cho các lượt thi bị ảnh hưởng.
set -euo pipefail

cd "$(dirname "$0")/../.."
# shellcheck source=deploy/scripts/lib.sh
source deploy/scripts/lib.sh
load_config

usage() {
  echo "Dùng: $0 --target <database> [--replace] [--with-media] <file.dump>" >&2
  exit 2
}

TARGET=""
REPLACE=""
WITH_MEDIA=""
FILE=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --target) [[ $# -ge 2 ]] || usage; TARGET=$2; shift 2 ;;
    --replace) REPLACE=1; shift ;;
    --with-media) WITH_MEDIA=1; shift ;;
    -*) usage ;;
    *) [[ -z "$FILE" ]] || usage; FILE=$1; shift ;;
  esac
done
[[ -n "$TARGET" && -n "$FILE" ]] || usage
check_db_name "$TARGET"
case "$TARGET" in postgres | template0 | template1) die "không khôi phục vào database hệ thống $TARGET" ;; esac
[[ "$FILE" == */* ]] || FILE="$BACKUP_DIR_HOST/$FILE"
[[ -s "$FILE" ]] || die "không thấy file $FILE, hoặc file rỗng"

EXISTS=""
if db_exists "$TARGET"; then
  EXISTS=1
  [[ -n "$REPLACE" ]] || die "database $TARGET đã có. Thêm --replace nếu chắc chắn muốn thay"
fi
if [[ "$TARGET" == "$DB" && -n "$(docker compose ps --status running -q api)" ]]; then
  die "API đang chạy trên database này. Dừng trước: docker compose stop api"
fi

STARTED=$SECONDS
STAMP=$(date -u +%Y%m%d_%H%M%S)
BASE=${TARGET:0:41} # tên database của PostgreSQL dài tối đa 63 ký tự, chừa chỗ cho phần đuôi
TEMP="${BASE}_tam_${STAMP}"
drop_temp() { pg_sql postgres -v temp="$TEMP" <<<'DROP DATABASE IF EXISTS :"temp" WITH (FORCE);' 2>/dev/null || true; }
trap drop_temp EXIT

log "khôi phục $FILE vào database tạm $TEMP"
pg_sql postgres -v temp="$TEMP" <<<'CREATE DATABASE :"temp" TEMPLATE template0;'
# Bỏ phần quyền trong file: máy này có thể chưa có tài khoản riêng của API, khi đó lệnh GRANT làm hỏng cả lần khôi phục
pg_exec pg_restore -U "$DB_USER" -d "$TEMP" --no-owner --no-privileges --exit-on-error < "$FILE"
# Bản dump không kèm số liệu thống kê, thiếu thì truy vấn đầu tiên chạy chậm
pg_sql "$TEMP" <<<'ANALYZE;'

# Đổi tên trong một transaction: hoặc xong cả hai, hoặc giữ nguyên như cũ
OLD="${BASE}_truoc_${STAMP}"
if [[ -n "$EXISTS" ]]; then
  pg_sql postgres -v target="$TARGET" -v temp="$TEMP" -v old="$OLD" >/dev/null <<'SQL'
SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = :'target' AND pid <> pg_backend_pid();
BEGIN;
ALTER DATABASE :"target" RENAME TO :"old";
ALTER DATABASE :"temp" RENAME TO :"target";
COMMIT;
SQL
else
  pg_sql postgres -v target="$TARGET" -v temp="$TEMP" <<<'ALTER DATABASE :"temp" RENAME TO :"target";'
fi

# Tạo tài khoản của API nếu chưa có và cấp lại quyền; thiếu bước này thì API không đọc được database vừa khôi phục
if [[ "$TARGET" == "$DB" ]]; then
  docker compose run --rm --no-deps -T db-role
fi

if [[ -n "$WITH_MEDIA" ]]; then
  bash deploy/scripts/media-sync.sh "$BACKUP_DIR_HOST/media" "$MEDIA_DIR_HOST"
  docker compose run --rm --no-deps media-init
fi

log "khôi phục xong $TARGET trong $((SECONDS - STARTED)) giây"
if [[ -n "$EXISTS" ]]; then
  echo "Database cũ được giữ với tên $OLD. Kiểm tra xong, không cần nữa thì xóa:"
  echo "  docker compose exec -T postgres dropdb -U $DB_USER $OLD"
fi
