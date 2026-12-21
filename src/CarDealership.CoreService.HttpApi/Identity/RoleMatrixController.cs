using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CarDealership.CoreService.Identity;

/// <summary>Ma trận Role × Permission, chỉ đọc (chỉ BFF gọi). Quyền <c>Users.Manage</c> kiểm ở service.</summary>
[Route("api/app/roles/matrix")]
public class RoleMatrixController : CoreServiceController
{
    private readonly IRoleMatrixAppService _matrix;

    public RoleMatrixController(IRoleMatrixAppService matrix)
    {
        _matrix = matrix;
    }

    [HttpGet]
    public virtual Task<RoleMatrixDto> GetAsync() => _matrix.GetAsync();
}