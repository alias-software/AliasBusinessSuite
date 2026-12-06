using System.Text.Json;
using Alias.Connect.Abstractions.Profiles;

namespace Alias.Connect.Runtime;

/// <summary>
/// Non-secret settings of a connection (<c>connect.connections.settings</c>, JSON object). String properties are passed
/// to the adapter; the reserved property <c>fieldOwnership</c> (<c>{"email": "alias"}</c>, keys = account fields, case
/// insensitive; values <c>erp</c> or <c>alias</c>) overrides the owner of fields in the adapter profile's default mapping.
/// </summary>
internal sealed record ConnectionSettings(
    IReadOnlyDictionary<string, string> Values,
    IReadOnlyDictionary<AccountField, FieldOwner> Ownership)
{
    public const string OwnershipProperty = "fieldOwnership";

    /// <exception cref="FormatException">Invalid JSON, not an object, unknown field or owner.</exception>
    public static ConnectionSettings Parse(string? json)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var ownership = new Dictionary<AccountField, FieldOwner>();
        if (string.IsNullOrWhiteSpace(json))
        {
            return new ConnectionSettings(values, ownership);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new FormatException("Connection settings are not valid JSON.", exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("Connection settings must be a JSON object.");
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, OwnershipProperty, StringComparison.Ordinal))
                {
                    ReadOwnership(property.Value, ownership);
                }
                else if (property.Value.ValueKind == JsonValueKind.String)
                {
                    values[property.Name] = property.Value.GetString()!;
                }
            }
        }

        return new ConnectionSettings(values, ownership);
    }

    /// <summary>The mapping with this connection's ownership overrides applied.</summary>
    public IReadOnlyList<FieldMapping> Apply(IEnumerable<FieldMapping> mapping) =>
        mapping.Select(m => Ownership.TryGetValue(m.Target, out var owner) ? m with { Owner = owner } : m).ToList();

    private static void ReadOwnership(JsonElement element, Dictionary<AccountField, FieldOwner> ownership)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"'{OwnershipProperty}' must be a JSON object.");
        }

        foreach (var entry in element.EnumerateObject())
        {
            // Exact (case-insensitive) member names only: no numeric or comma-combined enum values.
            var name = Enum.GetNames<AccountField>().FirstOrDefault(n => string.Equals(n, entry.Name, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException($"'{OwnershipProperty}' names an unknown account field.");

            var owner = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString() : null;
            ownership[Enum.Parse<AccountField>(name)] = owner switch
            {
                "erp" => FieldOwner.Erp,
                "alias" => FieldOwner.Alias,
                _ => throw new FormatException($"'{OwnershipProperty}' owners are 'erp' or 'alias'."),
            };
        }
    }
}
