using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Alias.Crm.IntegrationTests.Auth;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// The committed OpenAPI document, its in-process generation (through the host type pinned in
/// <see cref="AccountsContract.OpenApi"/>, called by reflection until it exists), the normalisation used by the drift check and
/// a small JSON Schema checker (enough for the <c>Account</c> response: <c>$ref</c>, <c>type</c> incl. arrays and
/// <c>null</c>, <c>nullable</c>, <c>oneOf</c>/<c>anyOf</c>/<c>allOf</c>, <c>enum</c>, <c>required</c>,
/// <c>properties</c>, <c>additionalProperties: false</c>, <c>items</c>, formats <c>uuid</c> and <c>date-time</c>).
/// </summary>
internal static class OpenApiSupport
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, NewLine = "\n" };

    public static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AliasBusinessSuite.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new FileNotFoundException("AliasBusinessSuite.slnx not found above " + AppContext.BaseDirectory);
    }

    public static string CommittedPath() =>
        Path.Combine(RepositoryRoot(), AccountsContract.OpenApi.DocumentPath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The committed document, parsed; fails the test with the path when it is missing.</summary>
    public static JsonDocument Committed()
    {
        var path = CommittedPath();
        Assert.True(File.Exists(path), $"the committed OpenAPI document {AccountsContract.OpenApi.DocumentPath} is missing ({path})");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    /// <summary>Generates the document in process from a started host (T05 brief item 6a).</summary>
    public static async Task<string> GenerateAsync(IServiceProvider services)
    {
        var assembly = typeof(Program).Assembly;
        var type = assembly.GetType(AccountsContract.OpenApi.GeneratorType);
        Assert.True(type is not null, $"T05 contract: type {AccountsContract.OpenApi.GeneratorType} is missing from {assembly.GetName().Name}");
        var method = type!.GetMethod(
            AccountsContract.OpenApi.GeneratorMethod,
            BindingFlags.Public | BindingFlags.Static,
            new[] { typeof(IServiceProvider), typeof(CancellationToken) });
        Assert.True(
            method is not null && method.ReturnType == typeof(Task<string>),
            $"T05 contract: {AccountsContract.OpenApi.GeneratorType}.{AccountsContract.OpenApi.GeneratorMethod}(IServiceProvider, CancellationToken) → Task<string> is missing");
        var task = (Task<string>)method!.Invoke(
            null,
            BindingFlags.DoNotWrapExceptions,
            binder: null,
            new object[] { services, TestContext.Current.CancellationToken },
            CultureInfo.InvariantCulture)!;
        return await task;
    }

    /// <summary>Normalised text: object members sorted ordinally (arrays keep their order), indented, LF line endings.</summary>
    public static string Normalise(string json)
    {
        var node = JsonNode.Parse(json) ?? throw new InvalidOperationException("empty OpenAPI document");
        return Sorted(node)!.ToJsonString(Indented) + "\n";
    }

    /// <summary>The first differing line of two normalised texts, for the failure message (null when equal).</summary>
    public static string? FirstDifference(string expected, string actual)
    {
        if (string.Equals(expected, actual, StringComparison.Ordinal))
        {
            return null;
        }

        var left = expected.Split('\n');
        var right = actual.Split('\n');
        for (var i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var l = i < left.Length ? left[i] : "<end of document>";
            var r = i < right.Length ? right[i] : "<end of document>";
            if (!string.Equals(l, r, StringComparison.Ordinal))
            {
                return string.Create(CultureInfo.InvariantCulture, $"line {i + 1}: committed «{l.Trim()}» generated «{r.Trim()}»");
            }
        }

        return "documents differ";
    }

    /// <summary>The schema at a JSON pointer-like path of names under the root (null when absent).</summary>
    public static JsonElement? At(JsonElement root, params string[] path)
    {
        var current = root;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out var next))
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    /// <summary>Resolves a local <c>$ref</c> (<c>#/components/schemas/X</c>); other schemas are returned as is.</summary>
    public static JsonElement Resolve(JsonElement document, JsonElement schema)
    {
        var current = schema;
        for (var depth = 0; depth < 16 && current.ValueKind == JsonValueKind.Object && current.TryGetProperty("$ref", out var reference); depth++)
        {
            var pointer = reference.GetString() ?? string.Empty;
            Assert.StartsWith("#/", pointer, StringComparison.Ordinal);
            var target = At(document.Clone(), pointer[2..].Split('/'));
            Assert.True(target is not null, "unresolved $ref " + pointer);
            current = target!.Value;
        }

        return current;
    }

    /// <summary>Validation errors of <paramref name="value"/> against <paramref name="schema"/> (empty = valid).</summary>
    public static List<string> Validate(JsonElement document, JsonElement schema, JsonElement value, string path = "$")
    {
        var errors = new List<string>();
        schema = Resolve(document, schema);
        if (schema.ValueKind == JsonValueKind.True)
        {
            return errors;
        }

        if (schema.TryGetProperty("allOf", out var allOf))
        {
            foreach (var part in allOf.EnumerateArray())
            {
                errors.AddRange(Validate(document, part, value, path));
            }
        }

        foreach (var keyword in new[] { "oneOf", "anyOf" })
        {
            if (schema.TryGetProperty(keyword, out var options)
                && !options.EnumerateArray().Any(option => Validate(document, option, value, path).Count == 0))
            {
                errors.Add($"{path}: matches no {keyword} branch ({value.GetRawText()})");
            }
        }

        if (schema.TryGetProperty("type", out var type) && !TypeMatches(type, schema, value))
        {
            errors.Add($"{path}: {value.ValueKind} does not match type {type.GetRawText()}");
            return errors;
        }

        if (schema.TryGetProperty("enum", out var allowed) && value.ValueKind != JsonValueKind.Null
            && !allowed.EnumerateArray().Any(a => a.GetRawText() == value.GetRawText()))
        {
            errors.Add($"{path}: {value.GetRawText()} not in enum {allowed.GetRawText()}");
        }

        if (value.ValueKind == JsonValueKind.String && schema.TryGetProperty("format", out var format))
        {
            var text = value.GetString()!;
            var ok = format.GetString() switch
            {
                "uuid" => Guid.TryParse(text, out _),
                "date-time" => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _),
                _ => true,
            };
            if (!ok)
            {
                errors.Add($"{path}: '{text}' is not a {format.GetString()}");
            }
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var required))
            {
                foreach (var name in required.EnumerateArray().Select(r => r.GetString()!))
                {
                    if (!value.TryGetProperty(name, out _))
                    {
                        errors.Add($"{path}: required property '{name}' is missing");
                    }
                }
            }

            var properties = schema.TryGetProperty("properties", out var declared) ? declared : default;
            foreach (var property in value.EnumerateObject())
            {
                if (properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(property.Name, out var propertySchema))
                {
                    errors.AddRange(Validate(document, propertySchema, property.Value, path + "." + property.Name));
                }
                else if (schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False)
                {
                    errors.Add($"{path}: property '{property.Name}' is not allowed");
                }
            }
        }

        if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                errors.AddRange(Validate(document, items, item, string.Create(CultureInfo.InvariantCulture, $"{path}[{index++}]")));
            }
        }

        return errors;
    }

    /// <summary>Names of the properties a schema declares (after <c>$ref</c> and <c>allOf</c>).</summary>
    public static List<string> PropertyNames(JsonElement document, JsonElement schema)
    {
        schema = Resolve(document, schema);
        var names = new List<string>();
        if (schema.TryGetProperty("properties", out var properties))
        {
            names.AddRange(properties.EnumerateObject().Select(p => p.Name));
        }

        if (schema.TryGetProperty("allOf", out var allOf))
        {
            foreach (var part in allOf.EnumerateArray())
            {
                names.AddRange(PropertyNames(document, part));
            }
        }

        return names.Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    /// <summary>The string values of a schema's <c>enum</c> (after <c>$ref</c>).</summary>
    public static List<string> EnumValues(JsonElement document, JsonElement schema)
    {
        schema = Resolve(document, schema);
        Assert.True(schema.TryGetProperty("enum", out var values), "schema without enum: " + schema.GetRawText());
        return values.EnumerateArray().Select(v => v.GetString()!).ToList();
    }

    private static bool TypeMatches(JsonElement type, JsonElement schema, JsonElement value)
    {
        var types = type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Select(t => t.GetString()!).ToList()
            : new List<string> { type.GetString()! };
        if (schema.TryGetProperty("nullable", out var nullable) && nullable.ValueKind == JsonValueKind.True)
        {
            types.Add("null");
        }

        return types.Any(t => t switch
        {
            "null" => value.ValueKind == JsonValueKind.Null,
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            _ => false,
        });
    }

    private static JsonNode? Sorted(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                var sorted = new JsonObject();
                foreach (var (name, child) in obj.OrderBy(p => p.Key, StringComparer.Ordinal).ToList())
                {
                    sorted[name] = Sorted(child?.DeepClone());
                }

                return sorted;
            case JsonArray array:
                var copy = new JsonArray();
                foreach (var child in array)
                {
                    copy.Add(Sorted(child?.DeepClone()));
                }

                return copy;
            default:
                return node?.DeepClone();
        }
    }

    /// <summary>UTF-8 without BOM, LF.</summary>
    public static void Write(string path, string normalised)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, normalised, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
