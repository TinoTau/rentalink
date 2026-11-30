using System.Globalization;

namespace Rentalink.Api.Services;

/// <summary>
/// 界面语言：中文（默认）或英文，由请求头 Accept-Language 决定（前端按语言开关发送）。
/// 给人看的文字都写成中英两份，在返回给前端时按当前请求的语言取一份。
/// 后台任务（车内全景处理）没有请求，存的是代码或两种语言，展示时再取。
/// </summary>
public static class Text
{
    public static readonly string[] Languages = ["zh", "en"];

    public static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";

    public static string L(string zh, string en) => English ? en : zh;

    private static readonly CultureInfo Zh = new("zh");
    private static readonly CultureInfo En = new("en");

    /// <summary>
    /// 把按当前语言生成文字的代码在中、英两种语言下各跑一遍，存成两份。
    /// 要存进数据库、以后按看的人的语言显示的说明（照片检查、资料识别）用它；返回 null 时结果也是 null。
    /// </summary>
    public static LocalText? Both(Func<string?> make)
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Zh;
            var zh = make();
            CultureInfo.CurrentUICulture = En;
            var en = make();
            return zh is null || en is null ? null : new LocalText(zh, en);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }
}

/// <summary>两种语言的一段文字。ToString() 按当前请求的语言取。</summary>
public sealed record LocalText(string Zh, string En)
{
    public override string ToString() => Text.L(Zh, En);
}

/// <summary>带两种语言说明的错误。Message 按当前请求的语言取；后台任务存 <see cref="Local"/>。</summary>
public class LocalizedException(string zh, string en) : Exception(zh)
{
    public LocalText Local { get; } = new(zh, en);

    public override string Message => Local.ToString();
}
