#!/usr/bin/env bash
# So count(*) từng bảng của DB với counts.json do backup.sh ghi (task 9.9).
#   compare-counts.sh <database-url> <counts.json>
# Mã thoát 0 khi mọi bảng trong counts.json tồn tại và khớp số dòng; 1 khi có bảng lệch hoặc thiếu.
set -euo pipefail
db="${1:?thiếu database-url}"
file="${2:?thiếu counts.json}"

fail=0
total=0
# counts.json dạng {"bang":so,...}: tách bằng sed để không phụ thuộc jq.
while IFS=: read -r table expected || [[ -n "$table" ]]; do
  [[ -z "$table" ]] && continue
  total=$((total + 1))
  actual="$(psql "$db" -At -v ON_ERROR_STOP=1 -c "select count(*) from public.\"$table\"" < /dev/null 2>/dev/null || echo "MISSING")"
  if [[ "$actual" != "$expected" ]]; then
    printf 'LỆCH  %-40s backup=%s restore=%s\n' "$table" "$expected" "$actual"
    fail=1
  fi
done < <(sed -e 's/^{//' -e 's/}\s*$//' "$file" | tr ',' '\n' | sed -e 's/"//g')

if [[ $fail -eq 0 ]]; then
  echo "Khớp $total/$total bảng."
fi
exit "$fail"
