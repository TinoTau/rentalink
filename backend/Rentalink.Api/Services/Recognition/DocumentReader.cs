using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

using Rentalink.Api.Services;

namespace Rentalink.Api.Services.Recognition;

/// <summary>Problem：给车主看的说明（没读出、读得不确定的项，或拍的不是这份资料）；都读清楚了为 null。</summary>
public sealed record DocumentReading(Dictionary<string, string?> Fields, LocalText? Problem);

/// <summary>
/// 登记资料识别：一张照片或一份 PDF → 这种资料的字段。
/// 有文字层的 PDF 只交文字（便宜、数字不会认错），每页前标「第 n 页」，好让模型报页码；扫描件 PDF 原样交给模型。
/// </summary>
public sealed class DocumentReader(IVisionModel model)
{
    public const int MaxPdfPages = 30;
    public const int MaxPdfChars = 40000;
    public const int MinPdfChars = 200;

    private const string System = """
        You read New Zealand vehicle and licence documents for a private car owner who is registering a rental car.
        Fill the tool with what is printed or handwritten. If a value is partly unclear but you have a most likely reading, fill it in
        and list its field name in "unsure". Use null only when you have no reasonable reading; never invent a value.
        Dates are YYYY-MM-DD. Fill "problem" (one short sentence, in the language requested) only if the image is not the requested
        document or is too blurry or glary to read at all; otherwise null.
        """;

    public bool Enabled => model.Enabled;

    public async Task<DocumentReading> ReadAsync(DocumentKind kind, string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        var parts = new List<VisionPart> { new VisionPart.Text($"Document: {kind.Prompt} Write \"problem\" in {(Text.English ? "English" : "Simplified Chinese")}.") };
        if (Path.GetExtension(fileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var text = PdfText(bytes);
            parts.Add(text.Length >= MinPdfChars ? new VisionPart.Text(text) : new VisionPart.Pdf(bytes));
        }
        else
        {
            parts.Add(new VisionPart.Jpeg(PhotoImage.ToJpeg(bytes, PhotoImage.ModelEdge) ?? throw new InvalidOperationException("Photo should already be a readable JPEG.")));
        }

        var properties = new JsonObject
        {
            ["problem"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["description"] = "only if this is not the requested document or it is unreadable; otherwise null" },
            ["unsure"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "names of fields filled with a best guess that should be checked" }
        };
        foreach (var field in kind.Fields)
        {
            properties[field.Key] = new JsonObject
            {
                ["type"] = new JsonArray(field.Type == FieldType.Bool ? "boolean" : "string", "null"),
                ["description"] = field.Type == FieldType.Lines ? field.Hint + " (one item per line)" : field.Hint
            };
        }

        foreach (var clue in kind.Clues ?? [])
        {
            properties[clue.Key] = new JsonObject { ["type"] = new JsonArray(clue.Type == FieldType.Int ? "integer" : "string", "null"), ["description"] = clue.Hint };
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. properties.Select(p => (JsonNode)p.Key)])
        };
        var reply = await model.RunAsync(System, parts, "submit_document", "Submit the fields read from the document.", schema, cancellationToken);

        var fields = new Dictionary<string, string?>();
        foreach (var field in kind.Fields)
        {
            fields[field.Key] = reply.Input.TryGetProperty(field.Key, out var value) ? AsText(value) : null;
        }

