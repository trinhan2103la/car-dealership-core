using System.Linq;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace CarDealership.CoreService;

/// <summary>Ẩn mọi controller do module ABP đăng ký khỏi routing (trả 404); chỉ giữ controller của dự án (CarDealership.CoreService.*).</summary>
public class HideAbpModuleControllersConvention : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        // Loại HẲN controller khỏi ApplicationModel: Selectors.Clear() để lại route rỗng, gây AmbiguousMatchException (ví dụ khi mở Swagger).
        var toRemove = application.Controllers
            .Where(c => !(c.ControllerType.Namespace ?? string.Empty)
                .StartsWith("CarDealership.CoreService"))
            .ToList();

        foreach (var controller in toRemove)
        {
            application.Controllers.Remove(controller);
        }
    }
}
