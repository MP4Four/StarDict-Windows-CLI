public static class FuzzyMatcher
{
    // Banded Levenshtein: callers only need small distances, so work is O(k * min(n,m))
    // and memory is O(m), rather than allocating an (n+1)*(m+1) matrix.
    public static int GetDistance(string s, string t, int maximumDistance = int.MaxValue)
    {
        if (s is null || t is null) throw new ArgumentNullException(s is null ? nameof(s) : nameof(t));
        if (maximumDistance < 0) return maximumDistance == int.MaxValue ? int.MaxValue : maximumDistance + 1;
        if (s.Length > t.Length) (s, t) = (t, s);
        int n = s.Length, m = t.Length;
        if (m - n > maximumDistance) return maximumDistance == int.MaxValue ? m - n : maximumDistance + 1;
        if (n == 0) return m;

        int cap = maximumDistance == int.MaxValue ? int.MaxValue / 2 : maximumDistance + 1;
        var previous = new int[m + 1];
        var current = new int[m + 1];
        for (int j = 0; j <= m; j++) previous[j] = j <= maximumDistance ? j : cap;

        for (int i = 1; i <= n; i++)
        {
            Array.Fill(current, cap);
            current[0] = i <= maximumDistance ? i : cap;
            int start = maximumDistance == int.MaxValue ? 1 : Math.Max(1, i - maximumDistance);
            int end = maximumDistance == int.MaxValue ? m : Math.Min(m, i + maximumDistance);
            int rowMin = cap;
            for (int j = start; j <= end; j++)
            {
                int cost = char.ToUpperInvariant(s[i - 1]) == char.ToUpperInvariant(t[j - 1]) ? 0 : 1;
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                rowMin = Math.Min(rowMin, current[j]);
            }
            if (maximumDistance != int.MaxValue && rowMin > maximumDistance) return cap;
            (previous, current) = (current, previous);
        }
        return previous[m];
    }
}
