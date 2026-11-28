using System.Text.Json;
using System.Text.Json.Nodes;

namespace FlowForge.Core.Serialization;

/// <summary>
/// 表示将工作流 JSON 文档从一个 schema 版本升级到下一个版本的迁移。
/// </summary>
public interface IWorkflowMigration
{
    /// <summary>
    /// 获取迁移前的 schema 版本。
    /// </summary>
    int FromVersion { get; }

    /// <summary>
    /// 获取迁移后的 schema 版本。
    /// </summary>
    int ToVersion { get; }

    /// <summary>
    /// 升级工作流 JSON 根对象。
    /// </summary>
    /// <param name="document">待升级的根对象。</param>
    /// <returns>升级后的根对象。</returns>
    JsonObject Migrate(JsonObject document);
}

/// <summary>
/// 按版本顺序执行工作流文档迁移。
/// </summary>
public sealed class WorkflowMigrator
{
    /// <summary>当前支持的工作流 schema 版本。</summary>
    public const int CurrentSchemaVersion = 1;

    private readonly Dictionary<int, IWorkflowMigration> _migrations;

    /// <summary>
    /// 初始化迁移器。
    /// </summary>
    /// <param name="migrations">可用的单步迁移集合。</param>
    public WorkflowMigrator(IEnumerable<IWorkflowMigration> migrations)
    {
        ArgumentNullException.ThrowIfNull(migrations);
        _migrations = migrations.ToDictionary(migration => migration.FromVersion);
    }

    /// <summary>
    /// 创建包含内置迁移链（v0→v1）的默认迁移器。
    /// </summary>
    /// <returns>默认迁移器实例。</returns>
    public static WorkflowMigrator CreateDefault()
    {
        return new WorkflowMigrator([new V0ToV1WorkflowMigration()]);
    }

    /// <summary>
    /// 将文档升级到当前 schema 版本。
    /// </summary>
    /// <param name="document">待升级的 JSON 根对象。</param>
    /// <returns>升级后的 JSON 根对象。</returns>
    public JsonObject Upgrade(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var version = ResolveSchemaVersion(document);
        if (version < 0 || version > CurrentSchemaVersion)
        {
            throw new NotSupportedException($"不支持 schema 版本 {version}。");
        }

        while (version < CurrentSchemaVersion)
        {
            if (!_migrations.TryGetValue(version, out var migration))
            {
                throw new NotSupportedException($"缺少从 schema 版本 {version} 开始的迁移。");
            }

            document = migration.Migrate(document);
            version = migration.ToVersion;
        }

        if (version != CurrentSchemaVersion)
        {
            throw new NotSupportedException($"不支持 schema 版本 {version}。");
        }

        return document;
    }

    private static int ResolveSchemaVersion(JsonObject document)
    {
        if (!document.TryGetPropertyValue("schemaVersion", out var versionNode) || versionNode is null)
        {
            return 0;
        }

        if (versionNode is JsonValue jsonValue && jsonValue.TryGetValue<int>(out var parsedVersion))
        {
            return parsedVersion;
        }

        throw new JsonException("工作流 schemaVersion 必须是整数。");
    }
}

/// <summary>
/// 将未标记版本的初始工作流文档升级为 schema v1。
/// </summary>
public sealed class V0ToV1WorkflowMigration : IWorkflowMigration
{
    /// <inheritdoc />
    public int FromVersion => 0;

    /// <inheritdoc />
    public int ToVersion => 1;

    /// <inheritdoc />
    public JsonObject Migrate(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);
        document["schemaVersion"] = ToVersion;
        return document;
    }
}
