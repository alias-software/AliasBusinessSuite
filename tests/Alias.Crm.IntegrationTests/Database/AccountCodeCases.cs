namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// Account codes shared by the D-40 tests (codes are case-insensitive within a company, stored as typed after trimming and
/// NFC). Synthetic values; every non-ASCII character is an escape, so that its composition is visible.
/// </summary>
internal static class AccountCodeCases
{
    /// <summary>label, first code, second code: the same code for everyone.</summary>
    public static TheoryData<string, string, string> SameCode()
    {
        var data = new TheoryData<string, string, string>();
        data.Add("ASCII upper then lower", "CLI-1", "cli-1");
        data.Add("ASCII lower then upper", "cli-1", "CLI-1");
        data.Add("mixed case", "Cli-Ix", "cLI-iX");
        data.Add("e acute", "\u00C91", "\u00E91");
        data.Add("c cedilla", "\u00E71", "\u00C71");
        data.Add("oe ligature", "\u01521", "\u01531");
        data.Add("y diaeresis", "\u00FF1", "\u01781");
        data.Add("Cyrillic", "\u0416\u042F-1", "\u0436\u044F-1");
        data.Add("Greek", "\u0394\u03A9-1", "\u03B4\u03C9-1");
        data.Add("NFC then NFD", "\u00C91", "E\u03011");
        data.Add("NFD then NFC", "E\u03011", "\u00C91");
        data.Add("NFC upper then NFD lower", "\u00C91", "e\u03011");
        data.Add("Kelvin sign (NFC is K)", "\u212A1", "k1");
        return data;
    }

    /// <summary>label, first code, second code: two codes, both allowed.</summary>
    public static TheoryData<string, string, string> DifferentCodes()
    {
        var data = new TheoryData<string, string, string>();
        data.Add("longer", "CLI-1", "CLI-10");
        data.Add("inner space", "CLI-1", "CLI 1");
        data.Add("accent", "\u00C91", "E1");
        data.Add("other accent", "\u00E91", "\u00C81");
        data.Add("full-width letter (NFC, not NFKC)", "A1", "\uFF211");
        data.Add("Arabic-Indic digit", "A1", "A\u0661");
        return data;
    }

    /// <summary>
    /// label, first code, second code: Unicode case rules differ here (Turkish i, sharp s, final sigma, foldings that need a
    /// new normalisation). The tests pin only that every layer and every locale gives the same answer.
    /// </summary>
    public static IReadOnlyList<(string Label, string First, string Second)> Ambiguous { get; } = new[]
    {
        ("dotted capital I and i", "\u01301", "i1"),
        ("dotted capital I and I", "\u01301", "I1"),
        ("dotless i and I", "\u01312", "I2"),
        ("dotless i and i", "\u01312", "i2"),
        ("sharp s and capital sharp s", "\u00DF3", "\u1E9E3"),
        ("sharp s and SS", "\u00DF4", "SS4"),
        ("final sigma and sigma", "\u03C25", "\u03C35"),
        ("final sigma and capital sigma", "\u03C25", "\u03A35"),
        ("long s and S", "\u017F6", "S6"),
        ("dz titlecase and lower", "\u01C57", "\u01C67"),
        ("j caron and J with combining caron", "\u01F08", "J\u030C8"),
        ("Deseret (outside the BMP)", "\U000104009", "\U000104289")
    };

    public static TheoryData<string> AmbiguousLabels()
    {
        var data = new TheoryData<string>();
        foreach (var (label, _, _) in Ambiguous)
        {
            data.Add(label);
        }

        return data;
    }

    public static (string First, string Second) AmbiguousPair(string label)
    {
        var pair = Ambiguous.Single(p => p.Label == label);
        return (pair.First, pair.Second);
    }

    /// <summary>
    /// The database's own answer, in a fresh company and with plain SQL as the runtime role: true when it refuses
    /// <paramref name="second"/> after <paramref name="first"/>. Any error other than a unique violation fails the test.
    /// </summary>
    public static async Task<bool> DatabaseRefusesAsync(string app, string first, string second)
    {
        var company = await TestData.CompanyAsync(app);
        await TestData.AccountAsync(app, company, first);
        try
        {
            await TestData.AccountAsync(app, company, second);
            return false;
        }
        catch (Npgsql.PostgresException exception) when (exception.SqlState == Sql.UniqueViolation)
        {
            return true;
        }
    }
}
