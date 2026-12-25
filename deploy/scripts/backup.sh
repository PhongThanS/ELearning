#!/usr/bin/env bash
# Sao lưu PostgreSQL và ảnh (docs/09-van-hanh.md mục 6). Không nhận tham số:
#   deploy/scripts/backup.sh
# Mỗi lần chạy: pg_dump → đọc lại toàn bộ file để kiểm tra → xóa bớt bản cũ → chép ảnh mới → chép sang nơi khác
# (khi đặt BACKUP_OFFSITE_TARGET). Lỗi ở bất kỳ bước nào thì gửi cảnh báo và thoát khác 0.
# Lịch chạy: mỗi 15 phút, 5 phút trong ngày thi. Trên Linux tạo /etc/cron.d/elearning-backup:
#   */15 * * * * root cd /opt/elearning && deploy/scripts/backup.sh >> backups/backup.log 2>&1
set -euo pipefail

# Tác vụ Windows của bản SQL Server cũ vẫn có thể gọi "backup.sh full|diff|log": dừng trước khi đụng tới bất cứ thứ gì
if [[ $# -gt 0 ]]; then
  echo "backup.sh không nhận tham số (nhận được: $*). Kiểu full / diff / log là của bản SQL Server cũ: không làm gì cả." >&2
  echo "Nếu lệnh này do tác vụ định kỳ cũ gọi thì gỡ tác vụ đó, xem docs/09-van-hanh.md mục 6." >&2
  exit 2
fi

cd "$(dirname "$0")/../.."
# shellcheck source=deploy/scripts/lib.sh
source deploy/scripts/lib.sh
load_config

PARTIAL="" # file đang ghi dở của lần chạy này; chỉ đặt sau khi giữ khóa để không xóa nhầm của lần chạy khác
FAILED_MARK="$BACKUP_DIR_HOST/.backup-failed"
STEP="chuẩn bị"

# Vẫn lỗi như lần trước thì tối đa mỗi giờ báo một lần; log thì lần nào cũng ghi
finish() {
  local code=$?
  [[ -z "$PARTIAL" ]] || rm -f -- "$BACKUP_DIR_HOST/$PARTIAL"
  if [[ $code -eq 0 ]]; then
    return
  fi
  log "THẤT BẠI (mã $code) ở bước: $STEP"
  if [[ -z "$(find "$FAILED_MARK" -mmin -60 2>/dev/null)" ]]; then
    notify "Sao lưu thất bại (mã $code) ở bước: $STEP. Xem backup.log trên máy chủ."
    touch "$FAILED_MARK" 2>/dev/null || true
  fi
}
trap finish EXIT

mkdir -p "$BACKUP_DIR_HOST"
umask 077 # mọi thứ tạo từ đây trở đi (ảnh bài làm, bản chép sang ổ khác) chỉ chủ đọc được
STALE=(-mmin +60)
if command -v flock >/dev/null; then
  exec 9>"$BACKUP_DIR_HOST/.backup.lock"
  flock -n 9 || { log "lần sao lưu trước chưa xong, bỏ qua lần này"; exit 0; }
  STALE=()
fi

STEP="kiểm tra DB_NAME"
check_db_name "$DB"

STEP="dọn file dở"
# Lần trước bị kill -9 hoặc máy mất điện thì file dở còn lại. Đang giữ khóa nên không file nào thuộc về một lần đang chạy.
# Không có flock (Git Bash trên Windows) thì chỉ xóa file đã một giờ không được ghi thêm.
find "$BACKUP_DIR_HOST" -maxdepth 1 -type f -name ".${DB}_auto_*.dump.partial" ${STALE[@]+"${STALE[@]}"} -print -delete \
  | while IFS= read -r file; do log "xóa file dở của lần sao lưu trước: ${file##*/}"; done

STEP="kiểm tra dung lượng trống"
# Bản sao lưu làm đầy ổ đĩa thì PostgreSQL cũng dừng theo
MIN_FREE_MB=$(env_value BACKUP_MIN_FREE_MB 1024)
FREE_MB=$(df -Pk "$BACKUP_DIR_HOST" | tail -n 1 | awk '{ print int($(NF - 2) / 1024) }')
(( FREE_MB >= MIN_FREE_MB )) || die "ổ chứa $BACKUP_DIR_HOST chỉ còn $FREE_MB MB, cần ít nhất $MIN_FREE_MB MB"

STEP="pg_dump"
NAME="${DB}_auto_$(date -u +%Y%m%dT%H%M%SZ).dump"
PARTIAL=".$NAME.partial"
log "sao lưu $DB → $NAME"
STARTED=$SECONDS
# File chứa dữ liệu cá nhân: chỉ chủ thư mục đọc được. Tên tạm có dấu chấm đầu nên monitor và bước chép không thấy file dở.
# shellcheck disable=SC2016
pg_exec sh -c 'umask 077
  pg_dump -U "$1" -d "$2" -Fc --lock-wait-timeout=60000 -f "/backups/$3" || exit
  chown "$(stat -c %u:%g /backups)" "/backups/$3" 2>/dev/null || true' sh "$DB_USER" "$DB" "$PARTIAL"

STEP="kiểm tra file vừa sao lưu"
[[ -s "$BACKUP_DIR_HOST/$PARTIAL" ]] || die "không thấy file ở $BACKUP_DIR_HOST: BACKUP_DIR trong .env khác thư mục đang gắn vào container postgres"
# "pg_restore --list" chỉ đọc phần đầu file nên không thấy file bị cụt; -f /dev/null đọc và giải nén toàn bộ
pg_exec pg_restore -f /dev/null "/backups/$PARTIAL"
pg_exec pg_restore --list "/backups/$PARTIAL" | grep ' TABLE DATA public Users ' >/dev/null || die "bản sao lưu không có bảng Users: sai DB_NAME?"
mv "$BACKUP_DIR_HOST/$PARTIAL" "$BACKUP_DIR_HOST/$NAME"
log "đã có $NAME ($(wc -c < "$BACKUP_DIR_HOST/$NAME" | tr -d ' ') byte, $((SECONDS - STARTED)) giây)"

STEP="xóa bớt bản cũ"
KEEP=("$DB" "$(env_value BACKUP_KEEP_HOURS 48)" "$(env_value BACKUP_KEEP_DAYS 30)")
bash deploy/scripts/prune-backups.sh "$BACKUP_DIR_HOST" "${KEEP[@]}"

# Chép ảnh SAU database: mọi ảnh mà bản sao lưu nhắc tới đều đã có trong bản sao ảnh
STEP="chép ảnh"
bash deploy/scripts/media-sync.sh "$MEDIA_DIR_HOST" "$BACKUP_DIR_HOST/media"

OFFSITE=$(env_value BACKUP_OFFSITE_TARGET)
if [[ -n "$OFFSITE" ]]; then
  STEP="chép sang $OFFSITE (bản trên máy này đã xong)"
  if [[ "$OFFSITE" =~ ^([^/:@]+@[^/:]+):(/.+)$ ]]; then
    command -v rsync >/dev/null || die "cần cài rsync ở cả hai máy (apt install rsync)"
    # Máy khác qua SSH bằng khóa. --ignore-existing: bản đã ở bên kia không bao giờ bị ghi đè.
    REMOTE_HOST=${BASH_REMATCH[1]}
    REMOTE_DIR=${BASH_REMATCH[2]%/}
    [[ "$REMOTE_DIR" =~ ^[A-Za-z0-9._/-]+$ ]] || die "đường dẫn trong BACKUP_OFFSITE_TARGET chỉ dùng chữ không dấu, số và . _ - /"
    SSH=(ssh -p "$(env_value BACKUP_OFFSITE_SSH_PORT 22)" -o BatchMode=yes -o ConnectTimeout=15 -o ServerAliveInterval=15)
    SSH_KEY=$(env_value BACKUP_OFFSITE_SSH_KEY)
    [[ -z "$SSH_KEY" ]] || SSH+=(-i "$SSH_KEY")
    SYNC=(rsync -rt --ignore-existing --chmod=D700,F600 --timeout=120 -e "${SSH[*]}")
    "${SYNC[@]}" --include="${DB}_auto_*.dump" --exclude='*' "$BACKUP_DIR_HOST/" "$REMOTE_HOST:$REMOTE_DIR/"
    "${SYNC[@]}" --exclude='.upload-*' --exclude='*.partial' "$BACKUP_DIR_HOST/media/" "$REMOTE_HOST:$REMOTE_DIR/media/"
    "${SSH[@]}" "$REMOTE_HOST" bash -s -- "$REMOTE_DIR" "${KEEP[@]}" < deploy/scripts/prune-backups.sh
  else
    # Thư mục gắn sẵn trên máy này (NAS, ổ rời). Không tự tạo: ổ chưa gắn mà tạo thư mục thì chép nhầm vào ổ của máy
    [[ -d "$OFFSITE" ]] || die "không thấy thư mục $OFFSITE (ổ chưa được gắn?)"
    if [[ "$(stat -c %d "$OFFSITE")" == "$(stat -c %d "$BACKUP_DIR_HOST")" ]]; then
      log "CẢNH BÁO: $OFFSITE nằm cùng ổ đĩa với $BACKUP_DIR_HOST, hỏng ổ là mất cả hai"
    fi
    for file in "$BACKUP_DIR_HOST/${DB}"_auto_*.dump; do
      copy="$OFFSITE/$(basename "$file")"
      [[ -e "$copy" ]] && continue
      cp "$file" "$copy.partial"
      mv "$copy.partial" "$copy"
    done
    bash deploy/scripts/media-sync.sh "$BACKUP_DIR_HOST/media" "$OFFSITE/media"
    bash deploy/scripts/prune-backups.sh "$OFFSITE" "${KEEP[@]}"
  fi
  touch "$BACKUP_DIR_HOST/.offsite-ok" # monitor.sh xem mốc này để biết bản sao ngoài máy còn mới
  log "đã chép sang $OFFSITE"
else
  log "CẢNH BÁO: chưa đặt BACKUP_OFFSITE_TARGET, bản sao lưu chỉ nằm trên máy này"
fi

rm -f -- "$FAILED_MARK"
log "xong"
