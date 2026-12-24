using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Catalog;
using CarDealership.CoreService.Catalog.CarModels;
using CarDealership.CoreService.Showrooms;
using Volo.Abp.Domain.Repositories;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Nhận Lead công khai từ BFF (Req 5). Không có <c>[Authorize]</c> của ABP (không cần phiên Admin) nhưng vẫn qua Edge key và
/// Service_Credential ở Host. Lỗi nghiệp vụ trả THEO TỪNG TRƯỜNG (400) để BFF ánh xạ thành 400 cho khách (Req 5.18).
/// Honeypot có giá trị: lưu Lead trạng thái Spam nhưng phản hồi giống thật; Spam không dự phần vào Possible_Duplicate (Req 5.12, 5.13).
/// </summary>
public class LeadSubmissionAppService : LeadAppServiceBase, ILeadSubmissionAppService
{
    private const int MaxCodeAttempts = 5;

    private readonly IRepository<Lead, Guid> _leads;
    private readonly IRepository<CarModel, Guid> _carModels;
    private readonly IShowroomLookup _showrooms;
    private readonly DuplicateDetector _duplicates;

    public LeadSubmissionAppService(
        IRepository<Lead, Guid> leads,
        IRepository<CarModel, Guid> carModels,
        IShowroomLookup showrooms,
        DuplicateDetector duplicates)
    {
        _leads = leads;
        _carModels = carModels;
        _showrooms = showrooms;
        _duplicates = duplicates;
    }

    public virtual async Task<SubmitLeadResultDto> SubmitAsync(SubmitLeadInput input)
    {
        var now = NowUtc;
        var data = new LeadInput(
            input.Type, input.FullName, input.Phone, input.Email, input.Message, input.CarModelId, input.ShowroomId, ToUtc(input.PreferredAt));

        var errors = Lead.Validate(data, out var phone);
        if (!input.Consent)
        {
            errors.Add("consent", "Cần đồng ý xử lý dữ liệu cá nhân.");
        }

        if (input.CarModelId is { } carModelId)
        {
            var model = await _carModels.FindAsync(carModelId);
            if (model is null || model.Status != CatalogStatus.Published)
            {
                errors.Add("carModelId", "Mẫu xe này hiện không nhận đăng ký.");
            }
        }

        if (input.ShowroomId is { } showroomId)
        {
            var showroom = await _showrooms.FindAsync(showroomId);
            if (showroom is null || !showroom.IsActive)
            {
                errors.Add("showroomId", "Showroom này hiện không hoạt động.");
            }
            else if (input.Type == LeadType.TestDrive && data.PreferredAtUtc is { } preferred)
            {
                var problem = TestDriveWindow.Check(preferred, now, ToWindows(showroom.OpeningHours));
                if (problem != TestDriveWindow.Problem.None)
                {
                    errors.Add("preferredAt", TestDriveWindow.Describe(problem));
                }
            }
        }

        if (input.Honeypot)
        {
            // Bot: lưu Spam nếu dữ liệu đủ hợp lệ để lưu; ngược lại trả mã giả. Cả hai đều giống phản hồi thật.
            if (errors.Any)
            {
                return new SubmitLeadResultDto { ReferenceCode = ReferenceCodeGenerator.Generate(now) };
            }
        }
        else
        {
            errors.ThrowIfAny();
        }

        var code = await NewReferenceCodeAsync(now);
        var lead = Lead.Create(GuidGenerator.Create(), code, data, phone, now, spam: input.Honeypot);
        if (!input.Honeypot)
        {
            var original = await _duplicates.FindOriginalAsync(phone, data.Type, data.CarModelId, now);
            if (original is not null)
            {
                lead.MarkPossibleDuplicate(original.Id);
            }
        }

        await _leads.InsertAsync(lead, autoSave: true);
        return new SubmitLeadResultDto { ReferenceCode = lead.ReferenceCode };
    }

    private async Task<string> NewReferenceCodeAsync(DateTime now)
    {
        for (var attempt = 0; attempt < MaxCodeAttempts; attempt++)
        {
            var code = ReferenceCodeGenerator.Generate(now);
            if (!await _leads.AnyAsync(l => l.ReferenceCode == code))
            {
                return code;
            }
        }

        throw new InvalidOperationException("Không sinh được mã tham chiếu duy nhất.");
    }
}