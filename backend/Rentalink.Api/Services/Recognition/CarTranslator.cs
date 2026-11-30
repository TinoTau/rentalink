using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rentalink.Api.DTOs;

namespace Rentalink.Api.Services.Recognition;

/// <summary>
/// 车主点「翻译成英文」时，把表单里用中文填的车辆信息补上英文：车主规则、油费规则、包含里程、取车 / 还车地点。
/// 只补缺的英文：英文为空、和中文一样、或者里面还有中文字。车主自己写好的英文不动。
/// 只返回补好的表单，不保存；车主看过、改过再保存。保存时不会自动翻译。
/// </summary>
public sealed partial class CarTranslator(IVisionModel model)
{
    private const string System = """
        Translate a private car owner's rental listing from Chinese into short, natural New Zealand English for overseas renters.
        Keep amounts, numbers, phone numbers and brand names exactly. Use the usual English names for New Zealand places
        (e.g. 基督城 → Christchurch, 皇后镇 → Queenstown, 机场 → Airport). Return every list with the same number of items in the same order.
        """;

    [GeneratedRegex(@"\p{IsCJKUnifiedIdeographs}")]
    private static partial Regex Chinese();

    /// <summary>英文是否需要补：空着、和中文一样、或者还带中文字（中文本身有内容时）。</summary>
    private static bool Missing(string zh, string en) =>
        zh.Trim().Length > 0 && (en.Trim().Length == 0 || en.Trim() == zh.Trim() || Chinese().IsMatch(en));

    private static bool RulesMissing(CarInputDto car) =>
        car.Rules.Any(r => r.Trim().Length > 0) &&
        (Clean(car.RulesEn).Count != Clean(car.Rules).Count || car.RulesEn.Any(r => Chinese().IsMatch(r)));

    private static List<string> Clean(List<string> lines) => lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    public static bool Needed(CarInputDto car) =>
        RulesMissing(car) ||
        Missing(car.FuelRule, car.FuelRuleEn) ||
        Missing(car.KmIncludedZh, car.KmIncludedEn) ||
        car.Pickups.Concat(car.Returns).Any(p => Missing(p.Zh, p.En));

    /// <summary>补好英文的表单。没有要翻译的内容时原样返回，不调用 AI。</summary>
    public async Task<CarInputDto> TranslateAsync(CarInputDto car, CancellationToken cancellationToken)
    {
        if (!Needed(car))
        {
            return car;
        }

        car.Rules = Clean(car.Rules);
        car.RulesEn = Clean(car.RulesEn);

        var places = car.Pickups.Concat(car.Returns).Where(p => Missing(p.Zh, p.En)).Select(p => p.Zh).Distinct().ToList();
        var input = new JsonObject
        {
            ["rules"] = new JsonArray([.. car.Rules.Select(r => (JsonNode)r)]),
            ["fuelRule"] = car.FuelRule,
            ["kmIncluded"] = car.KmIncludedZh,
            ["places"] = new JsonArray([.. places.Select(p => (JsonNode)p)])
        };
        var strings = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } };
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["rules"] = strings.DeepClone(),
                ["fuelRule"] = new JsonObject { ["type"] = "string" },
                ["kmIncluded"] = new JsonObject { ["type"] = "string" },
                ["places"] = strings.DeepClone()
            },
            ["required"] = new JsonArray("rules", "fuelRule", "kmIncluded", "places")
        };
        var reply = await model.RunAsync(System, [new VisionPart.Text(input.ToJsonString())], "submit_translation", "Submit the English translation.", schema, cancellationToken);
        var output = reply.Input;

        if (RulesMissing(car))
        {
            var rules = Strings(output, "rules");
            if (rules.Count == car.Rules.Count)
            {
                car.RulesEn = rules;
            }
        }

        if (Missing(car.FuelRule, car.FuelRuleEn))
        {
            car.FuelRuleEn = Text(output, "fuelRule") ?? car.FuelRuleEn;
        }

        if (Missing(car.KmIncludedZh, car.KmIncludedEn))
        {
            car.KmIncludedEn = Text(output, "kmIncluded") ?? car.KmIncludedEn;
        }

        var translated = Strings(output, "places");
        if (translated.Count == places.Count)
        {
            var names = places.Zip(translated).ToDictionary(p => p.First, p => p.Second);
            PlaceDto Fill(PlaceDto p) => Missing(p.Zh, p.En) && names.TryGetValue(p.Zh, out var en) && en.Length > 0 ? p with { En = en } : p;
            car.Pickups = car.Pickups.Select(Fill).ToList();
            car.Returns = car.Returns.Select(Fill).ToList();
        }

        return car;
    }

    private static string? Text(JsonElement output, string key) =>
        output.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String && value.GetString()!.Trim().Length > 0
            ? value.GetString()!.Trim()
            : null;

    private static List<string> Strings(JsonElement output, string key) =>
        output.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(v => v.GetString()?.Trim() ?? "").ToList()
            : [];
}
