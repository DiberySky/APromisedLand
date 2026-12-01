using System.Collections;
using System.Text.Json;

namespace TreeGraph.Shared.NodeEavSky;

/// <summary>
/// 文件属性约束（存在 AttributeDefinition.ValidationRule jsonb 中，无需新增列/迁移）。
///
/// 规则 shape：
/// {
///   "fileCategory": "image" | "video" | "audio" | "document" | "custom" | "all",
///   "allowedExtensions": ["jpg","png"],   // 仅 custom 时来源；预设分类由代码映射
///   "maxSizeBytes": 10485760              // 可选，&lt;=0 视为不限制
/// }
///
/// 同时被客户端（FileField / EavFieldValidator）与服务端（EavValidationService）共用，
/// 保证「选文件时拦截」与「写库时兜底」语义一致。
/// </summary>
public static class FileConstraints
{
    public const string CategoryAll = "all";
    public const string CategoryImage = "image";
    public const string CategoryVideo = "video";
    public const string CategoryAudio = "audio";
    public const string CategoryDocument = "document";
    public const string CategoryCustom = "custom";

    /// <summary>分类下拉项（顺序即展示顺序）。</summary>
    public static readonly IReadOnlyList<(string Value, string Label)> CategoryOptions = new[]
    {
        (CategoryAll, "不限制"),
        (CategoryImage, "照片"),
        (CategoryVideo, "视频"),
        (CategoryAudio, "音频"),
        (CategoryDocument, "文档"),
        (CategoryCustom, "自定义"),
    };

    /// <summary>预设分类对应的扩展名（小写、无点）。</summary>
    public static readonly IReadOnlyDictionary<string, string[]> PresetExtensions =
        new Dictionary<string, string[]>
        {
            [CategoryAll] = Array.Empty<string>(),
            [CategoryImage] = new[] { "jpg", "jpeg", "png", "gif", "bmp", "webp", "svg", "ico", "heic", "heif" },
            [CategoryVideo] = new[] { "mp4", "mov", "avi", "mkv", "webm", "flv", "wmv", "m4v" },
            [CategoryAudio] = new[] { "mp3", "wav", "flac", "aac", "ogg", "m4a" },
            [CategoryDocument] = new[] { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "csv", "md" },
        };

    /// <summary>自定义分类下可选的扩展名（值=小写无点，标签=中文），复选框数据源。</summary>
    public static readonly IReadOnlyList<(string Value, string Label)> CustomExtensionOptions = new[]
    {
        ("jpg", "JPG 图片"),
        ("jpeg", "JPEG 图片"),
        ("png", "PNG 图片"),
        ("gif", "GIF 动图"),
        ("bmp", "BMP 图片"),
        ("webp", "WebP 图片"),
        ("svg", "SVG 矢量图"),
        ("ico", "ICO 图标"),
        ("heic", "HEIC 图片"),
        ("heif", "HEIF 图片"),
        ("pdf", "PDF 文档"),
        ("doc", "Word 97-2003"),
        ("docx", "Word 文档"),
        ("xls", "Excel 97-2003"),
        ("xlsx", "Excel 表格"),
        ("ppt", "PPT 97-2003"),
        ("pptx", "PPT 演示"),
        ("txt", "TXT 文本"),
        ("csv", "CSV 表格"),
        ("md", "Markdown"),
        ("mp4", "MP4 视频"),
        ("mov", "MOV 视频"),
        ("avi", "AVI 视频"),
        ("mkv", "MKV 视频"),
        ("webm", "WebM 视频"),
        ("flv", "FLV 视频"),
        ("wmv", "WMV 视频"),
        ("m4v", "M4V 视频"),
        ("mp3", "MP3 音频"),
        ("wav", "WAV 音频"),
        ("flac", "FLAC 无损"),
        ("aac", "AAC 音频"),
        ("ogg", "OGG 音频"),
        ("m4a", "M4A 音频"),
    };

    // ============================================================
    // 解析
    // ============================================================

