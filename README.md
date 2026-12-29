# car-dealership-core

Core API (ABP Framework 10.7 / .NET 10) của dự án **Car Dealership Platform** — tầng duy nhất thực thi quy tắc nghiệp vụ, truy cập PostgreSQL qua EF Core. Repo này cũng chứa Docker Compose (PostgreSQL, migrator, Core_API) để chạy local.

## Mục đích

Website đại lý ô tô: khách xem danh mục xe, showroom, gửi yêu cầu tư vấn và đặt lái thử (Public_Website); nhân viên quản lý
danh mục, showroom, Lead, lịch lái thử, người dùng và xem dashboard analytics (Admin_Portal). MVP chạy trên các gói miễn phí.

## Kiến trúc

```
Trình duyệt ─► Public_Website (Next.js, Vercel) ─┐
Trình duyệt ─► Admin_Portal (Vite SPA, Vercel) ──┼─► BFF (NestJS, Render) ─► Core_API (repo này, Render) ─► PostgreSQL (Supabase)
GitHub Actions cron ─► BFF /internal/jobs/:name ─┘                         └─► Object_Storage (Supabase Storage S3)
```

Chỉ BFF gọi Core_API (`X-Edge-Key` + Service JWT ES256 60 giây); Core_API là nơi duy nhất ghi DB. Sơ đồ container và request
flow: `.kiro/docs/car-dealership-platform/architecture/` trong tài liệu dự án; quyết định kiến trúc: `adr/`.

## Công nghệ và lý do

| Công nghệ                           | Lý do                                                                                                                                        |
| ----------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
| ABP 10.7 (open-source) trên .NET 10 | Có sẵn Identity, Permission, Setting, Audit, UoW, module system cho modular monolith; chỉ dùng package miễn phí (CI chặn `.Pro.`/Commercial) |
| PostgreSQL 18 + EF Core (Npgsql)    | Free tier Supabase; một DB cho mọi module, tiền tố bảng theo module (`cat_`, `shr_`, `led_`, `ana_`…)                                        |
| NestJS 12 (BFF, repo riêng)         | Tách phiên admin (access token + refresh cookie), rate limit, lọc bot, ProblemDetails khỏi Core; Core không phơi ra Internet                 |
| Next.js 16 / Vite React (repo web)  | SSR + ISR cho SEO của Public_Website; SPA đơn giản cho Admin_Portal                                                                          |
| Serilog JSON + `Correlation_Id`     | Một dòng log/request có cấu trúc, lần theo được BFF → Core                                                                                   |
| Docker Compose                      | Clone mới chạy được bằng một lệnh, cùng image với Render                                                                                     |

## Demo

| Thành phần   | URL                                        | Nền tảng (free, Singapore) |
| ------------ | ------------------------------------------ | -------------------------- |
| Admin_Portal | https://car-dealership-web-pink.vercel.app | Vercel Hobby               |
| BFF          | https://car-dealership-bff.onrender.com    | Render free                |
| Core_API     | https://car-dealership-core.onrender.com   | Render free + Supabase     |

- Chỉ Admin_Portal dùng được bằng trình duyệt. Core_API trả 404 cho mọi request không đi qua BFF; chỉ `/health/live` mở công khai.
- Render free ngủ sau 15 phút không có request: lần đầu mở có thể chậm 30–60 giây. Nếu đăng nhập báo "Dịch vụ phản hồi quá chậm", chờ rồi thử lại.
- Tài khoản demo không công khai.

## Trạng thái (P7 xong phần tự động, local, 2026-12-30)

**Đã xong (P0–P7):**

- 3 repo, CI mỗi repo (build, test, gitleaks, audit dependency, allowlist package ABP, OpenAPI, commitlint), branch protection.
- ABP layered không UI, đã cắt OpenIddict/Account/multi-tenancy; route khai báo tường minh, Swagger chỉ ở Development.
- Serilog JSON, `Correlation_Id` xuyên BFF và Core, health `/health/live` và `/health/ready`.
- Identity: chính sách mật khẩu, khóa theo email sau 5 lần sai, 4 role × 9 permission (Req 15.4) seed bằng chế độ `--migrate` của host, SuperAdmin lấy từ biến môi trường.
- Đăng nhập admin bằng access token (10 phút) + refresh token xoay vòng trong cookie HttpOnly (ADR-012).
- Bảo mật BFF → Core: `X-Edge-Key` + JWT dịch vụ ES256 60 giây theo scope `bff`/`jobs` (Req 28.12).
- P2 Catalog: hãng, mẫu xe, phiên bản, thông số, ảnh (upload qua BFF), tìm kiếm, xuất bản, Slug history, Audit_Log, seed Demo_Data.
- P3 Showrooms và Website_Setting: Showroom (giờ mở cửa 7 ngày, Normalized_Phone, chặn Inactive qua hợp đồng Leads), Showroom_Scope của SalesStaff,
  Website_Setting theo schema cố định (toàn bộ hoặc không gì, chỉ khóa công khai ra Public_Website), seed demo, endpoint công khai.
