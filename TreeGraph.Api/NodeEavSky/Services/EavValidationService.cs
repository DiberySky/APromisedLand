using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Api.NodeEavSky.Services;

/// <summary>EAV 验证引擎：必填 -> 类型转换 -> 枚举约束 -> 规则校验</summary>
public class EavValidationService
{
    private readonly IOptionSetCache _optionSetCache;

    public EavValidationService(IOptionSetCache optionSetCache)
    {
        _optionSetCache = optionSetCache;
    }

    /// <summary>
    /// 验证属性值（基础类型）。
    ///
    /// ★ 方案A：int 恒存 ValueInt（必须为整数），decimal 恒存 ValueDecimal。
    ///   计量单位不再结构化存储，仅以 "-单位" 命名约定出现在 DisplayName。
    /// </summary>
    public ValidationResult ValidateBaseValue(AttributeDefinition def, object? value)
    {
        var errors = new List<ValidationError>();

        // 单选类型：必填默认值放行逻辑与基础类型不同，走独立分支
        if (def.DataType == EavDataTypes.SingleChoice)
            return ValidateSingleChoice(def, value);

        // property_tree：值为 PropertyTreeValue { rootId, name }（null 已由上方必填检查拦截）。
        // 名称必填/根节点存在性由写侧 ApplyPropertyTreeAsync 保证，此处仅校验值类型。
        if (def.DataType == EavDataTypes.PropertyTree)
        {
            if (value is null) return new ValidationResult(true, errors);
            if (value is not PropertyTreeValue)
            {
                errors.Add(new(def.AttributeName,
                    "属性树值格式错误，应为对象 { rootId?, name? }"));
                return new ValidationResult(false, errors);
            }
            return new ValidationResult(true, errors);
        }

        // 必填校验
        if (def.IsRequired && value is null)
        {
            errors.Add(new(def.AttributeName, "必填字段"));
            return new ValidationResult(false, errors);
        }
        if (value is null) return new ValidationResult(true, errors);

        // 数量类型：解包为裸数值
        if (def.DataType is EavDataTypes.Int or EavDataTypes.Decimal)
        {
            var numericValue = UnwrapNumeric(value);
            if (numericValue is null)
            {
                errors.Add(new(def.AttributeName, "数值格式错误"));
                return new ValidationResult(false, errors);
            }

            // ★ int 必须为整数
            if (def.DataType == EavDataTypes.Int
                && numericValue.Value != Math.Truncate(numericValue.Value))
            {
                errors.Add(new(def.AttributeName,
                    $"int 类型不接受小数，收到 {numericValue.Value}"));
                return new ValidationResult(false, errors);
            }

            ValidateNumericRange(def, numericValue.Value, errors);

            return new ValidationResult(errors.Count == 0, errors);
        }

        // 类型转换
        if (!TryConvert(def.DataType, value, out var converted))
        {
            errors.Add(new(def.AttributeName, $"类型不匹配，期望 {def.DataType}"));
            return new ValidationResult(false, errors);
        }

        // 枚举约束
        if (def.AllowedValues is not null && converted is not null)
        {
            var allowed = def.AllowedValues.RootElement.EnumerateArray()
                .Select(x => x.GetString()).ToList();
            if (!allowed.Contains(converted.ToString()))
                errors.Add(new(def.AttributeName, "值不在允许范围内"));
        }

        // 规则校验（正则、日期范围等）
        if (def.ValidationRule is not null)
            ValidateRule(def, converted, errors);

        return new ValidationResult(errors.Count == 0, errors);
    }

    /// <summary>单选类型验证：null 且存在默认选项时放行（写入端自动填充默认值），否则校验选项存在性</summary>
    private ValidationResult ValidateSingleChoice(AttributeDefinition def, object? value)
    {
        var errors = new List<ValidationError>();
        var set = def.RefOptionSetId is { } sid ? _optionSetCache.GetSet(sid) : null;

        if (value is null)
        {
            if (set is { } s && s.Items.Any(i => i.IsDefault))
                return new ValidationResult(true, errors);

            if (def.IsRequired)
                errors.Add(new(def.AttributeName, "必填字段"));

            return new ValidationResult(errors.Count == 0, errors);
        }

        if (set is null)
        {
            // 未引用选项集：使用属性上的内联可选项（AllowedValues）
            var inline = ExtractInlineOptions(def.AllowedValues);
            if (inline.Count == 0)
            {
                errors.Add(new(def.AttributeName, "属性未绑定选项集或内联可选项"));
                return new ValidationResult(false, errors);
            }

            var valueStr = value.ToString() ?? "";
            if (!inline.Contains(valueStr, StringComparer.Ordinal))
            {
                errors.Add(new(def.AttributeName,
                    $"值 '{valueStr}' 不在内联可选项中，有效值：{string.Join(", ", inline)}"));
            }

            return new ValidationResult(errors.Count == 0, errors);
        }

        var valueText = value.ToString() ?? "";
        if (set.Items.All(i => i.Value != valueText))
        {
            var validValues = string.Join(", ", set.Items.Select(i => i.Value));
            errors.Add(new(def.AttributeName,
                $"值 '{valueText}' 不在选项集中，有效值：{validValues}"));
        }

        return new ValidationResult(errors.Count == 0, errors);
    }

