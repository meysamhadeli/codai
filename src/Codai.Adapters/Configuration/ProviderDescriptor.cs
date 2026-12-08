namespace Codai.Configuration;

/// <summary>
/// Everything Codai needs to know about a supported provider: its identifier, its
/// defaults and how to reach it.
/// </summary>
/// <param name="Name">Stable provider identifier used in configuration and on the command line.</param>
/// <param name="DefaultBaseUrl">Endpoint used when the configuration supplies none; empty when the user must supply one.</param>
/// <param name="DefaultModel">Model used when the configuration supplies none; empty when the user must supply one.</param>
/// <param name="WireFormat">Protocol the provider speaks.</param>
/// <param name="RequiresApiKey">False when the server accepts requests without a credential.</param>
public sealed record ProviderDescriptor(
    string Name,
    string DefaultBaseUrl,
    string DefaultModel,
    ProviderWireFormat WireFormat,
    bool RequiresApiKey = true)
{
    /// <summary>
    /// Additional model IDs suggested when live discovery is unavailable. These
    /// are not a guarantee of account access, installation, or tool support.
    /// </summary>
    public IReadOnlyList<string> SuggestedModels { get; init; } = [];
}
