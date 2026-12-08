using Codai.Configuration;
using FluentAssertions;

namespace Codai.Providers.Tests;

public class ProviderCatalogTests
{
    [Fact]
    public void Providers_using_the_openai_wire_format_are_identified_as_such()
    {
        var openAiCompatible = ProviderCatalog.All
            .Where(descriptor => descriptor.WireFormat == ProviderWireFormat.OpenAiCompatible)
            .Select(descriptor => descriptor.Name);

        openAiCompatible.Should().BeEquivalentTo(
            ["openai", "ollama", "openai-compatible", "deepseek", "openrouter", "qwen", "mistral", "grok"]);
    }

    [Fact]
    public void Lookup_is_case_insensitive_and_trims_whitespace()
    {
        ProviderCatalog.Get("  DeepSeek  ").Name.Should().Be(ProviderCatalog.DeepSeek);
    }

    [Fact]
    public void Only_local_and_custom_endpoint_providers_do_not_require_an_api_key()
    {
        ProviderCatalog.All
            .Where(descriptor => !descriptor.RequiresApiKey)
            .Select(descriptor => descriptor.Name)
            .Should().BeEquivalentTo(ProviderCatalog.Ollama, ProviderCatalog.OpenAiCompatible, ProviderCatalog.AnthropicCompatible);
    }

    [Fact]
    public void Custom_endpoint_providers_have_no_default_base_url_or_model()
    {
        foreach (var name in new[] { ProviderCatalog.OpenAiCompatible, ProviderCatalog.AnthropicCompatible })
        {
            var descriptor = ProviderCatalog.Get(name);
            descriptor.DefaultBaseUrl.Should().BeEmpty();
            descriptor.DefaultModel.Should().BeEmpty();
        }
    }

    [Fact]
    public void Every_provider_is_described_exactly_once()
    {
        ProviderCatalog.All.Select(descriptor => descriptor.Name)
            .Should().OnlyHaveUniqueItems();

        ProviderCatalog.All
            .Where(descriptor => descriptor.Name is not (ProviderCatalog.OpenAiCompatible or ProviderCatalog.AnthropicCompatible))
            .Should().AllSatisfy(descriptor =>
            {
                descriptor.DefaultBaseUrl.Should().NotBeNullOrWhiteSpace();
                descriptor.DefaultModel.Should().NotBeNullOrWhiteSpace();
            });
    }
}

public class ResolvedProviderOptionsTests
{
    [Fact]
    public void Context_limits_use_catalog_input_metadata_and_keep_explicit_output_reserve()
    {
        var resolved = ResolvedProviderOptions.From(new AiProviderOptions { Provider = "openai", Model = "gpt-4.1", MaxTokens = 64_000 });
        resolved.ContextWindowTokens.Should().BeGreaterThan(Codai.Core.Context.ContextWindow.For("gpt-4.1"));
        resolved.OutputReserveTokens.Should().Be(64_000);
        var unknown = ResolvedProviderOptions.From(new AiProviderOptions { Provider = "openai", Model = "unknown-model" });
        unknown.ContextWindowTokens.Should().Be(Codai.Core.Context.ContextWindow.DefaultTokens);
        unknown.OutputReserveTokens.Should().Be(4_096);
    }

    private static Configuration.AiProviderOptions Options(
        string provider,
        string? baseUrl = null,
        string? apiKey = null,
        string model = "gpt-4o") => new()
        {
            Provider = provider,
            Model = model,
            BaseUrl = baseUrl,
            ApiKey = apiKey,
        };

    [Fact]
    public void Applies_provider_default_base_url_when_missing()
    {
        var resolved = ResolvedProviderOptions.From(Options("anthropic"));

        resolved.BaseUrl.Should().Be("https://api.anthropic.com/v1");
    }

    [Fact]
    public void Applies_default_base_url_for_providers_that_previously_ignored_it()
    {
        // Regression guard for the original bug: these providers dropped their defaults.
        ResolvedProviderOptions.From(Options("ollama")).BaseUrl.Should().Be("http://localhost:11434/api");
        ResolvedProviderOptions.From(Options("gemini")).BaseUrl.Should().Be("https://generativelanguage.googleapis.com/v1beta");
        ResolvedProviderOptions.From(Options("deepseek")).BaseUrl.Should().Be("https://api.deepseek.com");
    }

    [Fact]
    public void Honours_explicit_base_url()
    {
        var resolved = ResolvedProviderOptions.From(
            Options("openai", baseUrl: "https://custom.example/v1"));

        resolved.BaseUrl.Should().Be("https://custom.example/v1");
    }

    [Fact]
    public void Trims_provider_and_model()
    {
        var resolved = ResolvedProviderOptions.From(Options("  openai  ", model: " gpt-4o "));

        resolved.Provider.Should().Be("openai");
        resolved.Model.Should().Be("gpt-4o");
    }

    [Fact]
    public void Ollama_does_not_require_api_key()
    {
        ResolvedProviderOptions.From(Options("ollama")).RequiresApiKey.Should().BeFalse();
    }

    [Theory]
    [InlineData("openai")]
    [InlineData("deepseek")]
    [InlineData("anthropic")]
    public void Remote_providers_require_api_key(string provider)
    {
        ResolvedProviderOptions.From(Options(provider)).RequiresApiKey.Should().BeTrue();
    }

    [Fact]
    public void EnsureUsable_throws_when_remote_provider_has_no_key()
    {
        var resolved = ResolvedProviderOptions.From(Options("deepseek"));

        var act = resolved.EnsureUsable;

        act.Should().Throw<ProviderConfigurationException>()
            .WithMessage("*requires an API key*");
    }

    [Fact]
    public void EnsureUsable_allows_ollama_without_key()
    {
        var act = ResolvedProviderOptions.From(Options("ollama")).EnsureUsable;

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData("openai-compatible")]
    [InlineData("anthropic-compatible")]
    public void Custom_endpoint_providers_do_not_require_an_api_key(string provider)
    {
        var resolved = ResolvedProviderOptions.From(Options(provider, baseUrl: "http://127.0.0.1:8080/v1", model: "local-model"));

        resolved.RequiresApiKey.Should().BeFalse();
        resolved.Invoking(r => r.EnsureUsable()).Should().NotThrow();
    }

    [Theory]
    [InlineData("openai-compatible")]
    [InlineData("anthropic-compatible")]
    public void Custom_endpoint_providers_require_a_base_url(string provider)
    {
        var resolved = ResolvedProviderOptions.From(Options(provider, model: "local-model"));

        resolved.Invoking(r => r.EnsureUsable()).Should().Throw<ProviderConfigurationException>()
            .WithMessage("*requires a base URL*ai_provider_config.base_url*");
    }

    [Theory]
    [InlineData("openai-compatible")]
    [InlineData("anthropic-compatible")]
    public void Custom_endpoint_providers_require_a_model(string provider)
    {
        var resolved = ResolvedProviderOptions.From(Options(provider, baseUrl: "http://127.0.0.1:8080/v1", model: ""));

        resolved.Invoking(r => r.EnsureUsable()).Should().Throw<ProviderConfigurationException>()
            .WithMessage("*requires a model*ai_provider_config.model*");
    }

    [Fact]
    public void Anthropic_compatible_client_is_created_without_key()
    {
        var resolved = ResolvedProviderOptions.From(Options("anthropic-compatible", baseUrl: "http://127.0.0.1:8080/v1", model: "local-model"));

        var act = () => new Codai.Providers.Anthropic.AnthropicChatClient(resolved);

        act.Should().NotThrow();
    }
}