        var unsure = reply.Input.TryGetProperty("unsure", out var u) && u.ValueKind == JsonValueKind.Array
            ? u.EnumerateArray().Select(x => x.GetString()).Where(k => k is not null && fields.GetValueOrDefault(k) is not null).ToHashSet()
            : [];
        var clues = (kind.Clues ?? []).ToDictionary(
            c => c.Key,
            c => reply.Input.TryGetProperty(c.Key, out var v) ? AsText(v) : null);
        Derive(kind, clues, fields, unsure!);
        var problem = reply.Input.TryGetProperty("problem", out var p) ? AsText(p) : null;
        return new DocumentReading(fields, Text.Both(() => Explain(kind, fields, unsure!, problem)));
    }

    /// <summary>
    /// 由线索推出字段。COF / WOF：打孔遮住了月份和年份，按孔两边印的数字推（前一个 + 1，或后一个 − 1），取那个月最后一天。
    /// 两边推出来不一样、或和标签上写的日期不一样时，以打孔为准并标为「请核对」。
    /// （2026-11-30 实测两张真实 COF 各 5 次：直接问到期日，年份常读成孔左边的 26；读孔两边，年份 10/10，月份 9/10。）
    /// </summary>
    public static void Derive(DocumentKind kind, IReadOnlyDictionary<string, string?> clues, Dictionary<string, string?> fields, HashSet<string> unsure)
    {
        if (kind.Key == "service")
        {
            DeriveServiceDate(clues.GetValueOrDefault("dateAsWritten"), fields, unsure);
            return;
        }

        if (kind.Key != "wof")
        {
            return;
        }

        int? Int(string key) => int.TryParse(clues.GetValueOrDefault(key), out var n) ? n : null;

        static (int? Value, bool Agree) Between(int? before, int? after) => (before, after) switch
        {
            (int b, int a) => (b + 1, a - b == 2),
            (int b, null) => (b + 1, true),
            (null, int a) => (a - 1, true),
            _ => (null, true)
        };

        var (month, monthAgree) = Between(Int("monthBeforeHole"), Int("monthAfterHole"));
        var (year, yearAgree) = Between(Int("yearBeforeHole"), Int("yearAfterHole"));
        if (month is not (>= 1 and <= 12) || year is not (>= 0 and <= 99))
        {
            return; // 没读出打孔：保留标签上写的日期（如果有）
        }

        var punched = new DateOnly(2000 + year.Value, month.Value, 1).AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd");
        if (!monthAgree || !yearAgree || (fields.GetValueOrDefault("wofExpiry") is string written && written != punched))
        {
            unsure.Add("wofExpiry");
        }
        else
        {
            unsure.Remove("wofExpiry");
        }

        fields["wofExpiry"] = punched;
    }

    /// <summary>
    /// 保养贴纸上手写的日期：新西兰是日在前（10-07-27 = 2027 年 7 月 10 日）。
    /// AI 照抄原文很稳，但自己换算时常按美式月在前（实测 6/6 照抄成 10-07-27，换算成 2027-10-07），所以由程序换算。
    /// 手写的都标为「请核对」（实测同一张贴纸中间一位被读成 07 或 06）；有看不清的字（?）或换算不出来时不动 AI 填的值。
    /// </summary>
    public static void DeriveServiceDate(string? written, Dictionary<string, string?> fields, HashSet<string> unsure)
    {
        var parts = written?.Split(['-', '.', '/', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (parts is [var d, var m, var y] && int.TryParse(d, out var day) && int.TryParse(m, out var month) && int.TryParse(y, out var year))
        {
            year = year < 100 ? 2000 + year : year;
            if (month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month))
            {
                fields["nextServiceDate"] = new DateOnly(year, month, day).ToString("yyyy-MM-dd");
                unsure.Add("nextServiceDate");
                return;
            }
        }

        if (fields.GetValueOrDefault("nextServiceDate") is not null)
        {
            unsure.Add("nextServiceDate");
        }
    }

    /// <summary>
    /// 给车主的说明：哪几项看不太清（已按最可能的读数填上，请核对），哪几项必填却没读出来（请重拍或手动填写）。
    /// 常见的是手写的保养里程、反光的标签；车主确认前都能改。
    /// </summary>
    public static string? Explain(DocumentKind kind, IReadOnlyDictionary<string, string?> fields, IReadOnlySet<string> unsure, string? problem)
    {
        var label = (DocumentField f) => f.Label.ToString();
        var guessed = kind.Fields.Where(f => unsure.Contains(f.Key)).Select(label).ToList();
        var missing = kind.Fields.Where(f => f.Needed && fields.GetValueOrDefault(f.Key) is null).Select(label).ToList();
        var lines = new List<string>();
        // AI 有时在读得出来时也写一句「有反光、部分不清」：必填项都读出来了就不显示，免得车主以为要重拍
        if (problem is not null && (missing.Count > 0 || kind.Fields.All(f => fields.GetValueOrDefault(f.Key) is null)))
        {
            lines.Add(problem);
        }

        if (guessed.Count > 0)
        {
            lines.Add(Text.L($"看不太清，已按最可能的读数填上，请对照实物核对：{string.Join("、", guessed)}。",
                $"Hard to read, so the most likely reading has been filled in. Please check against the real thing: {string.Join(", ", guessed)}."));
        }

        if (missing.Count > 0)
        {
            lines.Add(Text.L($"没读出来：{string.Join("、", missing)}。请正对、避开反光重新拍一张上传，或直接在下面手动填写。",
                $"Couldn't read: {string.Join(", ", missing)}. Retake the photo straight on without glare, or type it in below."));
        }

        return lines.Count == 0 ? null : string.Join(" ", lines);
    }

    private static string? AsText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString()!.Trim(),
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null
    };

    /// <summary>PDF 文字层；读不出来（扫描件、加密）时返回空串，改为把 PDF 原样交给模型。</summary>
    public static string PdfText(byte[] bytes)
    {
        try
        {
            using var document = PdfDocument.Open(bytes);
            var text = new StringBuilder();
            foreach (var page in document.GetPages().Take(MaxPdfPages))
            {
                var pageText = ContentOrderTextExtractor.GetText(page);
                if (!string.IsNullOrWhiteSpace(pageText))
                {
                    text.AppendLine($"--- 第 {page.Number} 页 ---");
                    text.AppendLine(pageText.Trim());
                }

                if (text.Length >= MaxPdfChars)
                {
                    break;
                }
            }

            var result = text.ToString().Trim();
            return result.Length > MaxPdfChars ? result[..MaxPdfChars] : result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return string.Empty;
        }
    }
}
