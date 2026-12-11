using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;

namespace TreeGraph.Api.NodeEavSky.Services;

public interface IAttributeCache
{
    IReadOnlyList<AttributeDefinition> GetDefinitions(string entityType);
    AttributeDefinition? GetDefinition(string entityType, string attributeName);
    void Invalidate(string entityType);

    /// <summary>
    /// 把新定义立即并入缓存。
    /// 用于「同一请求事务内先建定义、再写首值」：缓存读取走独立连接，
    /// 读不到尚未提交的新定义，需要显式并入。
    /// </summary>
    void UpsertDefinition(AttributeDefinition definition);
}

/// <summary>属性元数据缓存（单例，读取频率极高）</summary>
public class AttributeCache : IAttributeCache
{
    private readonly IMemoryCache _cache;
    private readonly IServiceScopeFactory _scopeFactory;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    public AttributeCache(IMemoryCache cache, IServiceScopeFactory scopeFactory)
    {
        _cache = cache;
        _scopeFactory = scopeFactory;
    }

    public IReadOnlyList<AttributeDefinition> GetDefinitions(string entityType)
    {
        return _cache.GetOrCreate($"eav:defs:{entityType}", entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            entry.SlidingExpiration = TimeSpan.FromMinutes(10);

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TreeGraphDbContext>();
            return db.AttributeCatalog
                .Where(a => a.EntityType == entityType)
                .OrderBy(a => a.DisplayOrder)
                .AsNoTracking()
                .ToList();
        })!;
    }

    public AttributeDefinition? GetDefinition(string entityType, string attributeName)
        => GetDefinitions(entityType).FirstOrDefault(d => d.AttributeName == attributeName);

    public void Invalidate(string entityType)
        => _cache.Remove($"eav:defs:{entityType}");

    public void UpsertDefinition(AttributeDefinition definition)
    {
        var key = $"eav:defs:{definition.EntityType}";

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TreeGraphDbContext>();

        // 缓存读取走独立连接：只能读到已提交行，因此以 DB 结果为准再并入新定义
        var list = db.AttributeCatalog
            .Where(a => a.EntityType == definition.EntityType
                        && a.AttributeId != definition.AttributeId)
            .AsNoTracking()
            .ToList();

        list.Add(definition);
        list = list.OrderBy(a => a.DisplayOrder).ToList();

        _cache.Set(key, list,
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = CacheDuration,
                SlidingExpiration = TimeSpan.FromMinutes(10)
            });
    }
}
