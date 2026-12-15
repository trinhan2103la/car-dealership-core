using System.Collections.Generic;
using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Showroom Active cho BFF (Public_Website). Vẫn cần Edge key + Service_Credential scope=bff (fallback policy) nhưng không
/// cần phiên Admin.
/// </summary>
[Route("api/showrooms/public")]
public class PublicShowroomController : CoreServiceController
{
    private readonly IPublicShowroomAppService _showrooms;

    public PublicShowroomController(IPublicShowroomAppService showrooms)
    {
        _showrooms = showrooms;
    }

    [HttpGet]
    public virtual Task<List<PublicShowroomDto>> GetListAsync([FromQuery] PublicShowroomListInput input) => _showrooms.GetListAsync(input);
}