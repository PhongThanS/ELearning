#!/usr/bin/env bash
# Xóa bớt bản sao lưu tự động cũ (docs/09-van-hanh.md mục 6).
#   bash deploy/scripts/prune-backups.sh <thư mục> <tên database> [số giờ giữ hết] [số ngày giữ mỗi ngày một bản]
# - Giữ mọi bản trong N giờ gần nhất (48), sau đó giữ bản cuối của mỗi ngày trong M ngày (30).
# - Tuổi tính theo bản mới nhất chứ không theo giờ hiện tại: sao lưu ngừng chạy thì các bản cũ không bị xóa dần.
# - Chỉ đụng tới file <database>_auto_<yyyymmddThhmmssZ>.dump; before-update-*.dump và file khác giữ nguyên.
# Không phụ thuộc file nào khác: backup.sh còn gửi nội dung script này qua SSH để dọn ở máy chứa bản sao.
set -euo pipefail

DIR="${1:?Dùng: $0 <thư mục> <tên database> [giờ] [ngày]}"
DB="${2:?Dùng: $0 <thư mục> <tên database> [giờ] [ngày]}"
KEEP_HOURS="${3:-48}"
KEEP_DAYS="${4:-30}"
for n in "$KEEP_HOURS" "$KEEP_DAYS"; do
  # Giá trị sai mà coi là 0 thì sẽ xóa gần hết
  [[ "$n" =~ ^[1-9][0-9]{0,5}$ ]] || { echo "prune-backups: thời hạn giữ không hợp lệ: '$n'" >&2; exit 2; }
done
[[ -d "$DIR" ]] || { echo "prune-backups: không thấy thư mục $DIR" >&2; exit 1; }

LC_ALL=C ls -1 "$DIR" | awk -v prefix="${DB}_auto_" -v keep_hours="$KEEP_HOURS" -v keep_days="$KEEP_DAYS" -v now="$(date -u +%Y%m%dT%H%M%SZ)" '
  # Số giờ tính từ một mốc cố định, từ chuỗi yyyymmddThhmmssZ
  function hours(s,   y, m, d, a) {
    y = substr(s, 1, 4); m = substr(s, 5, 2); d = substr(s, 7, 2)
    a = int((14 - m) / 12); y = y + 4800 - a; m = m + 12 * a - 3
    d = d + int((153 * m + 2) / 5) + 365 * y + int(y / 4) - int(y / 100) + int(y / 400)
    return d * 24 + substr(s, 10, 2) + substr(s, 12, 2) / 60 + substr(s, 14, 2) / 3600
  }
  index($0, prefix) == 1 {
    stamp = substr($0, length(prefix) + 1)
    if (length(stamp) == 21 && stamp ~ /^[0-9]+T[0-9]+Z\.dump$/ && substr(stamp, 9, 1) == "T") {
      name[++count] = $0
      time[count] = substr(stamp, 1, 16)
    }
  }
  END {
    if (count == 0) exit
    # Bản mang giờ tương lai (đồng hồ từng chạy sai) không được làm mốc
    newest = count
    while (newest > 1 && time[newest] > now) newest--
    reference = hours(time[newest])
    for (i = count; i >= 1; i--) {
      age = reference - hours(time[i]); day = substr(time[i], 1, 8)
      if (age <= keep_hours || (age <= keep_days * 24 && !(day in seen))) { seen[day] = 1; continue }
      print name[i]
    }
  }' | while IFS= read -r file; do
  rm -f -- "$DIR/$file"
  echo "xóa bản cũ: $file"
done
