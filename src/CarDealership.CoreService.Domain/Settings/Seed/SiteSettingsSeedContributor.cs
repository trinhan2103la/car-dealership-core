using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CarDealership.CoreService.Seed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace CarDealership.CoreService.Settings.Seed;

/// <summary>Cấu hình seed Website_Setting demo. Chỉ <c>dev</c> và <c>demo</c> tạo dữ liệu.</summary>
public class SiteSettingsSeedOptions
{
    public string? Environment { get; set; }

    /// <summary>Thư mục chứa <c>settings.json</c>. Mặc định: <c>seed/demo</c> cạnh file chạy (host copy vào output).</summary>
    public string DataPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "seed", "demo");
}

/// <summary>
/// Seed Website_Setting demo (Req 25) từ <c>seed/demo/settings.json</c>, qua CHÍNH validator của Settings (nên seed cũng phải
/// đúng schema). Chỉ <c>dev</c>/<c>demo</c>; <c>prod</c> hoặc thiếu biến thì không tạo gì. Đã có dòng cấu hình thì GIỮ NGUYÊN
/// (không đè lên chỉnh sửa của ContentEditor), nên chạy lại không đổi gì.
/// </summary>
public class SiteSettingsSeedContributor : IDataSeedContributor, ITransientDependency
{
    public const string FileName = "settings.json";

    private static readonly JsonDocumentOptions Json = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly IRepository<SiteSettingsDocument, Guid> _documents;
    private readonly IOptions<SiteSettingsSeedOptions> _options;

    public ILogger<SiteSettingsSeedContributor> Logger { get; set; } = NullLogger<SiteSettingsSeedContributor>.Instance;

    public SiteSettingsSeedContributor(IRepository<SiteSettingsDocument, Guid> documents, IOptions<SiteSettingsSeedOptions> options)
    {
        _documents = documents;
        _options = options;
    }

    public virtual Task SeedAsync(DataSeedContext context) => SeedAsync(_options.Value);

    [UnitOfWork(isTransactional: true)]
    public virtual async Task SeedAsync(SiteSettingsSeedOptions options)
    {
        var environment = SeedEnvironment.ResolveSeeding(options.Environment);
        if (environment is null)
        {
            Logger.LogInformation("{Variable} chưa đặt hoặc là prod: không seed Website_Setting.", SeedEnvironment.Variable);
            return;
        }

        // Kiểm trước khi ghi: file sai schema thì lỗi to, không im lặng bỏ qua.
        var values = Load(options.DataPath);

        if (await _documents.FindAsync(SiteSettingsConsts.SingletonId) is not null)
        {
            Logger.LogInformation("Website_Setting đã có: giữ nguyên.");
            return;
        }

        await _documents.InsertAsync(new SiteSettingsDocument(values), autoSave: true);
        Logger.LogInformation("Seed Website_Setting ({Environment}) xong.", environment);
    }

    public static SiteSettings Load(string dataPath)
    {
        var file = Path.Combine(dataPath, FileName);
        if (!File.Exists(file))
        {
            throw new InvalidOperationException($"Thiếu file seed {FileName} trong '{dataPath}'.");
        }

        JsonElement root;
        try
        {
            root = JsonDocument.Parse(File.ReadAllText(file), Json).RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{FileName} không đọc được: {ex.Message}", ex);
        }

        var result = SiteSettingsValidator.Validate(root);
        if (!result.IsValid)
        {
            throw new InvalidOperationException(
                $"{FileName} không hợp lệ: {string.Join(", ", result.Errors.Members.OrderBy(m => m, StringComparer.Ordinal))}");
        }

        return result.Value!;
    }
}