    public static string GetCategory(JsonElement? rule)
        => rule is { ValueKind: JsonValueKind.Object } obj
           && obj.TryGetProperty("fileCategory", out var c)
           && c.ValueKind == JsonValueKind.String
            ? c.GetString() ?? CategoryAll
            : CategoryAll;

    /// <summary>生效的允许扩展名列表（小写无点）；空数组 = 不限制。</summary>
    public static string[] GetAllowedExtensions(JsonElement? rule)
    {
        if (rule is not { ValueKind: JsonValueKind.Object } obj)
            return Array.Empty<string>();

        var category = GetCategory(obj);
        if (category == CategoryCustom)
        {
            return obj.TryGetProperty("allowedExtensions", out var exts)
                   && exts.ValueKind == JsonValueKind.Array
                ? exts.EnumerateArray()
                    .Where(x => x.ValueKind == JsonValueKind.String)
                    .Select(x => NormalizeExt(x.GetString()))
                    .Where(x => x.Length > 0)
                    .ToArray()
                : Array.Empty<string>();
        }
        return PresetExtensions.TryGetValue(category, out var list) ? list : Array.Empty<string>();
    }

    /// <summary>最大体积（字节）；无限制返回 null。</summary>
    public static long? GetMaxSizeBytes(JsonElement? rule)
    {
        if (rule is not { ValueKind: JsonValueKind.Object } obj) return null;
        if (obj.TryGetProperty("maxSizeBytes", out var m) && m.TryGetInt64(out var v) && v > 0)
            return v;
        return null;
    }

    // ============================================================
    // 校验
    // ============================================================

    /// <summary>校验文件元信息，返回错误消息列表（空 = 通过）。</summary>
    public static List<string> Validate(string? fileName, long size, JsonElement? rule)
    {
        var errors = new List<string>();

        var allowed = GetAllowedExtensions(rule);
        if (allowed.Length > 0 && !string.IsNullOrEmpty(fileName))
        {
            var ext = NormalizeExt(Path.GetExtension(fileName));
            if (ext.Length == 0 || !allowed.Contains(ext))
                errors.Add($"不支持的文件类型，允许：{string.Join("、", allowed.Select(e => "." + e))}");
        }

        var max = GetMaxSizeBytes(rule);
        if (max is { } limit && size > limit)
            errors.Add($"文件大小超过限制（最大 {FormatSize(limit)}）");

        return errors;
    }

    /// <summary>
    /// 从属性值（string / JsonElement / JsonDocument / 字典）中提取 fileName 与 size 后校验。
    /// 无法解析时返回空列表（不报错；服务端 TryConvert 已保证是合法 JSON）。
    /// </summary>
    public static List<string> ValidateValue(object? value, JsonElement? rule)
    {
        var (fileName, size) = ExtractFileMeta(value);
        return fileName is null ? new List<string>() : Validate(fileName, size, rule);
    }

    // ============================================================
    // 派生 InputFile accept
    // ============================================================

    /// <summary>派生 InputFile 的 accept 属性；无约束返回 null（调用方渲染 */*）。</summary>
    public static string? GetAcceptAttribute(JsonElement? rule)
    {
        var category = GetCategory(rule);
        return category switch
        {
            CategoryImage => "image/*",
            CategoryVideo => "video/*",
            CategoryAudio => "audio/*",
            CategoryDocument or CategoryCustom =>
                DotJoin(GetAllowedExtensions(rule)) is { Length: > 0 } s ? s : null,
            _ => null,
        };
    }

    // ============================================================
    // 构建 / 合并 ValidationRule
    // ============================================================

