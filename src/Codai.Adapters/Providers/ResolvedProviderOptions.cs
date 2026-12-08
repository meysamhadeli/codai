using Codai.Configuration;
using Codai.Core.Context;
using Codai.Pricing;

namespace Codai.Providers;

/// <summary>
/// Fully resolved provider settings: base URL defaults applied and validated.
/// </summary>
public sealed record ResolvedProviderOptions
{
    public required string Provider { get; init; }

    public required string Model { get; init; }

    public required string BaseUrl { get; init; }

    public string? ApiKey { get; init; }

    public string? Account { get; init; }

    public string? ApiVersion { get; init; }

    public float? Temperature { get; init; }

    /// <summary>Reasoning effort for reasoning-capable models, when configured.</summary>
    public ReasoningEffortLevel? ReasoningEffort { get; init; }

    public int MaxTokens { get; init; }

    /// <summary>Catalog input ceiling or combined window, then a model-family estimate when unavailable.</summary>
    public int ContextWindowTokens
    {
        get
        {
            var metadata = EmbeddedPricingCatalog.Instance.Find(Provider, Model);
            var input = metadata?.MaxInputTokens ?? 0;
            var context = metadata?.MaxContextTokens ?? 0;
            return input > 0 ? (context > 0 ? Math.Min(input, context) : input)
                : context > 0 ? context : ContextWindow.For(Model);
        }
    }

    /// <summary>Configured output allowance, or bounded model-specific default headroom.</summary>
    public int OutputReserveTokens => MaxTokens > 0 ? MaxTokens : Math.Min(ContextWindowTokens / 4,
        EmbeddedPricingCatalog.Instance.Find(Provider, Model)?.MaxOutputTokens is > 0 and var tokens ? Math.Min(tokens, 20_000) : 4_096);

    /// <summary>
    /// When false the provider is asked for a single (non-streamed) completion.
    /// The original Go implementation always streamed; this flag makes the
    /// documented <c>stream</c> setting actually take effect.
    /// </summary>
    public bool Stream { get; init; } = true;

    /// <summary>
    /// Builds the settings, applying the provider's default base URL when none was
    /// supplied (fixing the original bug where defaults were silently ignored).
    /// </summary>
    public static ResolvedProviderOptions From(AiProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var provider = options.Provider.Trim();

        return new ResolvedProviderOptions
        {
            Provider = provider,
            Model = ProviderDefaults.ResolveModel(provider, options.Model),
            BaseUrl = ProviderDefaults.ResolveBaseUrl(provider, options.BaseUrl),
            ApiKey = string.IsNullOrWhiteSpace(options.ApiKey) ? null : options.ApiKey,
            Account = string.IsNullOrWhiteSpace(options.Account) ? null : options.Account,
            ApiVersion = string.IsNullOrWhiteSpace(options.ApiVersion) ? null : options.ApiVersion,
            Temperature = options.Temperature,
            ReasoningEffort = options.ReasoningEffort,
            MaxTokens = options.MaxTokens,
            Stream = options.Stream,
        };
    }

    /// <summary>Provider requires an API key to authenticate.</summary>
    public bool RequiresApiKey =>
        !ProviderCatalog.TryGet(Provider, out var descriptor) || descriptor.RequiresApiKey &&
        !(descriptor.WireFormat == ProviderWireFormat.OpenAiCompatible &&
            Uri.TryCreate(BaseUrl, UriKind.Absolute, out var endpoint) &&
            endpoint.Scheme is "http" or "https" && endpoint.IsLoopback);

    public void EnsureUsable()
    {
        if (Account is not null)
        {
            if (Provider != ProviderCatalog.OpenAi || BaseUrl.TrimEnd('/') != ProviderCatalog.Get(ProviderCatalog.OpenAi).DefaultBaseUrl ||
                Account.Length != 64 || !Account.All(char.IsAsciiHexDigit))
            {
                throw new ProviderConfigurationException("Account connections require the supported plan endpoint. Run 'codai auth' to change connections.");
            }
            return;
        }
        if (string.IsNullOrWhiteSpace(BaseUrl))
        {
            throw new ProviderConfigurationException(
                $"Provider '{Provider}' requires a base URL. Set ai_provider_config.base_url.");
        }
        if (string.IsNullOrWhiteSpace(Model))
        {
            throw new ProviderConfigurationException(
                $"Provider '{Provider}' requires a model. Set ai_provider_config.model.");
        }
        if (RequiresApiKey && string.IsNullOrWhiteSpace(ApiKey))
        {
            throw new ProviderConfigurationException(
                $"Provider '{Provider}' requires an API key. Set it in .codai.yml, " +
                "the API_KEY environment variable, or the --api_key flag.");
        }
    }
}