- P4 Public website (Next.js), P5 Admin portal, P6 Lead và lái thử (đã thay `NullUpcomingTestDriveCounter` bằng bản đếm thật): xem repo web, repo bff và biên bản `acceptance/p5.md`, `p6.md` trong tài liệu dự án.
- P7 Analytics (Req 18–20): thu thập `page_view` và `car_detail_view` (BFF lọc bot, phiên admin, rate limit 60 event/60 giây; Core kiểm lại và lưu `ana_events`, đếm event bị loại ở `ana_drop_counters`); Aggregation*Job tính `ana_daily*\*`cho hôm nay, hôm qua và ngày thiếu hoặc Failed trong 90 ngày (cron 30 phút qua BFF`/internal/jobs/:name`, ABP worker, khóa advisory chống chạy chồng); Retention_Job xóa event thô quá 90 ngày đã aggregate; Dashboard `GET /api/analytics/dashboard`(ngày/tuần/tháng, Unique_Visitor tính từ raw, Conversion_Rate, Showroom_Scope, nhãn Demo_Data, p95 366 ngày ≈ 104 ms ở tầng Core); seed event giả 60 ngày cho`demo`/`dev` (`seed/demo/analytics.json`, `is_demo = true`, idempotent, chạy aggregate ngay sau seed). Công thức: `analytics/metrics.md`trong tài liệu dự án; nghiệm thu:`acceptance/p7.md`.

**Chưa xong:**

- P7 còn các mục cần trình duyệt hoặc demo thật (axe và bàn phím trên dashboard, event thật vào dashboard ≤ 60 phút, ảnh chụp, chạy `analytics-cron` trên GitHub); xem `acceptance/p7.md`.
- P8: phần code và diễn tập local đã xong (2026-12-29): giới hạn body JSON 1 MiB → 413 ở BFF và Core, helmet ở BFF, header
  bảo mật Public_Website, quét PII/secret trong log (test), k6 danh sách xe (p95 43,8 ms local), backup/restore
  (`backup.yml`, `deploy/scripts/backup.sh`, `restore.sh`, `compare-counts.sh`, diễn tập local khớp 50/50 bảng), kiểm N-1 trên
  schema N (`deploy/scripts/check-compat.sh`, job `compat` trong `ci.yml`), kiểm header (`deploy/scripts/check-headers.sh`).
  Còn chờ demo thật: secret và bucket cho `backup.yml`, diễn tập restore/rollback trên demo, Lighthouse/axe trên trình duyệt.
- Không có smoke test hay monitor tự động sau deploy; kiểm tra thủ công (quyết định Ngày 52–53).

## Hệ 3 repo

Clone cả ba repo **ngang hàng (sibling)** trong cùng một thư mục cha:

```
D:\WorkSpace\FRT\PROJECT_PERSONAL\
├─ car-dealership-web\     # Next.js + React (pnpm monorepo)
├─ car-dealership-bff\     # NestJS BFF
└─ car-dealership-core\    # ABP / .NET 10 (repo này) + deploy/docker-compose.yml
```

Hiện Docker Compose chỉ build một image Core_API (dùng cả cho migrator) từ repo này; BFF và frontend chạy bằng `pnpm` trong repo của chúng.

## Cấu trúc solution

Theo cấu trúc của các service ABP khác trong nhóm (xem `customer-profile-core`): `src/` chứa các tầng, `host/` chứa host chạy được (kèm EF migrations), `test/` chứa test.

```
car-dealership-core/
├─ src/        Domain.Shared → Domain → Application.Contracts → Application → EntityFrameworkCore → HttpApi
├─ host/       CarDealership.CoreService.HttpApi.Host   # Program, Dockerfile, Migrations/, DbMigrator/, HealthChecks/, Middleware/
├─ test/       TestBase, Domain.Tests, Application.Tests, EntityFrameworkCore.Tests, HttpApi.Tests, ArchitectureTests
├─ deploy/     docker-compose.yml, script CI (OpenAPI, allowlist ABP)
├─ docs/       tài liệu của riêng repo (xem docs/README.md)
├─ seed/       dữ liệu seed demo
└─ openapi/    openapi.json (đồng bộ sang BFF và web)
```