    /// <summary>
    /// 把「分类 + 自定义扩展名文本 + 最大体积(MB)」合并进原 ValidationRule：
    /// 保留其他键（如 precision），仅重写文件约束相关键；无任何约束且无其他键时返回 null（清空规则）。
    /// </summary>
    public static JsonElement? MergeRule(
        JsonElement? original, string? category, string? customExtensionsText, long? maxSizeMb)
    {
        var cat = string.IsNullOrWhiteSpace(category) ? CategoryAll : category;
        var exts = ParseExtensionsText(customExtensionsText);
        var maxBytes = maxSizeMb is { } mb && mb > 0 ? (long?)mb * 1024 * 1024 : null;

        var dict = new Dictionary<string, JsonElement>();
        if (original is { ValueKind: JsonValueKind.Object } obj)
        {
            foreach (var p in obj.EnumerateObject())
            {
                // 剔除旧的文件约束键，按当前选择重写
                if (p.Name is "fileCategory" or "allowedExtensions" or "maxSizeBytes")
                    continue;
                dict[p.Name] = p.Value.Clone();
            }
        }

        if (cat != CategoryAll)
            dict["fileCategory"] = JsonSerializer.SerializeToElement(cat);
        if (cat == CategoryCustom && exts.Length > 0)
            dict["allowedExtensions"] = JsonSerializer.SerializeToElement(exts);
        if (maxBytes is { } b)
            dict["maxSizeBytes"] = JsonSerializer.SerializeToElement(b);

        return dict.Count == 0 ? null : JsonSerializer.SerializeToElement(dict);
    }

    /// <summary>从 ValidationRule 解析「自定义扩展名文本」（仅 custom 时有意义），回填表单用。</summary>
    public static string ExtractExtensionsText(JsonElement? rule)
        => rule is { ValueKind: JsonValueKind.Object } obj
           && GetCategory(obj) == CategoryCustom
           && obj.TryGetProperty("allowedExtensions", out var exts)
           && exts.ValueKind == JsonValueKind.Array
            ? string.Join(",", exts.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => NormalizeExt(x.GetString()))
                .Where(x => x.Length > 0))
            : "";

    /// <summary>从 ValidationRule 解析最大体积（MB），回填表单用；无限制返回 null。</summary>
    public static long? ExtractMaxSizeMb(JsonElement? rule)
        => GetMaxSizeBytes(rule) is { } bytes ? (long?)Math.Ceiling(bytes / (1024.0 * 1024.0)) : null;

    // ============================================================
    // 工具
    // ============================================================

    public static string NormalizeExt(string? ext)
        => (ext ?? "").Trim().TrimStart('.').ToLowerInvariant();

    /// <summary>把逗号分隔的扩展名文本拆成小写无点集合（复选框回填用）。</summary>
    public static HashSet<string> ParseExtensionsSet(string? text)
        => ParseExtensionsText(text).ToHashSet();

    private static string[] ParseExtensionsText(string? text)
        => (text ?? "")
            .Split(new[] { ',', '，', ';', '；', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizeExt)
            .Where(x => x.Length > 0)
            .Distinct()
            .ToArray();

    private static string DotJoin(IEnumerable<string> exts)
        => string.Join(",", exts.Select(e => "." + e));

    public static string FormatSize(long bytes)
        => bytes >= 1024 * 1024 ? $"{bytes / 1024.0 / 1024.0:F1} MB"
           : bytes >= 1024 ? $"{bytes / 1024.0:F1} KB"
           : $"{bytes} B";

    private static (string? FileName, long Size) ExtractFileMeta(object? value)
    {
        switch (value)
        {
            case null:
                return (null, 0);
            case string s when !string.IsNullOrWhiteSpace(s):
                try
                {
                    using var doc = JsonDocument.Parse(s);
                    return ExtractFromElement(doc.RootElement);
                }
                catch { return (null, 0); }
            case JsonElement e:
                return ExtractFromElement(e);
            case JsonDocument d:
                return ExtractFromElement(d.RootElement);
            case IDictionary dict:
                return (
                    dict["fileName"]?.ToString(),
                    dict["size"] is { } sz && long.TryParse(sz.ToString(), out var l) ? l : 0);
            default:
                return (null, 0);
        }
    }

    private static (string? FileName, long Size) ExtractFromElement(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return (null, 0);
        var fileName = e.TryGetProperty("fileName", out var fn) && fn.ValueKind == JsonValueKind.String
            ? fn.GetString()
            : null;
        var size = e.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var s) ? s : 0;
        return (fileName, size);
    }
}
