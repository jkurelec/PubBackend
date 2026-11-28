namespace PubBackend.Common;

// For ILIKE searches: what the user typed is matched literally, % and _ are not wildcards.
// Use with the escape character "\\".
public static class LikePattern
{
    public const string EscapeCharacter = "\\";

    public static string Contains(string word) =>
        $"%{word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";

    public static string[] Words(string? search) =>
        (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
