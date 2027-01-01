namespace DesktopSpark.App;

/// <summary>
/// UI language state: "zh" (default) or "en". <see cref="T"/> picks the string at call
/// time; windows/tray re-apply their labels on <see cref="Changed"/> (raised by
/// <see cref="Set"/> when the language combo in the app-settings dialog switches).
/// The persisted choice lives in FrameSettings.Language (config.json).
/// </summary>
internal static class Lang
{
    public static string Code { get; private set; } = "zh";

    public static bool IsEnglish => Code == "en";

    public static event Action? Changed;

    public static string T(string zh, string en) => Code == "en" ? en : zh;

    public static void Set(string code)
    {
        if (code != "zh" && code != "en")
        {
            code = "zh";
        }

        if (Code == code)
        {
            return;
        }

        Code = code;
        Changed?.Invoke();
    }
}