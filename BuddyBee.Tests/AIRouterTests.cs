using BuddyBee.Api.Exceptions;
using BuddyBee.Api.Models;
using BuddyBee.Api.Services;
using Microsoft.Extensions.Configuration;

namespace BuddyBee.Tests;

public class AIRouterTests
{
    // ---------- Fake providers (stunt doubles) ----------

    private class FakeGemini : GeminiProvider
    {
        private readonly string _reply;
        private readonly Exception? _error;

        public int CallCount { get; private set; }

        public FakeGemini(
            IConfiguration config,
            ProviderKeyContext keys,
            string reply = "gemini reply",
            Exception? error = null)
            : base(config, new ToolRegistry(new List<ITool>()), keys)
        {
            _reply = reply;
            _error = error;
        }

        public override async Task<string> GenerateReply(
            string message,
            List<Message> history,
            string memoryContext)
        {
            CallCount++;
            await Task.CompletedTask;

            if (_error != null)
            {
                throw _error;
            }

            return _reply;
        }
    }

    private class FakeOpenAI : OpenAIProvider
    {
        private readonly string _reply;
        private readonly Exception? _error;

        public int CallCount { get; private set; }

        public FakeOpenAI(
            IConfiguration config,
            ProviderKeyContext keys,
            string reply = "openai reply",
            Exception? error = null)
            : base(config, keys, new ToolRegistry(new List<ITool>()))
        {
            _reply = reply;
            _error = error;
        }

        public override async Task<string> GenerateReply(
            string message,
            List<Message> history,
            string memoryContext)
        {
            CallCount++;
            await Task.CompletedTask;

            if (_error != null)
            {
                throw _error;
            }

            return _reply;
        }
    }

    // ---------- Helpers ----------

    private static IConfiguration MakeConfigWithBothServerKeys()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GEMINI_API_KEY"] = "fake-server-gemini-key",
                ["OPENAI_API_KEY"] = "fake-server-openai-key"
            })
            .Build();
    }

    private static AIProviderException MakeProviderError(string provider, string innerText)
    {
        return new AIProviderException(provider, "Provider call failed", new Exception(innerText));
    }

    // ---------- Test 1 ----------

    [Theory]
    [InlineData("429 Too Many Requests")]
    [InlineData("The request timed out")]
    [InlineData("503 Service Unavailable")]
    public async Task GenerateReply_TemporaryErrorOnFirstProvider_FallsBackToSecondProvider(string errorText)
    {
        // Arrange
        var config = MakeConfigWithBothServerKeys();
        var keys = new ProviderKeyContext();
        var gemini = new FakeGemini(config, keys, error: MakeProviderError("Gemini", errorText));
        var openAI = new FakeOpenAI(config, keys, reply: "openai reply");
        var router = new AIRouter(gemini, openAI, keys, config);

        // Act
        var result = await router.GenerateReply("hello", new List<Message>(), "");

        // Assert
        Assert.Equal("OpenAI", result.Provider);
        Assert.Equal("openai reply", result.Reply);
        Assert.Equal(1, gemini.CallCount);
        Assert.Equal(1, openAI.CallCount);
    }

    
    // ---------- Test 2 ----------

    [Theory]
    [InlineData("401 Unauthorized")]
    [InlineData("API key not valid. Please pass a valid API key.")]
    [InlineData("403 Forbidden")]
    public async Task GenerateReply_AuthErrorOnFirstProvider_DoesNotFallBack(string errorText)
    {
        // Arrange
        var config = MakeConfigWithBothServerKeys();
        var keys = new ProviderKeyContext();
        var gemini = new FakeGemini(config, keys, error: MakeProviderError("Gemini", errorText));
        var openAI = new FakeOpenAI(config, keys, reply: "openai reply");
        var router = new AIRouter(gemini, openAI, keys, config);

        // Act + Assert: the router must throw, not switch provider
        var ex = await Assert.ThrowsAsync<AIProviderException>(
            () => router.GenerateReply("hello", new List<Message>(), ""));

        Assert.Equal("Gemini", ex.Provider);
        Assert.Equal(1, gemini.CallCount);
        Assert.Equal(0, openAI.CallCount);
    }


    
    // ---------- Test 3 ----------

    [Fact]
    public async Task GeminiProvider_UserGaveOnlyOpenAIKey_DoesNotUseServerGeminiKey()
    {
        // Arrange
        var config = MakeConfigWithBothServerKeys();
        var keys = new ProviderKeyContext();
        keys.UserKeys["OpenAI"] = "user-own-openai-key";
        var realGemini = new GeminiProvider(config, new ToolRegistry(new List<ITool>()), keys);

        // Act + Assert
        var ex = await Assert.ThrowsAsync<AIProviderException>(
            () => realGemini.GenerateReply("hello", new List<Message>(), ""));

        Assert.Equal("USER_KEY_MISSING", ex.InnerException?.Message);
    }

    
    // ---------- 5xx fallback ----------

    [Theory]
    [InlineData("500 Internal Server Error")]
    [InlineData("502 Bad Gateway")]
    [InlineData("504 Gateway Timeout")]
    public async Task GenerateReply_ServerErrorOnFirstProvider_FallsBackToSecondProvider(string errorText)
    {
        // Arrange
        var config = MakeConfigWithBothServerKeys();
        var keys = new ProviderKeyContext();
        var gemini = new FakeGemini(config, keys, error: MakeProviderError("Gemini", errorText));
        var openAI = new FakeOpenAI(config, keys, reply: "openai reply");
        var router = new AIRouter(gemini, openAI, keys, config);

        // Act
        var result = await router.GenerateReply("hello", new List<Message>(), "");

        // Assert
        Assert.Equal("OpenAI", result.Provider);
        Assert.Equal(1, openAI.CallCount);
    }

    [Fact]
    public async Task GenerateReply_ErrorMentionsNumber5000_DoesNotFallBack()
    {
        // Arrange
        var config = MakeConfigWithBothServerKeys();
        var keys = new ProviderKeyContext();
        var gemini = new FakeGemini(config, keys,
            error: MakeProviderError("Gemini", "Request has 5000 tokens, which is too many"));
        var openAI = new FakeOpenAI(config, keys, reply: "openai reply");
        var router = new AIRouter(gemini, openAI, keys, config);

        // Act + Assert
        await Assert.ThrowsAsync<AIProviderException>(
            () => router.GenerateReply("hello", new List<Message>(), ""));

        Assert.Equal(0, openAI.CallCount);
    }
}