using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VrcRecentOcrChecker;

internal static class NameMatching
{
    public static string NormalizeName(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var s = text.Normalize(NormalizationForm.FormKC);
        s = Regex.Replace(s, @"[\u200B-\u200D\uFEFF]", string.Empty);
        s = s.Trim().ToLowerInvariant();
        s = Regex.Replace(s, @"[\s\p{P}\p{S}_]+", string.Empty);
        return s;
    }

    public static string NormalizeNameLoose(string? text)
    {
        var s = NormalizeName(text);
        if (s.Length == 0)
        {
            return string.Empty;
        }
        return Regex.Replace(s, "[ーｰ‐‑‒–—―－-]", string.Empty);
    }

    public static MatchScore GetNameMatchScore(string candidate, string known)
    {
        var a = NormalizeName(candidate);
        var b = NormalizeName(known);
        if (a.Length < 2 || b.Length < 2)
        {
            return new MatchScore(false, 0.0, "too_short");
        }

        if (a == b)
        {
            return new MatchScore(true, 1.0, "exact");
        }
        if ((a.Length >= 4 && b.Contains(a, StringComparison.Ordinal)) ||
            (b.Length >= 4 && a.Contains(b, StringComparison.Ordinal)))
        {
            return new MatchScore(true, 0.93, "contains");
        }
        if (SharedLatinDigitFragment(a, b))
        {
            return new MatchScore(true, 0.88, "shared_latin_digit_fragment");
        }

        var normalizedScore = NormalizedSimilarity(a, b);
        if (Math.Max(a.Length, b.Length) >= 5 && normalizedScore >= 0.78)
        {
            return new MatchScore(true, normalizedScore, "normalized_distance");
        }

        var looseA = NormalizeNameLoose(candidate);
        var looseB = NormalizeNameLoose(known);
        if (looseA.Length >= 2 && looseB.Length >= 2)
        {
            if (looseA == looseB)
            {
                return new MatchScore(true, 0.96, "loose_exact");
            }
            if ((looseA.Length >= 4 && looseB.Contains(looseA, StringComparison.Ordinal)) ||
                (looseB.Length >= 4 && looseA.Contains(looseB, StringComparison.Ordinal)))
            {
                return new MatchScore(true, 0.90, "loose_contains");
            }

            var looseScore = NormalizedSimilarity(looseA, looseB);
            if (Math.Max(looseA.Length, looseB.Length) >= 4 && looseScore >= 0.72)
            {
                return new MatchScore(true, looseScore, "loose_distance");
            }

            if (looseScore > normalizedScore)
            {
                return new MatchScore(false, looseScore, "loose_below_threshold");
            }
        }

        return new MatchScore(false, normalizedScore, "below_threshold");
    }

    public static BestUserMatch GetBestKnownUserMatch(string candidate, IEnumerable<KnownUser> knownUsers)
    {
        KnownUser? bestUser = null;
        MatchScore? bestScore = null;
        var secondScoreValue = 0.0;

        foreach (var user in knownUsers)
        {
            var score = GetNameMatchScore(candidate, user.DisplayName);
            if (bestScore == null || score.Score > bestScore.Score)
            {
                if (bestScore != null)
                {
                    secondScoreValue = bestScore.Score;
                }
                bestScore = score;
                bestUser = user;
            }
            else if (score.Score > secondScoreValue)
            {
                secondScoreValue = score.Score;
            }
        }

        var isMatch = false;
        if (bestScore != null)
        {
            isMatch = bestScore.IsMatch;
            if (bestScore.Score < 0.88 && bestScore.Score - secondScoreValue < 0.08)
            {
                isMatch = false;
            }
        }

        return new BestUserMatch(
            isMatch,
            bestUser,
            bestScore?.Score ?? 0.0,
            bestScore?.Reason ?? "no_known_users",
            secondScoreValue);
    }

    public static BestUserMatch GetBestStatusSafeLooseUserMatch(string candidate, IEnumerable<KnownUser> knownUsers, ISet<string> alreadyMatchedUserIds)
    {
        KnownUser? bestUser = null;
        MatchScore? bestScore = null;
        var secondScoreValue = 0.0;

        foreach (var user in knownUsers)
        {
            if (!string.IsNullOrWhiteSpace(user.UserId) && alreadyMatchedUserIds.Contains(user.UserId))
            {
                continue;
            }

            var score = GetStatusSafeLooseNameMatchScore(candidate, user.DisplayName);
            if (bestScore == null || score.Score > bestScore.Score)
            {
                if (bestScore != null)
                {
                    secondScoreValue = bestScore.Score;
                }
                bestScore = score;
                bestUser = user;
            }
            else if (score.Score > secondScoreValue)
            {
                secondScoreValue = score.Score;
            }
        }

        var isMatch = false;
        if (bestScore != null)
        {
            isMatch = bestScore.IsMatch;
            if (bestScore.Score < 0.88 && bestScore.Score - secondScoreValue < 0.08)
            {
                isMatch = false;
            }
        }

        return new BestUserMatch(
            isMatch,
            bestUser,
            bestScore?.Score ?? 0.0,
            bestScore?.Reason ?? "no_known_users",
            secondScoreValue);
    }

