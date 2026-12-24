namespace FileSystemNeo.Entries;

/// <summary>Matches names against patterns with <c>*</c> and <c>?</c>.</summary>
internal static class NamePattern
{
    public static bool IsMatch(ReadOnlySpan<char> name, ReadOnlySpan<char> pattern, bool ignoreCase)
    {
        if (pattern is "" or "*" or "*.*")
        {
            return true;
        }

        // When something does not match, it is enough to go back to the last asterisk and let it take one more character.
        var (n, p, asterisk, resume) = (0, 0, -1, 0);
        while (n < name.Length)
        {
            if (p < pattern.Length && pattern[p] == '*')
            {
                asterisk = p++;
                resume = n;
            }
            else if (p < pattern.Length && (pattern[p] == '?' || AreEqual(name[n], pattern[p], ignoreCase)))
            {
                n++;
                p++;
            }
            else if (asterisk >= 0)
            {
                p = asterisk + 1;
                n = ++resume;
            }
            else
            {
                return false;
            }
        }

        return pattern[p..].Trim('*').IsEmpty;
    }

    private static bool AreEqual(char left, char right, bool ignoreCase) =>
        left == right || (ignoreCase && char.ToUpperInvariant(left) == char.ToUpperInvariant(right));
}
