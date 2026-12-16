namespace FullScreenOutlookReminders.Core;

public static class SubjectExclusionPolicy
{
    public static string[] Normalize(IEnumerable<string>? keywords)
    {
        var values = keywords ?? ["OOO", "OOF"];
        return values
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static string[] Parse(string? value) =>
        Normalize(value?.Split(','));

    public static bool IsExcluded(
        string subject,
        IReadOnlyCollection<string>? keywords)
    {
        if (string.IsNullOrEmpty(subject)) return false;
        foreach (var keyword in Normalize(keywords))
        {
            for (var start = 0;
                 start <= subject.Length - keyword.Length;
                 start++)
            {
                var index = subject.IndexOf(
                    keyword,
                    start,
                    StringComparison.OrdinalIgnoreCase);
                if (index < 0) break;
                var end = index + keyword.Length;
                if ((index == 0 || !IsWordCharacter(subject[index - 1])) &&
                    (end == subject.Length || !IsWordCharacter(subject[end])))
                {
                    return true;
                }
                start = index;
            }
        }
        return false;
    }

    private static bool IsWordCharacter(char value) =>
        char.IsLetterOrDigit(value) || value == '_';
}
