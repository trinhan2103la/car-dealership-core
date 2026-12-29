#!/usr/bin/env bash
# Kiểm header bảo mật và chuyển hướng HTTPS (Req 21.1, 21.9; task 9.1).
#
#   PUBLIC_URL=https://<public-web>  ADMIN_URL=https://<admin-portal>  BFF_URL=https://<bff> \
#     deploy/scripts/check-headers.sh
#
# Biến nào để trống thì bỏ qua nhóm kiểm đó. Kiểm chuyển hướng http:// -> https:// chỉ chạy khi URL là https://
# (local chạy http thì không có gì để chuyển). Không in header Set-Cookie hay giá trị bí mật nào; chỉ in tên kiểm và kết quả.
# Mã thoát: 0 khi mọi kiểm đạt, 1 khi có ít nhất một kiểm hỏng.
set -euo pipefail

fail=0
pass() { printf 'OK    %s\n' "$1"; }
bad() { printf 'FAIL  %s\n' "$1"; fail=1; }

# Header (tên viết thường) của một URL, sau khi theo redirect.
headers_of() {
  curl -sS -o /dev/null -D - -L --max-time 90 "$1" | tr -d '\r' | awk 'BEGIN{IGNORECASE=1} /^[A-Za-z0-9-]+:/ { k=tolower(substr($0,1,index($0,":")-1)); v=substr($0,index($0,":")+2); print k": "v }'
}

header_value() { # $1 = khối header, $2 = tên viết thường; lấy giá trị cuối cùng (response cuối sau redirect)
  printf '%s\n' "$1" | awk -v k="$2" -F': ' '$1==k { v=substr($0, length(k)+3) } END { print v }'
}

check_common() { # $1 = nhãn, $2 = khối header
  local label="$1" h="$2" ref
  [[ "$(header_value "$h" x-content-type-options)" == "nosniff" ]] && pass "$label X-Content-Type-Options: nosniff" || bad "$label thiếu X-Content-Type-Options: nosniff"
  ref="$(header_value "$h" referrer-policy)"
  if [[ -z "$ref" ]]; then
    bad "$label thiếu Referrer-Policy"
  elif [[ "$ref" == *unsafe-url* || "$ref" == *no-referrer-when-downgrade* ]]; then
    bad "$label Referrer-Policy không an toàn: $ref"
  else
    pass "$label Referrer-Policy: $ref"
  fi
}

check_frame_ancestors() { # $1 = nhãn, $2 = khối header, $3 = giá trị mong đợi ('self' hoặc 'none')
  local csp
  csp="$(header_value "$2" content-security-policy)"
  [[ "$csp" == *"frame-ancestors $3"* ]] && pass "$1 CSP frame-ancestors $3" || bad "$1 CSP thiếu frame-ancestors $3 (đang: ${csp:-<không có>})"
}

check_https_redirect() { # $1 = nhãn, $2 = URL https
  local url="$1" target="$2" http status location
  [[ "$target" == https://* ]] || { printf 'SKIP  %s chuyển hướng HTTPS (URL không phải https)\n' "$url"; return; }
  http="http://${target#https://}/xe?page=2&sort=price_asc"
  read -r status location < <(curl -sS -o /dev/null --max-time 90 -w '%{http_code} %{redirect_url}\n' "$http")
  if [[ "$status" == "301" || "$status" == "308" ]] && [[ "$location" == "https://${target#https://}/xe?page=2&sort=price_asc" ]]; then
    pass "$url http:// -> $status giữ path + query"
  else
    bad "$url http:// trả $status -> ${location:-<không có Location>} (cần 301/308 giữ path + query)"
  fi
}

if [[ -n "${PUBLIC_URL:-}" ]]; then
  h="$(headers_of "$PUBLIC_URL/")"
  check_frame_ancestors "Public_Website" "$h" "'self'"
  check_common "Public_Website" "$h"
  check_https_redirect "Public_Website" "$PUBLIC_URL"
fi

if [[ -n "${ADMIN_URL:-}" ]]; then
  h="$(headers_of "$ADMIN_URL/")"
  check_frame_ancestors "Admin_Portal" "$h" "'none'"
  check_common "Admin_Portal" "$h"
  check_https_redirect "Admin_Portal" "$ADMIN_URL"
fi

if [[ -n "${BFF_URL:-}" ]]; then
  h="$(headers_of "$BFF_URL/health/live")"
  check_common "BFF" "$h"
  [[ -n "$(header_value "$h" x-frame-options)" ]] && pass "BFF helmet X-Frame-Options" || bad "BFF thiếu X-Frame-Options (helmet)"
  [[ -n "$(header_value "$h" content-security-policy)" ]] && pass "BFF helmet Content-Security-Policy" || bad "BFF thiếu Content-Security-Policy (helmet)"
  [[ -z "$(header_value "$h" x-powered-by)" ]] && pass "BFF không có X-Powered-By" || bad "BFF lộ X-Powered-By"
fi

exit "$fail"
