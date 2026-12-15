using System.Collections.Generic;
using CarDealership.CoreService.Showrooms;
using Npgsql;
using Volo.Abp;

namespace CarDealership.CoreService.EntityFrameworkCore.Showrooms;

/// <summary>
/// DB là nơi quyết định cuối về tên Showroom trùng, kể cả khi hai request đến đồng thời (Req 11.1): kiểm bằng
/// <c>AnyAsync</c> trước khi insert luôn có race. Vi phạm UNIQUE (SQLSTATE 23505) của ràng buộc Showrooms được dịch
/// sang <see cref="BusinessException"/> mã <see cref="ShowroomErrorCodes.Duplicate"/> kèm tên trường (HTTP 409).
/// </summary>
public static class ShowroomUniqueViolations
{
    private const string UniqueViolationSqlState = "23505";

    private static readonly IReadOnlyDictionary<string, string> FieldByConstraint = new Dictionary<string, string>
    {
        [ShowroomConstraints.ShowroomName] = "name",
    };

    /// <summary>Trả lỗi 409 nếu <paramref name="exception"/> là vi phạm UNIQUE của một ràng buộc Showrooms đã biết, ngược lại null.</summary>
    public static BusinessException? TryTranslate(PostgresException exception)
    {
        if (exception.SqlState != UniqueViolationSqlState
            || exception.ConstraintName is null
            || !FieldByConstraint.TryGetValue(exception.ConstraintName, out var field))
        {
            return null;
        }

        return ShowroomExceptions.Duplicate(field);
    }
}