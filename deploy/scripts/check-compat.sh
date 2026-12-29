#!/usr/bin/env bash
# Kiểm tương thích N-1 trên schema N (Req 24.9; task 9.11).
#
#   OLD_IMAGE=<image Core_API bản đang chạy (N-1)> NEW_IMAGE=<image Core_API bản mới (N)> deploy/scripts/check-compat.sh
#
# 1. Dựng PostgreSQL 18 trống, chạy `NEW_IMAGE --migrate` (schema N + seed).
# 2. Chạy OLD_IMAGE trên schema đó, gọi qua Edge key + Service JWT ES256 (khóa sinh mới mỗi lần):
#    /health/live, /health/ready, danh sách xe công khai, home-cars, showroom, website settings, POST /api/leads/public.
# 3. Mọi kiểm phải 2xx. Migration chỉ "expand" (thêm bảng/cột/index) thì bản N-1 vẫn chạy được trên schema N.
# Cần: docker, openssl, xxd (curl chạy trong container curlimages/curl). Không in khóa/mật khẩu nào.
set -euo pipefail
: "${OLD_IMAGE:?thiếu OLD_IMAGE}"
: "${NEW_IMAGE:?thiếu NEW_IMAGE}"

net="cdp-compat-$$"
pg="cdp-compat-pg-$$"
api="cdp-compat-api-$$"
work="$(mktemp -d)"
cleanup() { docker rm -f "$api" "$pg" > /dev/null 2>&1 || true; docker network rm "$net" > /dev/null 2>&1 || true; rm -rf "$work"; }
trap cleanup EXIT

rand() { openssl rand -hex "$1"; }
db_pw="$(rand 12)"
edge_key="$(rand 24)"
passphrase="$(rand 16)"
admin_pw="Compat-$(rand 6)!Aa1"
openssl ecparam -name prime256v1 -genkey -noout -out "$work/ec.pem" 2> /dev/null
openssl pkcs8 -topk8 -nocrypt -in "$work/ec.pem" -out "$work/key.pem"
public_b64="$(openssl ec -in "$work/key.pem" -pubout -outform DER 2> /dev/null | base64 -w0)"

docker network create "$net" > /dev/null
docker run -d --name "$pg" --network "$net" -e POSTGRES_USER=cdp -e POSTGRES_PASSWORD="$db_pw" -e POSTGRES_DB=cdp postgres:18 > /dev/null
for _ in $(seq 1 60); do docker exec "$pg" pg_isready -U cdp > /dev/null 2>&1 && break; sleep 1; done

common=(--network "$net"
  -e "ConnectionStrings__Default=Host=$pg;Port=5432;Database=cdp;Username=cdp;Password=$db_pw"
  -e "EDGE_KEY=$edge_key" -e "SERVICE_JWT_PUBLIC_KEY=$public_b64" -e "STRING_ENCRYPTION_PASSPHRASE=$passphrase"
  -e ASPNETCORE_ENVIRONMENT=Production)

echo "[1/3] schema N: $NEW_IMAGE --migrate"
docker run --rm "${common[@]}" -e SEED_SUPERADMIN_EMAIL=compat@example.com -e "SEED_SUPERADMIN_PASSWORD=$admin_pw" \
  "$NEW_IMAGE" --migrate > "$work/migrate.log" 2>&1 || { tail -n 20 "$work/migrate.log"; echo "migrate N lỗi" >&2; exit 1; }

echo "[2/3] chạy bản N-1: $OLD_IMAGE"
docker run -d --name "$api" "${common[@]}" -e App__SelfUrl=http://localhost:8080 "$OLD_IMAGE" > /dev/null
# curl chạy trong container cùng network (không cần publish cổng, chạy được cả trên CI lẫn Docker Desktop).
curl_net() { docker run --rm --network "$net" curlimages/curl:8.11.1 "$@"; }
base="http://$api:8080"
for _ in $(seq 1 90); do curl_net -fsS -o /dev/null "$base/health/live" 2> /dev/null && break; sleep 1; done

b64url() { base64 -w0 | tr '+/' '-_' | tr -d '='; }
jwt() { # Service_Credential ES256 60 giây, scope bff
  local now header payload input der r s
  now="$(( $(date +%s) - 2 ))"
  header="$(printf '{"alg":"ES256","typ":"JWT"}' | b64url)"
  payload="$(printf '{"iss":"bff","aud":"core-api","iat":%d,"exp":%d,"jti":"%s","cid":"%s","scope":"bff"}' \
    "$now" "$((now + 60))" "$(rand 16)" "$(rand 16)" | b64url)"
  input="$header.$payload"
  der="$(printf '%s' "$input" | openssl dgst -sha256 -sign "$work/key.pem" | xxd -p -c 256)"
  # DER ECDSA (r, s) -> 64 byte r||s cho JWS.
  read -r r s < <(printf '%s' "$der" | xxd -r -p | openssl asn1parse -inform DER 2> /dev/null \
    | awk -F: '/INTEGER/ {print $NF}' | tr '\n' ' ')
  r="$(printf '%064s' "${r: -64}" | tr ' ' 0)"; s="$(printf '%064s' "${s: -64}" | tr ' ' 0)"
  printf '%s.%s' "$input" "$(printf '%s%s' "$r" "$s" | xxd -r -p | b64url)"
}

fail=0
probe() { # $1 method, $2 path, [$3 body]
  local code
  code="$(curl_net -sS -o /dev/null -w '%{http_code}' -X "$1" "$base$2" \
    -H "X-Edge-Key: $edge_key" -H "Authorization: Bearer $(jwt)" -H 'Content-Type: application/json' ${3:+--data "$3"})"
  if [[ "$code" =~ ^2 ]]; then printf 'OK    %s %s -> %s\n' "$1" "$2" "$code"; else printf 'FAIL  %s %s -> %s\n' "$1" "$2" "$code"; fail=1; fi
}

echo "[3/3] kiểm bản N-1 trên schema N"
probe GET /health/live
probe GET /health/ready
probe GET '/api/catalog/public/car-models?page=1&pageSize=12'
probe GET /api/catalog/public/home-cars
probe GET /api/showrooms/public
probe GET /api/settings/site/public
probe POST /api/leads/public '{"type":"Consultation","fullName":"Kiểm Tương Thích","phone":"0912345678","consent":true}'
if [[ $fail -ne 0 ]]; then docker logs "$api" 2>&1 | tail -n 30; fi
exit "$fail"
