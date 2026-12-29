#!/usr/bin/env bash
# Diễn tập restore (Req 25.12; task 9.9): tải bản backup mới nhất -> giải mã age -> pg_restore vào DB TRỐNG -> so count(*).
#
# Biến môi trường:
#   RESTORE_DATABASE_URL  DB đích, PHẢI trống (script từ chối nếu schema public đã có bảng)
#   RESTORE_AGE_IDENTITY  đường dẫn file khóa riêng age (chỉ có trên máy người diễn tập, không ở CI)
#   BACKUP_S3_ENDPOINT, BACKUP_S3_BUCKET (mặc định cdp-backups), BACKUP_S3_REGION, BACKUP_PREFIX (mặc định weekly/),
#   AWS_ACCESS_KEY_ID / AWS_SECRET_ACCESS_KEY
#   RESTORE_KEY           (tùy chọn) object cụ thể; mặc định bản mới nhất
# Sau bước này: chạy host `--migrate` trỏ vào DB restore (không được còn migration chờ), rồi Core_API trỏ vào DB restore và
# kiểm /health/ready (xem .kiro/docs/car-dealership-platform/deployment/restore.md).
set -euo pipefail

: "${RESTORE_DATABASE_URL:?thiếu RESTORE_DATABASE_URL}"
: "${RESTORE_AGE_IDENTITY:?thiếu RESTORE_AGE_IDENTITY}"
: "${BACKUP_S3_ENDPOINT:?thiếu BACKUP_S3_ENDPOINT}"
BUCKET="${BACKUP_S3_BUCKET:-cdp-backups}"
PREFIX="${BACKUP_PREFIX:-weekly/}"
export AWS_DEFAULT_REGION="${BACKUP_S3_REGION:-us-east-1}"
here="$(cd "$(dirname "$0")" && pwd)"
s3() { aws --endpoint-url "$BACKUP_S3_ENDPOINT" s3api "$@"; }

existing="$(psql "$RESTORE_DATABASE_URL" -At -v ON_ERROR_STOP=1 -c \
  "select count(*) from information_schema.tables where table_schema='public'")"
[[ "$existing" == "0" ]] || { echo "DB đích không trống ($existing bảng trong public): từ chối restore" >&2; exit 2; }

key="${RESTORE_KEY:-}"
if [[ -z "$key" ]]; then
  key="$(s3 list-objects-v2 --bucket "$BUCKET" --prefix "${PREFIX}cdp-" --query 'Contents[].Key' --output text \
    | tr '\t' '\n' | grep -E '\.tar\.age$' | sort | tail -n 1)"
fi
[[ -n "$key" ]] || { echo "không có bản backup nào" >&2; exit 1; }

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
start="$(date +%s)"
echo "[1/4] tải $key"
s3 get-object --bucket "$BUCKET" --key "$key" "$work/backup.tar.age" > /dev/null
echo "[2/4] giải mã"
age --decrypt --identity "$RESTORE_AGE_IDENTITY" --output "$work/backup.tar" "$work/backup.tar.age"
tar -C "$work" -xf "$work/backup.tar"
echo "[3/4] pg_restore"
pg_restore --no-owner --no-privileges --exit-on-error --dbname="$RESTORE_DATABASE_URL" "$work/db.dump"
echo "[4/4] so count(*) với counts.json"
"$here/compare-counts.sh" "$RESTORE_DATABASE_URL" "$work/counts.json"
echo "Restore xong trong $(( $(date +%s) - start )) giây từ $key."