    public static MatchScore GetStatusSafeLooseNameMatchScore(string candidate, string known)
    {
        var candidateNorm = NormalizeNameLoose(candidate);
        var knownNorm = NormalizeNameLoose(known);

        if (candidateNorm.Length < 4 || knownNorm.Length < 4)
        {
            return new MatchScore(false, 0.0, "too_short_for_optional_loose");
        }
        if (candidateNorm.Length < knownNorm.Length)
        {
            return new MatchScore(false, 0.0, "candidate_shorter_than_known");
        }

        var extraLength = candidateNorm.Length - knownNorm.Length;
        var maxExtraLength = Math.Max(8, (int)Math.Ceiling(knownNorm.Length * 1.2));
        if (extraLength > maxExtraLength)
        {
            return new MatchScore(false, 0.0, "too_much_extra_text");
        }

        if (candidateNorm.StartsWith(knownNorm, StringComparison.Ordinal))
        {
            var score = 0.86 - (Math.Min(extraLength, 12) * 0.01);
            return new MatchScore(true, score, "optional_loose_prefix");
        }

        var prefixLength = Math.Min(knownNorm.Length, candidateNorm.Length);
        var prefix = candidateNorm[..prefixLength];
        var prefixScore = NormalizedSimilarity(prefix, knownNorm);
        if (prefixScore >= 0.78 && extraLength <= Math.Max(6, knownNorm.Length))
        {
            var score = Math.Min(0.84, prefixScore - 0.02);
            return new MatchScore(true, score, "optional_loose_prefix_distance");
        }

        if (knownNorm.Length >= 6 && candidateNorm.Contains(knownNorm, StringComparison.Ordinal) && extraLength <= 8)
        {
            return new MatchScore(true, 0.78, "optional_loose_contains_short_extra");
        }

        return new MatchScore(false, prefixScore, "optional_loose_below_threshold");
    }

    public static double NormalizedSimilarity(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return 0.0;
        }

        var max = Math.Max(a.Length, b.Length);
        return 1.0 - (LevenshteinDistance(a, b) / (double)max);
    }

    private static int LevenshteinDistance(string a, string b)
    {
        if (a == b) return 0;
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    private static bool SharedLatinDigitFragment(string a, string b)
    {
        foreach (var fragment in LatinDigitFragments(a))
        {
            if (fragment.Length >= 5 && b.Contains(fragment, StringComparison.Ordinal))
            {
                return true;
            }
        }
        foreach (var fragment in LatinDigitFragments(b))
        {
            if (fragment.Length >= 5 && a.Contains(fragment, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static IEnumerable<string> LatinDigitFragments(string text)
    {
        return Regex.Matches(text, "[a-z0-9]+")
            .Select(m => m.Value)
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.Ordinal);
    }
}

internal static class BipartiteMatcher
{
    public static IReadOnlyList<Assignment> GetMaxWeightAssignments(double[][] weights)
    {
        var rowCount = weights.Length;
        if (rowCount <= 0) return [];
        var colCount = weights.Max(r => r.Length);
        if (colCount <= 0) return [];

        var n = Math.Max(rowCount, colCount);
        var maxWeight = Math.Max(1.0, weights.SelectMany(r => r).DefaultIfEmpty(0).Max());
        var cost = new double[n + 1][];
        for (var i = 0; i <= n; i++)
        {
            cost[i] = new double[n + 1];
        }

        for (var i = 1; i <= n; i++)
        {
            for (var j = 1; j <= n; j++)
            {
                var weight = 0.0;
                if (i - 1 < rowCount && j - 1 < weights[i - 1].Length)
                {
                    weight = weights[i - 1][j - 1];
                }
                cost[i][j] = maxWeight - weight;
            }
        }

        var u = new double[n + 1];
        var v = new double[n + 1];
        var p = new int[n + 1];
        var way = new int[n + 1];

        for (var i = 1; i <= n; i++)
        {
            p[0] = i;
            var j0 = 0;
            var minv = new double[n + 1];
            var used = new bool[n + 1];
            for (var j = 1; j <= n; j++)
            {
                minv[j] = double.PositiveInfinity;
                way[j] = 0;
            }

            do
            {
                used[j0] = true;
                var i0 = p[j0];
                var delta = double.PositiveInfinity;
                var j1 = 0;
                for (var j = 1; j <= n; j++)
                {
                    if (used[j]) continue;
                    var cur = cost[i0][j] - u[i0] - v[j];
                    if (cur < minv[j])
                    {
                        minv[j] = cur;
                        way[j] = j0;
                    }
                    if (minv[j] < delta)
                    {
                        delta = minv[j];
                        j1 = j;
                    }
                }
                for (var j = 0; j <= n; j++)
                {
                    if (used[j])
                    {
                        u[p[j]] += delta;
                        v[j] -= delta;
                    }
                    else
                    {
                        minv[j] -= delta;
                    }
                }
                j0 = j1;
            } while (p[j0] != 0);

            do
            {
                var j1 = way[j0];
                p[j0] = p[j1];
                j0 = j1;
            } while (j0 != 0);
        }

        var assignment = Enumerable.Repeat(-1, n).ToArray();
        for (var j = 1; j <= n; j++)
        {
            if (p[j] > 0)
            {
                assignment[p[j] - 1] = j - 1;
            }
        }

        var result = new List<Assignment>();
        for (var i = 0; i < rowCount; i++)
        {
            var j = assignment[i];
            if (j >= 0 && j < colCount)
            {
                var weight = j < weights[i].Length ? weights[i][j] : 0.0;
                if (weight > 0.0)
                {
                    result.Add(new Assignment(i, j, weight));
                }
            }
        }

        return result;
    }
}
