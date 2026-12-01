using System.Text.RegularExpressions;
using ZeissMeasurementTracking.Application.Options;

namespace ZeissMeasurementTracking.Application.UseCases.RoomMap;

/// <summary>
/// DMC → alkatrésztípus-kulcs (pl. cikkszám). A ciklusidőt alkatrésztípusra átlagoljuk, nem az egyedi
/// darabra, mert minden darabnak más a DMC-je. A szabály konfigurálható (EstimationOptions.PartKeyPattern).
/// </summary>
public sealed class PartKeyResolver
{
    private readonly Regex _pattern;

    public PartKeyResolver(EstimationOptions options)
    {
        _pattern = new Regex(options.PartKeyPattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (!_pattern.GetGroupNames().Contains("part"))
            throw new ArgumentException("A PartKeyPattern-ben kell egy (?<part>...) nevű csoport.", nameof(options));
    }

    /// <summary>A kulcs; ha a minta nem illeszkedik, maga a (megtisztított) DMC.</summary>
    public string Resolve(string dmcId)
    {
        var trimmed = dmcId.Trim();
        var match = _pattern.Match(trimmed);
        return match.Success && match.Groups["part"].Success && match.Groups["part"].Length > 0
            ? match.Groups["part"].Value
            : trimmed;
    }
}
