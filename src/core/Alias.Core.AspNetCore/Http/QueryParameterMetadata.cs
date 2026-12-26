namespace Alias.Core.AspNetCore.Http;

/// <summary>
/// Endpoint metadata: an optional query parameter the handler reads itself (<see cref="QueryValues"/>), for the OpenAPI
/// document. <see cref="Minimum"/> and <see cref="Maximum"/> bound the value of an integer and the length of a string.
/// </summary>
public sealed record QueryParameterMetadata(string Name, bool IsInteger, string Description)
{
    public int? Minimum { get; init; }

    public int? Maximum { get; init; }

    public int? Default { get; init; }
}
