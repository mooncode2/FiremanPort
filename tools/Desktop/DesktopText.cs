internal static class DesktopText
{
    public static bool English;
    public static string L(string russian, string english) => English ? english : russian;
}
