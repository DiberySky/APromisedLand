#if DEBUG
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace TreeGraph.Blazor.Shared.Common.Dev;

/// <summary>
/// DEBUG 专用：把弹窗内容组件类型还原为 .razor 源文件路径。
/// 策略：
///   1. 读 Razor SDK Debug 构建生成的 RazorSourceChecksumAttribute（含源文件路径）；
///   2. 回退：从 AppContext.BaseDirectory 向上找 .sln，再按「类型名.razor」搜索（Razor 约定类名=文件名）。
/// 结果带缓存；仅 Dev 环境使用，Release 不编译。
/// </summary>
public static class DevSourceFileLocator
{
    private static readonly Dictionary<string, string?> FileIndexCache = new(StringComparer.OrdinalIgnoreCase);
    private static string? _solutionRoot;
    private static bool _solutionRootSearched;

    private static readonly HttpClient MapHttpClient = new();
    private static List<SourceMapEntry>? _browserEntries;
    private static bool _browserMapLoaded;
    private static string? _browserMapBase;

    /// <summary>
    /// 统一入口：浏览器（WASM）无文件系统，改用构建期生成的 dev/razor-sources.json 映射；
    /// 桌面端（Maui）仍走文件系统搜索。找不到返回 null。
    /// </summary>
    public static async Task<string?> LocateAsync(Type componentType, Uri baseUri,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsBrowser())
        {
            return Locate(componentType);
        }

        await EnsureBrowserMapAsync(baseUri, cancellationToken);
        return _browserEntries is null ? null : ResolveFromEntries(componentType, _browserEntries);
    }

    private static async Task EnsureBrowserMapAsync(Uri baseUri, CancellationToken cancellationToken)
    {
        var key = baseUri.ToString();
        if (_browserMapLoaded && string.Equals(_browserMapBase, key, StringComparison.Ordinal))
        {
            return;
        }

        _browserMapLoaded = true;
        _browserMapBase = key;

        try
        {
            var json = await MapHttpClient.GetStringAsync(new Uri(baseUri, "dev/razor-sources.json"),
                cancellationToken);
            var map = JsonSerializer.Deserialize<SourceMap>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                AllowTrailingCommas = true
            });
            _browserEntries = map?.Entries;
        }
        catch
        {
            // 映射文件缺失（Release 构建或尚未生成）：静默降级为「路径未定位到」；
            // 复位标记，服务端补齐映射文件后再次点击可重试。
            _browserEntries = null;
            _browserMapLoaded = false;
        }
    }

    private static string? ResolveFromEntries(Type type, List<SourceMapEntry> entries)
    {
        var fileName = DisplayFileName(type);
        var candidates = entries
            .Where(e => string.Equals(e.File, fileName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        if (candidates.Count == 1)
        {
            return Normalize(candidates[0].Path);
        }

        // 同名文件多处存在时：优先程序集（=项目目录）匹配，再按命名空间尾段与目录段择优。
        var assemblyName = type.Assembly.GetName().Name;
        var sameAssembly = candidates
            .Where(e => string.Equals(e.Assembly, assemblyName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (sameAssembly.Count == 1)
        {
            return Normalize(sameAssembly[0].Path);
        }

        var pool = sameAssembly.Count > 0 ? sameAssembly : candidates;
        var nsParts = (type.Namespace ?? "").Split('.', StringSplitOptions.RemoveEmptyEntries);
        return Normalize(pool
            .OrderByDescending(e => ScoreNamespaceMatch(Normalize(e.Path), nsParts))
            .First().Path);
    }

    private static string Normalize(string path) => path.Replace('/', '\\');

    /// <summary>返回源文件完整路径；找不到返回 null。</summary>
    public static string? Locate(Type componentType)
    {
        var fromAttribute = LocateFromSourceChecksum(componentType);
        if (fromAttribute is not null)
        {
            return fromAttribute;
        }

        return LocateByFileName(componentType);
    }

    /// <summary>显示用文件名：剥离泛型 arity（TreeNodeActionsDialog`1 → TreeNodeActionsDialog.razor）。</summary>
    public static string DisplayFileName(Type componentType)
        => componentType.Name.Split('`')[0] + ".razor";

    private static string? LocateByFileName(Type type)
    {
        var fileName = DisplayFileName(type);

        lock (FileIndexCache)
        {
            if (FileIndexCache.TryGetValue(fileName, out var cached))
            {
                return cached;
            }

            string? found = null;
            var root = FindSolutionRoot();
            if (root is not null)
            {
                var candidates = Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories)
                    .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                             && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                    .ToList();

                // 同名文件多处存在时（如 APromisedLand.Razor 与 TreeGraph.Blazor.Shared 各有
                // TreeNodeActionsDialog.razor）：按命名空间尾段与目录段匹配度择优。
                var nsParts = (type.Namespace ?? "").Split('.',
                    StringSplitOptions.RemoveEmptyEntries);
                found = candidates
                    .OrderByDescending(f => ScoreNamespaceMatch(f, nsParts))
                    .FirstOrDefault();
            }

            FileIndexCache[fileName] = found;
            return found;
        }
    }

    private static int ScoreNamespaceMatch(string path, string[] nsParts)
    {
        // 统一按 '/' 与 '\\' 切分：浏览器端路径来自构建期映射，可能与当前平台分隔符不同。
        var dirParts = path.Split('/', '\\');
        var score = 0;
        for (var i = 1; i <= nsParts.Length && i + 1 <= dirParts.Length; i++)
        {
            if (string.Equals(nsParts[^i], dirParts[^(i + 1)], StringComparison.OrdinalIgnoreCase))
            {
                score++;
            }
            else
            {
                break;
            }
        }

        return score;
    }

    private static string? LocateFromSourceChecksum(Type type)
    {
        foreach (var attr in type.GetCustomAttributesData())
        {
            if (attr.AttributeType.FullName != "Microsoft.AspNetCore.Razor.Hosting.RazorSourceChecksumAttribute")
            {
                continue;
            }

            // 构造参数：(string algorithm, string checksum, string filePath)
            if (attr.ConstructorArguments.Count < 3 ||
                attr.ConstructorArguments[2].Value is not string path ||
                string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            // 绝对路径直接可用
            if (Path.IsPathRooted(path) && File.Exists(path))
            {
                return path;
            }

            // 项目相对路径（如 /Components/Layout/X.razor）：拼到解决方案根目录下逐项目探测
            var root = FindSolutionRoot();
            if (root is null)
            {
                return null;
            }

            var trimmed = path.TrimStart('/', '\\');
            var hit = Directory.EnumerateFiles(root, Path.GetFileName(trimmed), SearchOption.AllDirectories)
                .FirstOrDefault(f => f.Replace('\\', '/').EndsWith(trimmed.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
            return hit;
        }

        return null;
    }

    private static string? FindSolutionRoot()
    {
        if (_solutionRootSearched)
        {
            return _solutionRoot;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (dir.EnumerateFiles("*.sln").Any())
            {
                _solutionRoot = dir.FullName;
                break;
            }

            dir = dir.Parent;
        }

        _solutionRootSearched = true;
        return _solutionRoot;
    }

    private sealed class SourceMap
    {
        public List<SourceMapEntry> Entries { get; set; } = [];
    }

    private sealed class SourceMapEntry
    {
        public string Assembly { get; set; } = string.Empty;
        public string File { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
    }
}
#endif