Không còn project `DbMigrator`: cùng image với host, chạy `dotnet CarDealership.CoreService.HttpApi.Host.dll --migrate`
(áp migration + seed rồi thoát, mã thoát khác 0 khi lỗi). Migrations nằm ở `host/.../Migrations` và thuộc
`CoreServiceHttpApiHostMigrationsDbContext`; model dùng chung với `CoreServiceDbContext` qua `ConfigureCoreService()`.

### Thêm migration

```powershell
dotnet tool install --global dotnet-ef --version 10.0.11   # một lần
dotnet ef migrations add <Ten> -p host/CarDealership.CoreService.HttpApi.Host -s host/CarDealership.CoreService.HttpApi.Host
dotnet ef migrations has-pending-model-changes -p host/CarDealership.CoreService.HttpApi.Host -s host/CarDealership.CoreService.HttpApi.Host
```

## Chạy local

Yêu cầu: Docker Desktop đang chạy, .NET 10 SDK, psql.

### Chỉ PostgreSQL

```powershell
# 1) Chuẩn bị biến môi trường
Copy-Item deploy/.env.example deploy/.env   # rồi chỉnh nếu cần

# 2) Khởi động PostgreSQL 18
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d postgres

# 3) Kiểm tra
docker compose -f deploy/docker-compose.yml ps
psql -h localhost -p 5432 -U cdp -d cdp -c "select version();"
```

### Toàn bộ Core_API qua Docker

Thứ tự tự động: `postgres` (healthy) → `migrator` (chạy migration + seed, thoát 0) → `core-api`.

```powershell
# Dựng lại từ đầu (xóa cả dữ liệu cũ) rồi build + chạy
docker compose -f deploy/docker-compose.yml down -v
docker compose -f deploy/docker-compose.yml up -d --build

# Theo dõi tới khi migrator thoát và core-api lên
docker compose -f deploy/docker-compose.yml ps

# Health (từ host, qua cổng đã map). live không phụ thuộc DB; ready kiểm DB.
curl.exe -i http://localhost:8080/health/live     # 200, body rỗng
curl.exe -i http://localhost:8080/health/ready    # 200 khi DB sẵn sàng
```

Mục tiêu nghiệm thu: `/health/ready` trả 200 trong vòng < 5 phút kể từ `up`.

Swagger UI chỉ bật khi `ASPNETCORE_ENVIRONMENT=Development`. Compose mặc định là `Production` nên `/swagger`
trả 404; muốn xem thì đặt `ASPNETCORE_ENVIRONMENT=Development` trong `deploy/.env` rồi `up -d` lại.

Dừng: `docker compose -f deploy/docker-compose.yml down` (thêm `-v` để xóa cả dữ liệu).

### SuperAdmin ban đầu

Migrator seed 4 Role cố định (SuperAdmin, ContentEditor, SalesStaff, Viewer), grant theo ma trận quyền và
một SuperAdmin đầu tiên. Tài khoản này lấy từ biến môi trường, **không có mặc định trong mã nguồn**:

| Biến                       | Ý nghĩa                                          |
| -------------------------- | ------------------------------------------------ |
| `SEED_SUPERADMIN_EMAIL`    | Email (cũng là UserName) của SuperAdmin          |
| `SEED_SUPERADMIN_PASSWORD` | 12–128 ký tự, có hoa, thường, số, ký tự đặc biệt |

Đặt hai biến trong `deploy/.env` (xem `deploy/.env.example`) **trước** khi `up -d --build`. Thiếu hoặc sai thì migrator
dừng với exit code khác 0, thông báo chỉ nêu tên biến (không in giá trị) và không ghi gì vào DB. Nếu email đã tồn tại,
tài khoản và mật khẩu được giữ nguyên.

### Dùng DB riêng ở local (đổi tên DB, mật khẩu)

`deploy/.env` (đã gitignore) quyết định tên DB, user, mật khẩu của container Postgres, ví dụ `POSTGRES_DB=car_dealership_local`.
Image Postgres chỉ tạo DB ở lần khởi tạo đầu của volume, nên đổi `POSTGRES_DB` khi volume đã có thì phải `down -v` rồi `up -d postgres` lại.
Thêm một DB khác trong cùng container: `docker exec -it cdp-postgres psql -U <user> -d postgres -c "CREATE DATABASE <ten>;"`, rồi chạy migrator với
chuỗi kết nối trỏ vào DB đó. Cổng Postgres chỉ mở trên `127.0.0.1`.

