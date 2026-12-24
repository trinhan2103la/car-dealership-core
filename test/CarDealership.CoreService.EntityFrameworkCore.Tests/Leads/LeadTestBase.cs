using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CarDealership.CoreService.Catalog;
using CarDealership.CoreService.Catalog.Brands;
using CarDealership.CoreService.Catalog.CarModels;
using CarDealership.CoreService.Catalog.Images;
using CarDealership.CoreService.Identity;
using CarDealership.CoreService.Showrooms;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace CarDealership.CoreService.Leads;

/// <summary>Nền chung cho test Leads: đồng hồ giả, showroom/mẫu xe mẫu, gửi Lead, đóng vai Admin_User có Showroom_Scope.</summary>
public abstract class LeadTestBase : AdminTestBase
{
    /// <summary>10:00 GMT+7, thứ Ba 2026-12-01.</summary>
    protected static readonly DateTime T0 = new(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);

    protected FakeClock TestClock => GetRequiredService<FakeClock>();
    protected ILeadSubmissionAppService Submission => GetRequiredService<ILeadSubmissionAppService>();
    protected ILeadQueryAppService Query => GetRequiredService<ILeadQueryAppService>();
    protected ILeadAdminAppService LeadAdmin => GetRequiredService<ILeadAdminAppService>();
    protected ITestDriveAdminAppService TestDriveAdmin => GetRequiredService<ITestDriveAdminAppService>();

    protected LeadTestBase()
    {
        TestClock.Set(T0);
    }

    protected static readonly string[] Days = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };

    /// <summary>Showroom Active mở 08:00–17:30 cả 7 ngày (giờ địa phương).</summary>
    protected async Task<Guid> CreateShowroomAsync(string? name = null, bool active = true)
    {
        var hours = Days.Select(d => new DayHoursDto { Day = d, Open = "08:00", Close = "17:30" }).ToList();
        var dto = await AsAdminAsync(() => GetRequiredService<IShowroomAppService>().CreateAsync(new SaveShowroomInput
        {
            Name = name ?? $"Showroom {Guid.NewGuid():N}"[..20],
            Address = "Địa chỉ",
            Province = "Hà Nội",
            Phone = "0912345678",
            OpeningHours = hours,
        }));
        if (!active)
        {
            await AsAdminAsync(() => GetRequiredService<IShowroomAppService>()
                .ChangeStatusAsync(dto.Id, new ChangeShowroomStatusInput { Status = ShowroomStatus.Inactive }));
        }

        return dto.Id;
    }

    /// <summary>CarModel Published (Brand Active, mô tả đủ dài, ảnh cover, một variant Published).</summary>
    protected async Task<Guid> CreatePublishedModelAsync(string name = "Vios")
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var brand = await AsAdminAsync(() => GetRequiredService<IBrandAppService>().CreateAsync(new SaveBrandInput { Name = $"Brand {suffix}", Slug = $"brand-{suffix}" }));
        var model = await AsAdminAsync(() => GetRequiredService<ICarModelAppService>().CreateAsync(new CreateCarModelInput
        {
            BrandId = brand.Id,
            Name = $"{name} {suffix}",
            Slug = $"{name.ToLowerInvariant()}-{suffix}",
            Description = "Mẫu sedan hạng B tiết kiệm nhiên liệu, rộng rãi, phù hợp gia đình và chạy dịch vụ trong đô thị.",
        }));
        await AsAdminAsync(async () =>
        {
            var variant = await GetRequiredService<ICarVariantAppService>().CreateAsync(model.Id, new SaveCarVariantInput
            {
                Name = "1.5G", BodyType = "Sedan", Fuel = "Xăng", Transmission = "Số tự động", Seats = 5, Engine = "1.5L", Power = "106 hp", ReferencePrice = 458_000_000m,
            });
            await GetRequiredService<ICarVariantAppService>().ChangeStatusAsync(model.Id, variant.Id, new ChangeCatalogStatusInput { Status = CatalogStatus.Published });
            var manager = GetRequiredService<VehicleImageManager>();
            var (_, image) = await manager.AddAsync(model.Id, Guid.NewGuid().ToString("N"), "Ảnh mặt trước của xe");
            await manager.SetCoverAsync(model.Id, image.Id);
            await GetRequiredService<ICarModelAppService>().ChangeStatusAsync(model.Id, new ChangeCatalogStatusInput { Status = CatalogStatus.Published });
        });
        return model.Id;
    }

    protected Task<SubmitLeadResultDto> SubmitAsync(SubmitLeadInput input) => AsPublicAsync(() => Submission.SubmitAsync(input));

    protected static SubmitLeadInput Consultation(string phone = "0912345678", Guid? carModelId = null, string name = "Nguyễn An") => new()
    {
        Type = LeadType.Consultation, FullName = name, Phone = phone, CarModelId = carModelId, Consent = true,
    };

    protected static SubmitLeadInput TestDrive(Guid carModelId, Guid showroomId, DateTime preferredUtc, string phone = "0912345678") => new()
    {
        Type = LeadType.TestDrive, FullName = "Trần Bình", Phone = phone, CarModelId = carModelId, ShowroomId = showroomId,
        PreferredAt = new DateTimeOffset(preferredUtc), Consent = true,
    };

    /// <summary>Request công khai của BFF: không có Admin_User.</summary>
    protected async Task<T> AsPublicAsync<T>(Func<Task<T>> action) =>
        await WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true }, action);

    protected Task<List<Lead>> AllLeadsAsync() => WithDbAsync(db => db.Leads.AsNoTracking().OrderBy(l => l.CreationTime).ToListAsync());

    protected Task<List<LeadHistory>> HistoryAsync(Guid leadId) =>
        WithDbAsync(db => db.LeadHistories.AsNoTracking().Where(h => h.LeadId == leadId).OrderBy(h => h.CreatedAt).ToListAsync());

    protected async Task<Lead> LeadAsync(Guid id) => (await AllLeadsAsync()).Single(l => l.Id == id);

    protected async Task<Guid> LeadIdAsync(string referenceCode) => (await AllLeadsAsync()).Single(l => l.ReferenceCode == referenceCode).Id;

    /// <summary>Đóng vai Admin_User <paramref name="userId"/> (có hoặc không có Showroom_Scope).</summary>
    protected async Task<T> AsUserAsync<T>(Guid userId, Func<Task<T>> action)
    {
        var accessor = GetRequiredService<ICurrentPrincipalAccessor>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(AbpClaimTypes.UserId, userId.ToString()), new Claim(AbpClaimTypes.UserName, "staff") }, "test"));
        using (accessor.Change(principal))
        using (GetRequiredService<ICorrelationIdProvider>().Change("test-cid"))
        {
            return await WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true }, action);
        }
    }

    /// <summary>SalesStaff có Showroom_Scope = <paramref name="showroomIds"/>.</summary>
    protected async Task<Guid> CreateScopedStaffAsync(params Guid[] showroomIds)
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        await AsAdminAsync(() => GetRequiredService<IAdminUserShowroomAppService>()
            .ReplaceAsync(user, new ReplaceUserShowroomsInput { ShowroomIds = showroomIds.ToList() }));
        return user;
    }
}
