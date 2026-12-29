#!/usr/bin/env bash
# Backup hằng tuần (Req 25.10, 25.11; task 9.8).
#
# pg_dump --format=custom -> counts.json (count(*) mọi bảng) -> tar -> mã hóa age -> upload bucket riêng tư.
# Giữ KEEP bản mới nhất (mặc định 6, Req yêu cầu ≥ 4). CHỈ xóa bản cũ sau khi bản mới đã upload và đọc lại được kích thước > 0.
# Bất kỳ bước nào lỗi: thoát khác 0 trước bước xóa, nên không bản cũ nào bị xóa.
#
# Biến môi trường (không in giá trị nào ra log):
#   BACKUP_DATABASE_URL   chuỗi kết nối libpq/URI tới DB (dùng kết nối direct hoặc session pooler, KHÔNG transaction pooler)
#   BACKUP_AGE_RECIPIENT  khóa công khai age (age1...) để mã hóa; khóa riêng không bao giờ ở CI
#   BACKUP_S3_ENDPOINT    endpoint S3 (Supabase Storage S3: https://<ref>.supabase.co/storage/v1/s3)
#   BACKUP_S3_BUCKET      bucket riêng tư (mặc định cdp-backups)
#   BACKUP_S3_REGION      region S3 (mặc định us-east-1)
#   AWS_ACCESS_KEY_ID / AWS_SECRET_ACCESS_KEY  khóa S3 của bucket
#   BACKUP_KEEP           số bản giữ lại (mặc định 6)
#   BACKUP_PREFIX         tiền tố object (mặc định weekly/)
# Cần: pg_dump và psql cùng major với server, age, aws (AWS CLI v2 hoặc v1).
set -euo pipefail

: "${BACKUP_DATABASE_URL:?thiếu BACKUP_DATABASE_URL}"
: "${BACKUP_AGE_RECIPIENT:?thiếu BACKUP_AGE_RECIPIENT}"
: "${BACKUP_S3_ENDPOINT:?thiếu BACKUP_S3_ENDPOINT}"
: "${AWS_ACCESS_KEY_ID:?thiếu AWS_ACCESS_KEY_ID}"
: "${AWS_SECRET_ACCESS_KEY:?thiếu AWS_SECRET_ACCESS_KEY}"
BUCKET="${BACKUP_S3_BUCKET:-cdp-backups}"
KEEP="${BACKUP_KEEP:-6}"
PREFIX="${BACKUP_PREFIX:-weekly/}"
export AWS_DEFAULT_REGION="${BACKUP_S3_REGION:-us-east-1}"
[[ "$KEEP" =~ ^[0-9]+$ && "$KEEP" -ge 4 ]] || { echo "BACKUP_KEEP phải là số ≥ 4" >&2; exit 2; }

s3() { aws --endpoint-url "$BACKUP_S3_ENDPOINT" s3api "$@"; }

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
name="cdp-${stamp}.tar.age"

echo "[1/5] pg_dump (client $(pg_dump --version | awk '{print $3}'))"
pg_dump --format=custom --no-owner --no-privileges --dbname="$BACKUP_DATABASE_URL" --file="$work/db.dump"
[[ -s "$work/db.dump" ]] || { echo "dump rỗng" >&2; exit 1; }

echo "[2/5] counts.json"
# count(*) chính xác từng bảng của schema public (mỗi bảng một truy vấn, gộp thành một object JSON).
tables="$(psql "$BACKUP_DATABASE_URL" -At -v ON_ERROR_STOP=1 -c \
  "select quote_ident(table_name) from information_schema.tables where table_schema='public' and table_type='BASE TABLE' order by 1")"
{
  printf '{'
  first=1
  while IFS= read -r t; do
    [[ -z "$t" ]] && continue
    c="$(psql "$BACKUP_DATABASE_URL" -At -v ON_ERROR_STOP=1 -c "select count(*) from public.$t" < /dev/null)"
    [[ $first -eq 1 ]] || printf ','
    first=0
    printf '"%s":%s' "${t//\"/}" "$c"
  done <<< "$tables"
  printf '}\n'
} > "$work/counts.json"

echo "[3/5] mã hóa age"
tar -C "$work" -cf "$work/backup.tar" db.dump counts.json
age --encrypt --recipient "$BACKUP_AGE_RECIPIENT" --output "$work/$name" "$work/backup.tar"
[[ -s "$work/$name" ]] || { echo "file mã hóa rỗng" >&2; exit 1; }

echo "[4/5] upload s3://$BUCKET/$PREFIX$name"
s3 put-object --bucket "$BUCKET" --key "$PREFIX$name" --body "$work/$name" > /dev/null
size="$(s3 head-object --bucket "$BUCKET" --key "$PREFIX$name" --query ContentLength --output text)"
[[ "$size" =~ ^[0-9]+$ && "$size" -gt 0 ]] || { echo "object vừa upload không đọc lại được hoặc rỗng" >&2; exit 1; }
echo "      đã upload $size byte"

echo "[5/5] giữ $KEEP bản mới nhất"
mapfile -t keys < <(s3 list-objects-v2 --bucket "$BUCKET" --prefix "${PREFIX}cdp-" --query 'Contents[].Key' --output text \
  | tr '\t' '\n' | grep -E '^.+\.tar\.age$' | sort)
count="${#keys[@]}"
if (( count > KEEP )); then
  for key in "${keys[@]:0:count-KEEP}"; do
    s3 delete-object --bucket "$BUCKET" --key "$key" > /dev/null
    echo "      xóa bản cũ $key"
  done
fi
echo "Xong: $PREFIX$name; còn $(( count > KEEP ? KEEP : count )) bản."