Host và migrator đọc chuỗi kết nối từ biến môi trường, không sửa `appsettings.json`:

```powershell
$env:ConnectionStrings__Default = 'Host=localhost;Port=5432;Database=<ten>;User ID=<user>;Password=<mat khau>;'
$env:SEED_SUPERADMIN_EMAIL = 'superadmin@example.com'
$env:SEED_SUPERADMIN_PASSWORD = '<12-128 ky tu, du hoa/thuong/so/ky tu dac biet>'
$env:EDGE_KEY = '<chuoi ngau nhien >= 32 ky tu, vi du: openssl rand -hex 32>'   # chi host can, migrator khong can
$env:SERVICE_JWT_PUBLIC_KEY = '<khoa CONG KHAI ES256 P-256: PEM mot dong voi \n, hoac base64 SubjectPublicKeyInfo>'
$env:STRING_ENCRYPTION_PASSPHRASE = '<>= 16 ky tu ngau nhien, vi du: openssl rand -hex 16>'   # chi host can
dotnet run --project host/CarDealership.CoreService.HttpApi.Host --no-launch-profile -- --migrate
dotnet run --project host/CarDealership.CoreService.HttpApi.Host --no-launch-profile   # ASPNETCORE_URLS=http://127.0.0.1:5099
```

### Endpoint xác thực

Chỉ BFF gọi Core_API trong hệ thống thật. Mọi request (trừ `GET /health/live`) phải kèm:

- `X-Edge-Key: <giá trị EDGE_KEY>` — thiếu hoặc sai thì nhận **404 rỗng** (giống route không tồn tại).
- `Authorization: Bearer <service JWT>` do BFF ký bằng khóa riêng ES256 — thiếu/sai/hết hạn thì 401, đúng JWT nhưng sai `scope` thì 403 (`scope=bff` cho endpoint thường, `scope=jobs` chỉ cho `/api/jobs/*`).

Vì vậy không curl thẳng được nếu không tự ký token; `/health/ready` cũng cần JWT.

Quy tắc service JWT: thuật toán **chỉ ES256**; `iss=bff`, `aud=core-api`; `exp − iat` ≤ 60 giây; bắt buộc `iat`, `exp`, `jti`; đúng một giá trị `scope`; lệch đồng hồ cho phép 5 giây. Khi thay mặt một Admin_User, token kèm `sub` (userId) và `sid` (mã phiên). `SERVICE_JWT_PUBLIC_KEY` là biến **bắt buộc** của host (PEM hoặc base64 SPKI, đường cong P-256): thiếu, sai định dạng, sai đường cong hoặc là khóa **riêng** thì process thoát mã 1 và chỉ log tên biến. Khóa riêng chỉ nằm ở BFF (`SERVICE_JWT_PRIVATE_KEY` trong `car-dealership-bff/.env`, đã gitignore).

Endpoint dưới `/api/jobs/*` tự động dùng policy `ServiceJobs` (convention); endpoint nào quên khai báo bảo mật rơi vào policy mặc định `ServiceBff` thay vì mở công khai; muốn mở công khai phải ghi `[AllowAnonymous]` có chủ đích.

`EDGE_KEY` và `STRING_ENCRYPTION_PASSPHRASE` là biến môi trường **bắt buộc** của host: thiếu (hoặc Edge key ngắn hơn 32 ký tự, passphrase ngắn hơn 16) thì process thoát mã 1 ngay khi khởi động và log tên biến (không in giá trị).

| Method | Route                            | Ý nghĩa                                                                                                |
| ------ | -------------------------------- | ------------------------------------------------------------------------------------------------------ |
| POST   | `/api/app/auth/sessions`         | Đăng nhập `{email, password}` → 200 `{refreshToken, sessionId, ...}`; mọi thất bại → 401 cùng một body |
| POST   | `/api/app/auth/sessions/refresh` | Đổi refresh token lấy token mới (xoay vòng); dùng lại token cũ → thu hồi cả phiên                      |
| POST   | `/api/app/auth/sessions/revoke`  | Đăng xuất: thu hồi phiên của refresh token, 204                                                        |
| GET    | `/api/app/auth/sessions/current` | Danh tính + quyền của phiên trong claim `sub`/`sid` của service JWT                                    |

