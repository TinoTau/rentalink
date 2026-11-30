using System.Text.Json;
using System.Text.Json.Nodes;
using Rentalink.Api.Models;

namespace Rentalink.Api.Services.Recognition;

/// <summary>
/// 租户驾照识别：租户传的 1–4 个文件（照片或 PDF；正反面可以在一张里；非英文驾照可以带 NZTA 认可的翻译）一次交给模型，
/// 读出姓名、号码、日期、类别、签发地，是不是英文，附没附翻译。
/// 只读证件上印的内容，不判断真伪（取车时车主当面核对原件）。
/// </summary>
public sealed class LicenceReader(IVisionModel model)
{
    /// <summary>问题代码（文字见 RequestRules.LicenceProblem）。</summary>
    public static readonly string[] ProblemCodes = ["not_licence", "front_missing", "back_missing", "blurry", "glare", "cropped"];

    private const string System = """
        You read photos of a driver licence (any country) that a person sent with a car rental request.
        Report only what is printed on the card. Do not judge whether the card is genuine.
        Dates: give each as YYYY-MM-DD, interpreting the day/month order the way the issuing country writes dates
        (for example DD/MM/YYYY in New Zealand, Australia and the UK, MM/DD/YYYY in the United States, YYYY-MM-DD in China),
        and also copy every date exactly as printed into datesAsWritten, labelled, e.g. "DOB 05/03/1990; Expiry 05/03/2030".
        Names: fullName in Latin letters as printed (surname and given names in the printed order); also split it into surname (family name)
        and givenNames, in Latin letters. If the card shows the name in another script (e.g. Chinese characters), put that in nativeName.
        Use null for anything you cannot read; never invent a value.
        """;

    private const string Request = """
        The files are what the person uploaded as their driver licence: photos (front and back may be separate photos or both in one photo)
        and/or a PDF. A non-English licence may come with an English translation, e.g. an NZ Transport Agency (Waka Kotahi) approved
        "Translation verification form", or an International Driving Permit. Read the licence itself, and use the translation to understand it.
        If the files are some other card (e.g. a national ID card or passport), set isLicence to false and add not_licence.
        Report:
        - isLicence: are these photos of a driver licence?
        - fullName, surname, givenNames, nativeName, number (licence number), cardVersion (New Zealand licences have a separate card version number; null otherwise)
        - country (issuing country, in English), state (state or province if shown)
        - dob, issued (issue date of this card), firstIssued (date first licensed, if the card shows one, e.g. Chinese licences),
          expiry (valid until; null if the card does not expire)
        - datesAsWritten
        - classes (licence classes / vehicle categories, e.g. "1", "C1", "B"), conditions (restrictions or conditions printed, e.g. learner,
          restricted, corrective lenses; null if none)
        - english: is the licence itself printed in English (fully readable by an English speaker without translation)?
        - translationIncluded: is an English translation (NZTA-approved translation form or International Driving Permit) included?
          translationRef: its reference / approval number if shown (e.g. "ANT19052608"), else null.
        - bothSides: do the files show both the front and the back (or all pages) of the licence?
        - problems: list of codes for what is wrong with the photos, from: not_licence, front_missing, back_missing, blurry, glare, cropped.
          Empty if both photos are clear.
        """;

    public bool Enabled => model.Enabled;

    public async Task<LicenceReading> ReadAsync(IReadOnlyList<VisionPart> files, CancellationToken cancellationToken)
    {
        JsonObject Str(string? description = null) => description is null
            ? new() { ["type"] = new JsonArray("string", "null") }
            : new() { ["type"] = new JsonArray("string", "null"), ["description"] = description };
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["isLicence"] = new JsonObject { ["type"] = "boolean" },
                ["fullName"] = Str(),
                ["surname"] = Str("family name, Latin letters"),
                ["givenNames"] = Str("given names, Latin letters"),
                ["nativeName"] = Str("name in non-Latin script if printed; otherwise null"),
                ["number"] = Str(),
                ["cardVersion"] = Str(),
                ["country"] = Str(),
                ["state"] = Str(),
                ["dob"] = Str("YYYY-MM-DD"),
                ["issued"] = Str("YYYY-MM-DD"),
                ["firstIssued"] = Str("YYYY-MM-DD"),
                ["expiry"] = Str("YYYY-MM-DD"),
                ["datesAsWritten"] = Str(),
                ["classes"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
                ["conditions"] = Str(),
                ["english"] = new JsonObject { ["type"] = "boolean" },
                ["bothSides"] = new JsonObject { ["type"] = "boolean" },
                ["translationIncluded"] = new JsonObject { ["type"] = "boolean" },
                ["translationRef"] = Str(),
                ["problems"] = new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. ProblemCodes.Select(c => JsonValue.Create(c))]) }
                }
            },
            ["required"] = new JsonArray("isLicence", "fullName", "number", "country", "dob", "expiry", "classes", "english", "translationIncluded", "bothSides", "problems")
        };
        var reply = await model.RunAsync(
            System,
            [new VisionPart.Text(Request), .. files],
            "submit_licence",
            "Submit what is printed on this driver licence.",
            schema,
            cancellationToken);
        return Parse(reply.Input);
    }

    public static LicenceReading Parse(JsonElement input)
    {
        string? S(string name)
        {
            if (!input.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var text = v.GetString()!.Trim();
            return text.Length == 0 ? null : text;
        }

        string? Date(string name) => S(name) is { } d && DateOnly.TryParseExact(d, "yyyy-MM-dd", out var parsed) ? parsed.ToString("yyyy-MM-dd") : null;
        bool B(string name) => input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        List<string> List(string name) => input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).Distinct().ToList()
            : [];

        return new LicenceReading(
            B("isLicence"), S("fullName"), S("nativeName"), S("number"), S("cardVersion"), S("country"), S("state"),
            Date("dob"), Date("issued"), Date("firstIssued"), Date("expiry"), S("datesAsWritten"),
            List("classes"), S("conditions"), B("english"), B("bothSides"),
            List("problems").Where(ProblemCodes.Contains).ToList(), S("surname"), S("givenNames"),
            B("translationIncluded"), S("translationRef"));
    }
}
