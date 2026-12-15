using System;
using Volo.Abp.Domain.Entities;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Một phần tử của Showroom_Scope: Admin_User <see cref="UserId"/> được xử lý Lead của Showroom <see cref="ShowroomId"/>
/// (bảng <c>shr_user_showrooms</c>, khóa chính <c>(user_id, showroom_id)</c>, Req 11.5). <see cref="UserId"/> là
/// <c>AbpUsers.Id</c> của module khác nên KHÔNG có FK; <see cref="ShowroomId"/> có FK tới <c>shr_showrooms</c>.
/// </summary>
public class UserShowroom : Entity
{
    public Guid UserId { get; private set; }

    public Guid ShowroomId { get; private set; }

    private UserShowroom()
    {
        // EF Core
    }

    public UserShowroom(Guid userId, Guid showroomId)
    {
        UserId = userId;
        ShowroomId = showroomId;
    }

    public override object?[] GetKeys() => new object?[] { UserId, ShowroomId };
}