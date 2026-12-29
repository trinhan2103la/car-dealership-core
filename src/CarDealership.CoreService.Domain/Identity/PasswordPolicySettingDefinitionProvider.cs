using System.Globalization;
using Volo.Abp.Identity.Settings;
using Volo.Abp.Settings;

namespace CarDealership.CoreService.Identity;


/// <summary>
/// Đổi GIÁ TRỊ MẶC ĐỊNH của setting RequiredLength từ 6 (ABP) thành 12, vì ABP áp cấu hình động bằng giá trị setting và sẽ kéo ngưỡng về 6.
/// </summary>
public class PasswordPolicySettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        var requiredLength = context.GetOrNull(IdentitySettingNames.Password.RequiredLength);

        if (requiredLength != null)
        {
            requiredLength.DefaultValue = PasswordPolicy.MinLength.ToString(CultureInfo.InvariantCulture);
        }

        // Khóa đăng nhập do LoginAttemptPolicy quyết định: tắt lockout của ASP.NET Identity để hai cơ chế không chạy song song.
        var lockoutAllowed = context.GetOrNull(IdentitySettingNames.Lockout.AllowedForNewUsers);

        if (lockoutAllowed != null)
        {
            lockoutAllowed.DefaultValue = "false";
        }
    }
}