    /// <summary>从 AllowedValues JSON 数组读取内联可选项（按输入顺序去重）。</summary>
    private static List<string> ExtractInlineOptions(JsonDocument? allowed)
    {
        if (allowed is null || allowed.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        return allowed.RootElement.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static decimal? UnwrapNumeric(object value)
    {
        return value switch
        {
            decimal d => d,
            int i => i,
            long l => l,
            double db => (decimal)db,
            string s when decimal.TryParse(s, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };
    }

    private static void ValidateNumericRange(
        AttributeDefinition def, decimal value, List<ValidationError> errors)
    {
        if (def.ValidationRule is null) return;
        var rule = def.ValidationRule.RootElement;

        if (rule.TryGetProperty("min", out var min)
            && decimal.TryParse(min.ToString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var minVal)
            && value < minVal)
            errors.Add(new(def.AttributeName, $"不能小于 {minVal}"));

        if (rule.TryGetProperty("max", out var max)
            && decimal.TryParse(max.ToString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var maxVal)
            && value > maxVal)
            errors.Add(new(def.AttributeName, $"不能大于 {maxVal}"));

        // 小数精度（ValidationRule.precision）：仅对 decimal 生效，约束小数位上限
        if (def.DataType == EavDataTypes.Decimal
            && rule.TryGetProperty("precision", out var prec)
            && prec.TryGetInt32(out var p)
            && p >= 0
            && value != decimal.Round(value, p))
            errors.Add(new(def.AttributeName, $"小数位不能超过 {p} 位"));
    }

    public bool TryConvert(string dataType, object value, out object? converted)
    {
        converted = null;
        try
        {
            converted = dataType switch
            {
                EavDataTypes.Int => Convert.ToInt64(value),
                EavDataTypes.Decimal => Convert.ToDecimal(value),
                EavDataTypes.Bool => Convert.ToBoolean(value),
                EavDataTypes.Datetime => value is DateTimeOffset dto
                    ? dto
                    : DateTimeOffset.Parse(value.ToString()!,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
                EavDataTypes.Date => value is DateOnly d
                    ? d
                    : DateOnly.Parse(value.ToString()!, CultureInfo.InvariantCulture),
                EavDataTypes.Time => value is TimeOnly t
                    ? t
                    : TimeOnly.Parse(value.ToString()!, CultureInfo.InvariantCulture),
                EavDataTypes.String => value.ToString(),
                EavDataTypes.Json => value is JsonDocument jd
                    ? jd
                    : JsonDocument.Parse(JsonSerializer.Serialize(value)),
                _ => value.ToString()
            };
            return converted is not null;
        }
        catch { return false; }
    }

    private static void ValidateRule(
        AttributeDefinition def, object? value, List<ValidationError> errors)
    {
        var rule = def.ValidationRule!.RootElement;

        switch (def.DataType)
        {
            case EavDataTypes.Date when value is DateOnly dt:
                if (rule.TryGetProperty("minDate", out var minD)
                    && dt < DateOnly.Parse(minD.GetString()!))
                    errors.Add(new(def.AttributeName, "日期超出范围"));
                if (rule.TryGetProperty("maxDate", out var maxD)
                    && dt > DateOnly.Parse(maxD.GetString()!))
                    errors.Add(new(def.AttributeName, "日期超出范围"));
                break;

            case EavDataTypes.Time when value is TimeOnly tm:
                if (rule.TryGetProperty("minTime", out var minT)
                    && tm < TimeOnly.Parse(minT.GetString()!))
                    errors.Add(new(def.AttributeName, "时间超出范围"));
                if (rule.TryGetProperty("maxTime", out var maxT)
                    && tm > TimeOnly.Parse(maxT.GetString()!))
                    errors.Add(new(def.AttributeName, "时间超出范围"));
                break;

            case EavDataTypes.String when value is string str:
                if (rule.TryGetProperty("regex", out var regex)
                    && !Regex.IsMatch(str, regex.GetString()!))
                    errors.Add(new(def.AttributeName,
                        rule.TryGetProperty("message", out var m)
                            ? m.GetString()! : "格式不正确"));
                break;

            }
    }
}

public class EavValidationException : Exception
{
    public List<ValidationError> Errors { get; }
    public EavValidationException(List<ValidationError> errors)
        : base("EAV validation failed") => Errors = errors;
}
