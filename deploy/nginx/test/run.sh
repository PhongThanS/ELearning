#!/usr/bin/env bash
# Kiểm tra Nginx báo đúng IP và giao thức của khách cho API khi đi qua Cloudflare Tunnel, và không tin header do máy khác
# tự đặt (CS-109, CS-113). Cần Docker:  bash deploy/nginx/test/run.sh
set -euo pipefail
cd "$(dirname "$0")"

FAILED=0
compose() { docker compose "$@"; }
cleanup() { compose down -v --remove-orphans >/dev/null 2>&1 || true; }
trap cleanup EXIT

# check <mô tả> <kết quả mong đợi> <máy gọi: tunnel | stranger> [tham số curl...]
check() {
  local name="$1" expected="$2" from="$3" actual; shift 3
  actual="$(compose exec -T "$from" curl -s "$@" http://web/api/echo)"
  if [ "$actual" = "$expected" ]; then echo "ĐẠT  $name"; else
    echo "LỖI  $name"; echo "     mong đợi: $expected"; echo "     thực tế:  $actual"; FAILED=1
  fi
}

# Số request bị chặn 429 khi tunnel gửi dồn 3000 request; $1 = số khách khác nhau
rejected() {
  compose exec -T tunnel sh -c '
    i=0; while [ $i -lt 3000 ]; do
      [ $i -gt 0 ] && echo next
      echo "url = http://web/api/echo"; echo "output = /dev/null"; echo "write-out = \"%{http_code}\\n\""
      echo "header = \"CF-Connecting-IP: 203.0.$((i % '"$1"' / 250)).$((i % '"$1"' % 250 + 1))\""
      i=$((i + 1))
    done > /tmp/burst.txt
    curl -s --no-progress-meter --parallel --parallel-max 100 -K /tmp/burst.txt | grep -c "^429" || true'
}

start() {
  TEST_TUNNEL_IP="$1" compose up -d --force-recreate web >/dev/null 2>&1
  for _ in $(seq 1 30); do compose exec -T stranger curl -fs -o /dev/null http://web/api/echo && return; sleep 1; done
  echo "LỖI: Nginx không khởi động" >&2; compose logs --tail 20 web >&2; exit 1
}

VISITOR=(-H "CF-Connecting-IP: 203.0.113.9" -H "X-Forwarded-For: 6.6.6.6, 203.0.113.9")
cleanup
compose up -d >/dev/null 2>&1

echo "== TUNNEL_IP là địa chỉ của tunnel"
start 172.31.77.10
check "tunnel: lấy IP và https của khách"        "ip=203.0.113.9 proto=https" tunnel "${VISITOR[@]}" -H "X-Forwarded-Proto: https"
check "tunnel: khách dùng IPv6"                  "ip=2001:db8::9 proto=https" tunnel -H "CF-Connecting-IP: 2001:db8::9" -H "X-Forwarded-Proto: https"
check "tunnel: khách vào bằng http"              "ip=203.0.113.9 proto=http"  tunnel "${VISITOR[@]}" -H "X-Forwarded-Proto: http"
check "tunnel: giao thức lạ thì coi là http"     "ip=203.0.113.9 proto=http"  tunnel "${VISITOR[@]}" -H "X-Forwarded-Proto: https, http"
check "tunnel: không có header của Cloudflare"   "ip=172.31.77.10 proto=http" tunnel
check "máy khác giả header: bỏ qua"              "ip=172.31.77.11 proto=http" stranger "${VISITOR[@]}" -H "X-Forwarded-Proto: https"

many="$(rejected 1000)"; one="$(rejected 1)"
if [ "$many" = 0 ]; then echo "ĐẠT  1000 khách qua tunnel không bị tính chung giới hạn"; else echo "LỖI  1000 khách qua tunnel: $many request bị 429"; FAILED=1; fi
if [ "$one" -gt 0 ]; then echo "ĐẠT  một khách gửi dồn vẫn bị chặn ($one request 429)"; else echo "LỖI  một khách gửi dồn 3000 request mà không bị chặn"; FAILED=1; fi

echo "== Không dùng tunnel (TUNNEL_IP mặc định)"
start 127.0.0.1
check "vào thẳng: IP của máy gọi, http"          "ip=172.31.77.11 proto=http" stranger
check "vào thẳng, giả header: bỏ qua"            "ip=172.31.77.11 proto=http" stranger "${VISITOR[@]}" -H "X-Forwarded-Proto: https"