Sai 5 lần liên tiếp trong 15 phút thì email đó bị khóa 15 phút (kể cả khi đúng mật khẩu). Phiên hết hạn sau 3 ngày không dùng, tối đa 7 ngày kể từ lúc đăng nhập, hoặc khi user bị Inactive.

### Showroom và Website_Setting (P3)

Mọi route dưới đây cũng cần Edge key + service JWT scope `bff`. Quyền kiểm ở app service (Core_API là nơi quyết định cuối).

| Method   | Route                                   | Quyền                                | Ghi chú                                                                                       |
| -------- | --------------------------------------- | ------------------------------------ | --------------------------------------------------------------------------------------------- |
| GET      | `/api/showrooms`, `/api/showrooms/{id}` | `Showrooms.Manage` hoặc `Leads.View` | Lọc `keyword`, `status`, `province`, phân trang                                               |
| POST/PUT | `/api/showrooms`, `/api/showrooms/{id}` | `Showrooms.Manage`                   | 400 lỗi theo trường (kể cả `openingHours.<ngày>`), 409 trùng tên hoặc lệch `concurrencyStamp` |
| POST     | `/api/showrooms/{id}/status`            | `Showrooms.Manage`                   | 422 `Showroom:HasUpcomingTestDrives` kèm `upcomingTestDriveCount` khi chuyển Inactive         |
| GET      | `/api/showrooms/public`                 | service (không cần phiên Admin)      | Chỉ Showroom Active, lọc `province`                                                           |
| GET/PUT  | `/api/app/admin-users/{id}/showrooms`   | `Users.Manage`                       | PUT thay thế toàn bộ Showroom_Scope; 422 nếu user không có Role SalesStaff                    |
| GET/PUT  | `/api/settings/site`                    | `Settings.Manage`                    | PUT `{ values, concurrencyStamp }`: toàn bộ hoặc không gì, 400 liệt kê từng khóa lỗi          |
| GET      | `/api/settings/site/public`             | service                              | Chỉ khóa công khai (mọi khóa trừ `contactEmail`); khóa ẩn vắng mặt hoàn toàn                  |

Seed demo (`SEED_ENVIRONMENT=dev|demo`, đọc `seed/demo/showrooms.json` và `settings.json`): `demo` tạo 3 Showroom và cấu hình mẫu,
`dev` thêm 5 Showroom giả, `prod` không tạo gì. Chạy lại không tạo thêm bản ghi và không đè lên chỉnh sửa của admin.

Seed event analytics (`seed/demo/analytics.json`, cùng biến `SEED_ENVIRONMENT`): `demo` tạo event giả cho 60 ngày lịch giờ VN kết thúc hôm qua, `dev` thêm lô 30 ngày nhiều khách hơn, `prod` không tạo event. Mọi event có `is_demo = true`, sinh tất định nên chạy lại không tăng số dòng, và seed chạy Aggregation_Job ngay sau khi ghi để dashboard có số. `car_detail_view` chỉ có khi catalog đã seed (chạy lại seed sau khi có catalog sẽ bổ sung).

### Chạy test

```powershell
dotnet test CarDealership.CoreService.sln -c Release
```

- Test EF Core dùng Testcontainers nên **cần Docker đang chạy** (đỏ nếu Docker tắt, không tự bỏ qua).
- Test Host cần PostgreSQL ở `localhost:5432` đã migrate. Nếu DB của bạn khác mặc định trong `appsettings.json` (`cdp`), đặt
  `ConnectionStrings__Default` trỏ đúng DB trước khi chạy, nếu không sẽ lỗi `28P01 password authentication failed`.
- Cổng 5432 đóng (không có Postgres) thì các test cần DB **tự bỏ qua và vẫn hiện xanh**. Muốn chắc chúng chạy thật, bật Postgres và migrate trước.

## Kiểm tra package ABP (giấy phép)

Chỉ dùng ABP open-source. Script chặn package thương mại (`.Pro.`, `Commercial`, `Volo.Saas`...) và
mọi `Volo.*` ngoài `deploy/scripts/abp-allowlist.txt` (CI chạy ở job `check-abp-packages`).

```bash
dotnet restore CarDealership.CoreService.sln
bash deploy/scripts/check-abp-packages.sh            # quét solution thật
bash deploy/scripts/test-check-abp-packages.sh       # tự kiểm script bằng fixture
```

Khi thêm package `Volo.*` hợp lệ: xác nhận nó thuộc repo `abpframework/abp`, rồi thêm một dòng vào allowlist.

## Tài liệu

Thiết kế, ERD và ADR được quản lý riêng; source code là nguồn sự thật cuối cùng.
