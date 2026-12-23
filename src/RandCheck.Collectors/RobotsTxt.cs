using System.Text;
using System.Text.RegularExpressions;

namespace RandCheck.Collectors;

/// <summary>
/// A minimal robots.txt reader following Google's rules: the most specific matching
/// user-agent group applies, the longest matching path rule wins, Allow wins a tie,
/// and "*" and "$" work as wildcards.
/// </summary>
public sealed class RobotsTxt
{
    private readonly List<(string Pattern, bool Allow, Regex Regex)> _rules;

    private RobotsTxt(List<(string Pattern, bool Allow, Regex Regex)> rules, TimeSpan? crawlDelay, (TimeOnly From, TimeOnly To)? visitTime = null)
    {
        _rules = rules;
        CrawlDelay = crawlDelay;
        VisitTime = visitTime;
    }

    /// <summary>A robots.txt that allows everything, used when a site has none.</summary>
    public static RobotsTxt AllowAll { get; } = new([], null);

    /// <summary>The Crawl-delay the site asks of this user agent, if any.</summary>
    public TimeSpan? CrawlDelay { get; }

    /// <summary>
    /// The UTC hours the site allows bots, from the non-standard "Visit-time: 0400-0845" line, if any.
    /// Pick n Pay uses it. Outside these hours nothing may be fetched.
    /// </summary>
    public (TimeOnly From, TimeOnly To)? VisitTime { get; }

    /// <summary>Whether the time (converted to UTC) falls inside <see cref="VisitTime"/>; always true without one.</summary>
    public bool IsVisitTime(DateTimeOffset now)
    {
        if (VisitTime is not { } window)
        {
            return true;
        }

        var time = TimeOnly.FromTimeSpan(now.UtcDateTime.TimeOfDay);
        return window.From <= window.To
            ? time >= window.From && time < window.To
            : time >= window.From || time < window.To; // a window that runs past midnight
    }

    /// <summary>Parses robots.txt text for the given user agent product token, for example "RandCheckBot".</summary>
    public static RobotsTxt Parse(string text, string userAgentToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(userAgentToken);

        var groups = new List<Group>();
        Group? current = null;
        var lastWasAgent = false;

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Split('#')[0].Trim();
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            var key = line[..colon].Trim().ToUpperInvariant();
            var value = line[(colon + 1)..].Trim();

            if (key == "USER-AGENT")
            {
                if (current is null || !lastWasAgent)
                {
                    current = new Group();
                    groups.Add(current);
                }

                current.Agents.Add(value.ToUpperInvariant());
                lastWasAgent = true;
                continue;
            }

            lastWasAgent = false;
            if (current is null)
            {
                continue;
            }

            if (key is "ALLOW" or "DISALLOW" && value.Length > 0)
            {
                current.Rules.Add((value, key == "ALLOW"));
            }
            else if (key == "VISIT-TIME" && ParseVisitTime(value) is { } window)
            {
                current.VisitTime = window;
            }
            else if (key == "CRAWL-DELAY"
                && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
            {
                current.Delay = seconds;
            }
        }

        var token = userAgentToken.ToUpperInvariant();
        var matching = groups.Where(g => g.Agents.Any(a => a != "*" && token.Contains(a, StringComparison.Ordinal))).ToList();
        if (matching.Count == 0)
        {
            matching = groups.Where(g => g.Agents.Contains("*")).ToList();
        }

        var rules = matching
            .SelectMany(g => g.Rules)
            .Select(r => (r.Pattern, r.Allow, ToRegex(r.Pattern)))
            .ToList();
        var delay = matching.Select(g => g.Delay).FirstOrDefault(d => d.HasValue);
        var visitTime = matching.Select(g => g.VisitTime).FirstOrDefault(v => v.HasValue);

        return new RobotsTxt(rules, delay is { } d ? TimeSpan.FromSeconds(d) : null, visitTime);
    }

    // "0400-0845" or "04:00-08:45", in UTC.
    private static (TimeOnly, TimeOnly)? ParseVisitTime(string value)
    {
        var parts = value.Replace(":", string.Empty, StringComparison.Ordinal).Split('-', StringSplitOptions.TrimEntries);
        return parts.Length == 2
            && TimeOnly.TryParseExact(parts[0], "HHmm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var from)
            && TimeOnly.TryParseExact(parts[1], "HHmm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var to)
                ? (from, to)
                : null;
    }

    /// <summary>Whether the path and query of the URL may be fetched.</summary>
    public bool IsAllowed(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        var path = url.IsAbsoluteUri ? url.PathAndQuery : url.OriginalString;

        var best = _rules
            .Where(r => r.Regex.IsMatch(path))
            .OrderByDescending(r => r.Pattern.Length)
            .ThenByDescending(r => r.Allow)
            .FirstOrDefault();

        return best.Pattern is null || best.Allow;
    }

    private static Regex ToRegex(string pattern)
    {
        var builder = new StringBuilder("^");
        var anchored = pattern.EndsWith('$');
        var body = anchored ? pattern[..^1] : pattern;
        foreach (var part in body.Split('*'))
        {
            builder.Append(Regex.Escape(part)).Append(".*");
        }

        builder.Length -= 2; // drop the trailing ".*" added after the last part
        if (anchored)
        {
            builder.Append('$');
        }

        return new Regex(builder.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    }

    private sealed class Group
    {
        public List<string> Agents { get; } = [];

        public List<(string Pattern, bool Allow)> Rules { get; } = [];

        public double? Delay { get; set; }

        public (TimeOnly From, TimeOnly To)? VisitTime { get; set; }
    }
}
