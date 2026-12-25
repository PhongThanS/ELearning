#!/usr/bin/env bash
# Chép file ảnh câu hỏi còn thiếu từ thư mục nguồn sang thư mục đích (D-27, docs/09-van-hanh.md mục 6).
#   deploy/scripts/media-sync.sh <nguồn> <đích>
# Gồm ảnh đề (<2 ký tự>/<sha256>) và ảnh bài làm (answers/<tên ngẫu nhiên>, D-80). Nội dung một file không bao giờ đổi,
# nên chỉ cần chép file chưa có: sao lưu tăng dần, chạy lại bao nhiêu lần cũng được, khôi phục chỉ thêm file, không ghi đè.
# Bỏ qua file tạm đang ghi (.upload-*).
set -euo pipefail

SRC="${1:?Dùng: $0 <nguồn> <đích>}"
DST="${2:?Dùng: $0 <nguồn> <đích>}"
if [[ ! -d "$SRC" ]]; then
  echo "media-sync: chưa có thư mục $SRC, bỏ qua"
  exit 0
fi

copied=0
while IFS= read -r -d '' file; do
  rel="${file#"$SRC"/}"
  if [[ ! -e "$DST/$rel" ]]; then
    mkdir -p "$DST/$(dirname "$rel")"
    # Cùng ổ đĩa thì tạo hard link: không tốn thêm dung lượng, xóa file nguồn thì bản sao vẫn còn
    if ! ln "$file" "$DST/$rel" 2>/dev/null; then
      cp -p "$file" "$DST/$rel.partial"
      mv "$DST/$rel.partial" "$DST/$rel"
    fi
    copied=$((copied + 1))
  fi
done < <(find "$SRC" -mindepth 2 -maxdepth 2 -type f ! -name '.upload-*' ! -name '*.partial' -print0)
echo "media-sync: chép $copied ảnh mới từ $SRC sang $DST"
