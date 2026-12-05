# CLAUDE.md

Hướng dẫn cho Claude Code (claude.ai/code) khi làm việc trong repo này.

## Kiến trúc

Core API của Car Dealership Platform: ABP Framework 10.7 (open-source, API-only, một tenant, ADR-002/003) trên .NET 10, PostgreSQL 18, EF Core.
Là tầng duy nhất thực thi quy tắc nghiệp vụ. Chỉ BFF (`car-dealership-bff`) gọi vào đây, bằng `X-Edge-Key` + service JWT ES256 (ADR-001/004). Frontend không gọi thẳng.

**Phụ thuộc giữa tầng**: `Domain.Shared -> Domain -> Application.Contracts -> Application -> EntityFrameworkCore -> HttpApi -> HttpApi.Host`

Module nghiệp vụ (thư mục + namespace trong từng tầng, ADR-003): `Catalog`, `Showrooms`, `Leads`, `Identity`, `Settings`, `Audit`, `Analytics`.
Module không phụ thuộc namespace nội bộ của nhau; liên kết qua `Application.Contracts.<Module>` hoặc `Domain.Shared`. `test/*.ArchitectureTests` (NetArchTest) khóa quy tắc này.

## Build và chạy

```bash
dotnet build CarDealership.CoreService.sln
dotnet run --project host/CarDealership.CoreService.HttpApi.Host --no-launch-profile      # cần EDGE_KEY, SERVICE_JWT_PUBLIC_KEY, STRING_ENCRYPTION_PASSPHRASE
dotnet run --project host/CarDealership.CoreService.HttpApi.Host --no-launch-profile -- --migrate   # áp migration + seed rồi thoát
dotnet test                                    # cần Docker (Testcontainers) và PostgreSQL đã migrate cho test Host
dotnet test --filter "FullyQualifiedName~ShowroomAppServiceTests"   # một lớp test
```

Chuỗi kết nối: khóa `ConnectionStrings:Default` (biến môi trường `ConnectionStrings__Default` ghi đè). Chi tiết biến môi trường: `README.md` và `deploy/.env.example`.

## Cấu trúc solution

- `src/`: các tầng ở trên. `host/`: `CarDealership.CoreService.HttpApi.Host` (Program, Dockerfile, `Migrations/`, `DbMigrator/`, `EntityFrameworkCore/`, `HealthChecks/`, `Middleware/`, `Auth/`, `Logging/`). `test/`: test.
- Không có project DbMigrator. Cùng image với host, truyền `--migrate` (`host/.../DbMigrator/DbMigratorRunner.cs`) để áp migration và seed.
- `deploy/`: Docker Compose local, script CI. `seed/demo`: dữ liệu seed demo. `openapi/openapi.json`: hợp đồng chia sẻ với BFF và web (CI kiểm `git diff --exit-code`).

## Dữ liệu và migration

- Hai DbContext cùng model qua `ConfigureCoreService()` (`EntityFrameworkCore/CoreServiceDbContextModelCreatingExtensions.cs`):
  `CoreServiceDbContext` (runtime, ở `src/*.EntityFrameworkCore`) và `CoreServiceHttpApiHostMigrationsDbContext` (chỉ cho EF migrations, ở `host/`).
- Entity mới: cấu hình trong `ConfigureXxx()` của module (`src/*.EntityFrameworkCore/EntityFrameworkCore/<Module>/`), thêm `DbSet` vào `CoreServiceDbContext` nếu cần repository.
- Thêm migration: `dotnet ef migrations add <Ten> -p host/CarDealership.CoreService.HttpApi.Host -s host/CarDealership.CoreService.HttpApi.Host`.
  Kiểm không còn lệch model: `dotnet ef migrations has-pending-model-changes` với cùng tham số.
- Migration theo expand/contract; bảng theo tiền tố module (`cat_`, `shr_`, `idn_`, `aud_`...). Role ứng dụng không phải owner bảng (xem `DB_APP_ROLE`, bảng `aud_entries` append-only).

## Quy ước

- Controller tường minh (không auto API controller); route nằm trong `RouteSnapshot.verified.txt` của `HttpApi.Tests`, đổi route phải cập nhật snapshot.
- Mã lỗi theo ADR-017 (`error.data`), 409 cho trùng/ConcurrencyStamp, 422 cho vi phạm quy tắc nghiệp vụ.
- Mỗi thay đổi dữ liệu quản trị ghi Audit_Log (before/after) trong cùng unit of work.
- Đổi DTO/endpoint thì xuất lại OpenAPI (`deploy/scripts/export-openapi.ps1`) và commit `openapi/openapi.json`.
- Không đưa secret vào code hay log. `EDGE_KEY`, `SERVICE_JWT_PUBLIC_KEY` (chỉ khóa công khai), `STRING_ENCRYPTION_PASSPHRASE` chỉ từ biến môi trường.
- Package: chỉ `Volo.*` trong `deploy/scripts/abp-allowlist.txt` (CI chặn package thương mại).
- Commit theo commitlint (conventional commits), nhánh `feat/...`, `refactor/...`, PR vào `main`.

## Testing

- xUnit + Shouldly + NSubstitute; PBT bằng FsCheck.
- `EntityFrameworkCore.Tests`: Testcontainers PostgreSQL, áp migration thật từ `host/` (không dùng EnsureCreated), `[Collection(CoreServiceTestConsts.CollectionDefinitionName)]`.
- `HttpApi.Tests`: host in-process (`WebApplicationFactory`), cần PostgreSQL đã migrate; CI đặt `REQUIRE_DB_TESTS=true` để thiếu DB thì đỏ thay vì bỏ qua.
- Test mirror cấu trúc source dưới `test/`.