echo "== TUNNEL_IP viết sai: cảnh báo, trang vẫn chạy, không tin ai"
# check_startup <mô tả> <chữ phải có trong log> [biến môi trường...]: chỉ render template và kiểm cú pháp
check_startup() {
  local name="$1" expected="$2" log; shift 2
  if log="$(compose run --rm --no-deps -T "$@" web nginx -T 2>&1)" && grep -qF "$expected" <<<"$log"; then
    echo "ĐẠT  $name"
  else echo "LỖI  $name"; grep -E "CẢNH BÁO|emerg|Cloudflare Tunnel:" <<<"$log" | sed 's/^/     /' || true; FAILED=1; fi
}
for bad in 172.31.77.10:8080 http://172.31.77.10 "172.31.77.10,172.31.77.11" "172.31.77.10 172.31.77.11" localhost \
           "172.31.77.10;" 172.31.77.300 "<172.31.77.10>" 172.31.77.0/24 0.0.0.0/0; do
  check_startup "\"$bad\"" "TUNNEL_IP=$bad không hợp lệ" -e "TUNNEL_IP=$bad"
done
check_startup "giá trị sai thì không tin ai"       "set_real_ip_from 127.0.0.1;"    -e "TUNNEL_IP=172.31.77.0/24"
check_startup "giá trị đúng thì báo đang nhận"     "do 172.31.77.10 báo"            -e "TUNNEL_IP=172.31.77.10"
check_startup "để trống như chưa đặt"              "set_real_ip_from 127.0.0.1;"    -e "TUNNEL_IP="
start 172.31.77.10:8080
check "trang vẫn chạy, IP của máy gọi"             "ip=172.31.77.10 proto=http" tunnel "${VISITOR[@]}" -H "X-Forwarded-Proto: https"

echo "== load-images.sh, update.sh: giá trị sai thì dừng trước khi đổi gì"
# check_script <giá trị trong .env, hoặc cả dòng nếu có chữ TUNNEL_IP> <đạt | sai>
check_script() {
  local dir out actual=đạt
  local line="TUNNEL_IP=$1"; [[ "$1" != *TUNNEL_IP* ]] || line="$1"
  dir="$(mktemp -d)"; printf 'DB_NAME=x\n%s\n' "$line" > "$dir/.env"
  out="$(unset TUNNEL_IP; . ../../scripts/lib.sh; cd "$dir"; check_tunnel_ip 2>&1)" || actual=sai
  rm -rf "$dir"
  [ "$actual" = đạt ] || grep -q "^LỖI: .*TUNNEL_IP" <<<"$out" || actual="lỗi khó hiểu: $out"
  if [ "$actual" = "$2" ]; then echo "ĐẠT  \"$1\": $2"; else echo "LỖI  \"$1\": mong đợi $2, thực tế $actual"; FAILED=1; fi
}
for bad in "172.28.0.1 172.28.0.2" "172.28.0.1,172.28.0.2" "<172.28.0.1>" 172.28.0.1:8080 http://172.28.0.1 172.28.0.0/24 \
           "TUNNEL_IP = 172.28.0.1" "TUNNEL_IP= 172.28.0.1" "TUNNEL_IP =172.28.0.1"; do check_script "$bad" sai; done
for good in "" 172.28.0.1 "172.28.0.1  # gateway" '"172.28.0.1"' $'172.28.0.1\r' \
            "TUNNEL_IP=  # chưa dùng" "# TUNNEL_IP = 172.28.0.1"; do check_script "$good" đạt; done
for script in ../../linux/load-images.sh ../../linux/update.sh; do
  if [ "$(grep -nE '^check_tunnel_ip$' $script | cut -d: -f1)" -lt "$(grep -nF '. ./.env' $script | cut -d: -f1)" ]; then
    echo "ĐẠT  $(basename $script) kiểm trước khi đọc .env"; else echo "LỖI  $(basename $script) không kiểm trước khi đọc .env"; FAILED=1; fi
done

echo "== Nginx tự phục vụ HTTPS mà có TUNNEL_IP"
tls_log="$(compose run --rm --no-deps -T -e TUNNEL_IP=172.31.77.10 -e SERVER_NAME=localhost \
  -e NGINX_ENVSUBST_TEMPLATE_DIR=/etc/nginx/templates-tls web nginx -v 2>&1)"
if grep -q "TUNNEL_IP không có tác dụng" <<<"$tls_log"; then echo "ĐẠT  cảnh báo không có tác dụng"; else echo "LỖI  không cảnh báo"; FAILED=1; fi

exit "$FAILED"
