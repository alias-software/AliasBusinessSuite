using System.Collections.Frozen;

namespace Alias.Core.Domain;

/// <summary>
/// The 249 officially assigned ISO 3166-1 alpha-2 country codes (ADR-0008 convention). Hard-coded on purpose:
/// <c>RegionInfo</c> and ICU data depend on the platform and the globalization mode. The same list is in
/// <c>web/packages/api-client/src/countries.ts</c>; a parity test compares both. User-assigned (<c>XK</c>) and reserved
/// (<c>UK</c>, <c>EU</c>) codes are not assigned codes.
/// </summary>
public static class CountryCodes
{
    /// <summary>Country of an account when none is given (M1 §3, D-10).</summary>
    public const string Morocco = "MA";

    private const string Codes =
        "AD AE AF AG AI AL AM AO AQ AR AS AT AU AW AX AZ BA BB BD BE BF BG BH BI BJ BL BM BN BO BQ "
        + "BR BS BT BV BW BY BZ CA CC CD CF CG CH CI CK CL CM CN CO CR CU CV CW CX CY CZ DE DJ DK DM "
        + "DO DZ EC EE EG EH ER ES ET FI FJ FK FM FO FR GA GB GD GE GF GG GH GI GL GM GN GP GQ GR GS "
        + "GT GU GW GY HK HM HN HR HT HU ID IE IL IM IN IO IQ IR IS IT JE JM JO JP KE KG KH KI KM KN "
        + "KP KR KW KY KZ LA LB LC LI LK LR LS LT LU LV LY MA MC MD ME MF MG MH MK ML MM MN MO MP MQ "
        + "MR MS MT MU MV MW MX MY MZ NA NC NE NF NG NI NL NO NP NR NU NZ OM PA PE PF PG PH PK PL PM "
        + "PN PR PS PT PW PY QA RE RO RS RU RW SA SB SC SD SE SG SH SI SJ SK SL SM SN SO SR SS ST SV "
        + "SX SY SZ TC TD TF TG TH TJ TK TL TM TN TO TR TT TV TW TZ UA UG UM US UY UZ VA VC VE VG VI "
        + "VN VU WF WS YE YT ZA ZM ZW";

    private static readonly FrozenSet<string> All = Codes.Split(' ').ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Every assigned code, upper case, in no particular order.</summary>
    public static IReadOnlyCollection<string> Assigned => All;

    /// <summary>True for an assigned code in upper case (ordinal comparison, no trimming).</summary>
    public static bool IsAssigned(string? code) => code is not null && All.Contains(code);
}
