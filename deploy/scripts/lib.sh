# Hàm dùng chung của backup.sh, restore.sh, restore-test.sh (docs/09-van-hanh.md mục 6), deploy/linux/load-images.sh và
# update.sh. Không chạy trực tiếp.
# shellcheck shell=bash

export MSYS_NO_PATHCONV=1 # Git Bash trên Windows: không đổi đường dẫn /backups/... thành đường dẫn Windows

# env_value <TÊN> [mặc định]: biến môi trường, không có thì đọc .env như docker compose.
# Không "source .env": giá trị có khoảng trắng hoặc ký tự $ (tên người gửi, mật khẩu) sẽ làm script dừng giữa chừng.
env_value() {
  local name=$1 default=${2:-} line value
  if [[ -n "${!name:-}" ]]; then
    printf '%s' "${!name}"
    return
  fi
  line=$(grep -E "^[[:space:]]*(export[[:space:]]+)?$name=" .env | tail -n 1 | tr -d '\r') || true
  value=${line#*=}
  if [[ "$value" =~ ^\"([^\"]*)\" || "$value" =~ ^\'([^\']*)\' ]]; then
    value=${BASH_REMATCH[1]}
  else
    value=$(sed -E 's/(^|[[:space:]]+)#.*$//; s/[[:space:]]+$//' <<<"$value")
  fi
  printf '%s' "${value:-$default}"
}

log() { echo "[$(date -u +%FT%TZ)] $*"; }

die() {
  echo "LỖI: $*" >&2
  exit 1
}

# Gửi cảnh báo qua webhook ALERT_WEBHOOK_URL (rỗng thì chỉ ghi log); lỗi gửi không làm hỏng việc đang chạy
notify() {
  ALERT_WEBHOOK_URL=$(env_value ALERT_WEBHOOK_URL) \
  ALERT_WEBHOOK_FIELD=$(env_value ALERT_WEBHOOK_FIELD text) \
  ALERT_ENV_NAME=$(env_value ALERT_ENV_NAME) \
    sh deploy/scripts/notify.sh "$*" || true
}

# Lệnh chạy trong container postgres (kết nối nội bộ, không cần mật khẩu)
pg_exec() { docker compose exec -T postgres "$@"; }

# pg_sql <database> [tham số psql]: SQL đọc từ stdin, in kết quả dạng cột|cột
pg_sql() {
  local db=$1
  shift
  pg_exec psql -X -q -At -v ON_ERROR_STOP=1 -U "$DB_USER" -d "$db" "$@" | tr -d '\r'
}

# check_db_name <tên>: mọi script nhận cùng một kiểu tên, để đã sao lưu được thì cũng khôi phục được.
# 63 là độ dài tối đa của PostgreSQL; dài hơn thì nó tự cắt bớt và có thể trỏ nhầm sang database khác.
check_db_name() {
  local LC_ALL=C
  [[ "$1" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,62}$ ]] \
    || die "tên database không hợp lệ: '$1'. Chỉ dùng chữ không dấu, số và _ . -, tối đa 63 ký tự, không bắt đầu bằng . hoặc -"
}

# check_tunnel_ip: TUNNEL_IP trong .env phải trống hoặc là một địa chỉ IPv4. Gọi trước khi "source .env" và trước khi đổi bất cứ
# thứ gì: hai địa chỉ hay dấu <> làm lệnh source dừng với lỗi cú pháp khó hiểu. Cùng quy tắc với deploy/nginx/15-tunnel-ip.envsh.
check_tunnel_ip() {
  local value octet='(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])'
  # docker compose chấp nhận dấu cách quanh dấu =, còn "source .env" thì báo "command not found"
  if grep -qE '^[[:space:]]*(export[[:space:]]+)?TUNNEL_IP([[:space:]]+=|=[[:space:]]+[^#[:space:]])' .env; then
    die "dòng TUNNEL_IP trong .env có dấu cách quanh dấu =. Viết liền: TUNNEL_IP=<địa chỉ>. Chưa khởi động lại gì, bản cũ vẫn chạy."
  fi
  value=$(env_value TUNNEL_IP)
  [[ -z "$value" || "$value" =~ ^$octet\.$octet\.$octet\.$octet$ ]] \
    || die "TUNNEL_IP trong .env không hợp lệ: '$value'. Chỉ điền một địa chỉ IPv4, không kèm cổng, http://, dấu <> hay dải mạng (docs/09-van-hanh.md mục 5.10). Chưa khởi động lại gì, bản cũ vẫn chạy."
}

db_exists() { [[ "$(pg_sql postgres -v name="$1" <<<"SELECT 1 FROM pg_database WHERE datname = :'name'")" == 1 ]]; }

load_config() {
  [[ -f .env ]] || die "không thấy $PWD/.env"
  DB=$(env_value DB_NAME elearning_db)
  DB_USER=$(env_value POSTGRES_USER postgres)
  BACKUP_DIR_HOST=$(env_value BACKUP_DIR ./backups)
  MEDIA_DIR_HOST=$(env_value MEDIA_DIR ./media)
  # shellcheck disable=SC2034 # dùng trong các script nạp file này
  readonly DB DB_USER BACKUP_DIR_HOST MEDIA_DIR_HOST
}
