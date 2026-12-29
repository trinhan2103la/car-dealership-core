using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity;
using CarDealership.CoreService.Settings.Seed;
using CarDealership.CoreService.Showrooms.Seed;
using FsCheck;
using FsCheck.Fluent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Xunit;

namespace CarDealership.CoreService.EntityFrameworkCore.Identity;

/// <summary>
/// Property 31 (task 9.17, Req 25.1, 25.8): seed idempotent trên PostgreSQL THẬT.
/// Mỗi vòng sinh một chuỗi thao tác seed ngẫu nhiên (role, SuperAdmin với mật khẩu cấu hình ngẫu nhiên, Showroom và
/// Website_Setting theo môi trường demo/dev/prod) rồi áp lên trạng thái DB hiện có (tích lũy qua các vòng, nên trạng thái ban
/// đầu cũng ngẫu nhiên). Áp lại cùng các thao tác theo thứ tự đảo ngẫu nhiên phải KHÔNG đổi gì: dấu vân tay của mọi bảng
/// seed chạm tới (gồm cột thời gian sửa và concurrency stamp) giữ nguyên. SuperAdmin đã tồn tại không bao giờ bị đổi mật khẩu.
///
/// Lệch kế hoạch: kế hoạch nhắc <c>SeedPlanner.Plan</c> (lập kế hoạch rồi áp dụng), nhưng code seed là các contributor áp dụng
/// trực tiếp, không có planner; "kế hoạch lần hai rỗng" được kiểm tương đương bằng "áp lần hai không đổi dữ liệu".
/// Số vòng giảm (DB): 12. FsCheck chỉ dùng để SINH; khi lệch, thông báo in đủ kịch bản để tái hiện.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class SeedIdempotencyProperties : CoreServiceEntityFrameworkCoreTestBase
{
    private const int Rounds = 12;
    private static readonly string[] Environments = { "demo", "dev", "prod" };
    private static readonly string[] Passwords = { "Another-Passw0rd!2026", "Xyz-Passw0rd!Seed-31", CoreServiceTestConsts.SuperAdminPassword };

    public sealed record Step(string Kind, string Environment, string Password)
    {
        public override string ToString() => Kind switch
        {
            "superadmin" => $"superadmin(pw#{Array.IndexOf(Passwords, Password)})",
            "roles" => "roles",
            _ => $"{Kind}({Environment})",
        };
    }

    private static readonly Gen<Step> StepGen =
        from kind in Gen.Elements("roles", "superadmin", "showrooms", "settings")
        from env in Gen.Elements(Environments)
        from pw in Gen.Elements(Passwords)
        select new Step(kind, env, pw);

    private static string RepoSeedPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "seed", "demo");
            if (File.Exists(Path.Combine(candidate, "showrooms.json")))
            {
                return candidate;
            }
        }
        throw new InvalidOperationException("Không tìm thấy seed/demo/showrooms.json.");
    }

    private async Task ApplyAsync(Step step, string seedPath)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            switch (step.Kind)
            {
                case "roles":
                    await GetRequiredService<RoleSeedContributor>().SeedAsync(new DataSeedContext());
                    break;
                case "superadmin":
                    await ActivatorUtilities.CreateInstance<SuperAdminSeeder>(ServiceProvider,
                            Options.Create(new SuperAdminSeedOptions { Email = CoreServiceTestConsts.SuperAdminEmail, Password = step.Password }))
                        .SeedAsync();
                    break;
                case "showrooms":
                    await GetRequiredService<ShowroomSeedContributor>().SeedAsync(new ShowroomSeedOptions { Environment = step.Environment, DataPath = seedPath });
                    break;
                case "settings":
                    await GetRequiredService<SiteSettingsSeedContributor>().SeedAsync(new SiteSettingsSeedOptions { Environment = step.Environment, DataPath = seedPath });
                    break;
            }
        });
    }

    /// <summary>md5 của toàn bộ dòng (dạng text, sắp xếp) cho từng bảng seed chạm tới.</summary>
    private async Task<Dictionary<string, string>> FingerprintAsync()
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<Volo.Abp.EntityFrameworkCore.IDbContextProvider<CoreServiceDbContext>>().GetDbContextAsync();
            var tables = await db.Database
                .SqlQueryRaw<string>(
                    "SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' " +
                    "AND (table_name LIKE 'shr\\_%' OR table_name LIKE 'set\\_%' OR table_name IN " +
                    "('AbpRoles','AbpRoleClaims','AbpUsers','AbpUserRoles','AbpPermissionGrants','AbpSettings')) ORDER BY 1")
                .ToListAsync();
            tables.ShouldContain("AbpUsers");
            tables.ShouldContain(t => t.StartsWith("shr_"));
            var result = new Dictionary<string, string>();
            foreach (var table in tables)
            {
                var sql = $"SELECT coalesce(md5(string_agg(t::text, '|' ORDER BY t::text)), 'empty') AS \"Value\" FROM \"{table}\" t";
                result[table] = (await db.Database.SqlQueryRaw<string>(sql).ToListAsync()).Single();
            }
            return result;
        });
    }

    private async Task<string> SuperAdminPasswordHashAsync() =>
        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IdentityUserManager>().FindByEmailAsync(CoreServiceTestConsts.SuperAdminEmail))!.PasswordHash!);

    [Fact]
    public async Task Applying_the_same_seed_steps_again_changes_nothing_and_never_resets_the_superadmin_password()
    {
        var seedPath = RepoSeedPath();
        var originalHash = await SuperAdminPasswordHashAsync();

        var scenarios =
            (from steps in StepGen.ArrayOf().Select(a => a.Take(6).ToArray()).Where(a => a.Length > 0)
             from order in Gen.Shuffle(Enumerable.Range(0, 6).ToArray())
             select (steps, order))
            .Sample(Rounds, 6);

        foreach (var (steps, order) in scenarios)
        {
            var why = $"bước: [{string.Join(", ", steps.Select(s => s.ToString()))}]";
            foreach (var step in steps)
            {
                await ApplyAsync(step, seedPath);
            }
            var first = await FingerprintAsync();

            var again = order.Where(i => i < steps.Length).Select(i => steps[i]).ToArray();
            foreach (var step in again)
            {
                await ApplyAsync(step, seedPath);
            }
            var second = await FingerprintAsync();

            foreach (var (table, hash) in first)
            {
                second[table].ShouldBe(hash, $"{why}; áp lại theo [{string.Join(", ", again.Select(s => s.ToString()))}] làm đổi bảng {table}");
            }
            (await SuperAdminPasswordHashAsync()).ShouldBe(originalHash, $"{why}: SuperAdmin bị đổi mật khẩu");
        }

        // Mật khẩu ban đầu vẫn đăng nhập được sau mọi vòng.
        await WithUnitOfWorkAsync(async () =>
        {
            var users = GetRequiredService<IdentityUserManager>();
            var user = (await users.FindByEmailAsync(CoreServiceTestConsts.SuperAdminEmail))!;
            (await users.CheckPasswordAsync(user, CoreServiceTestConsts.SuperAdminPassword)).ShouldBeTrue();
        });
    }
}
