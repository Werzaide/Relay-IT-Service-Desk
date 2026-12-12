using System.Net;
using System.Net.Http;
using System.Text;
using Microsoft.Extensions.Configuration;
using ServiceDesk.Domain;
using ServiceDesk.Web;
using Xunit;

namespace ServiceDesk.Tests;

public sealed class AssistantTests
{
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? RequestBody { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://openrouter.ai/api/v1/chat/completions", request.RequestUri?.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            RequestBody = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static IConfiguration Config(bool enabled) => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?> { ["OpenRouter:Enabled"] = enabled.ToString(), ["OpenRouter:ApiKey"] = "unit-test-placeholder" }).Build();

    [Fact]
    public async Task DisabledProviderDoesNotMakeNetworkRequests()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        using var http = new HttpClient(handler);
        var assistant = new TicketAssistant(http, Config(false));
        var error = await Assert.ThrowsAsync<AssistantUnavailable>(() => assistant.Suggest(new("DNS error", "Cannot resolve domains"), CancellationToken.None));
        Assert.Equal(503, error.Status);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task UsesActualModelResponseAndExtractsClassification()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"model":"test/model","choices":[{"message":{"content":"Category: Network\nPriority: High\nRun nslookup to test resolution."},"finish_reason":"stop"}]}""");
        using var http = new HttpClient(handler);
        var result = await new TicketAssistant(http, Config(true)).Suggest(new("DNS error", "Cannot resolve domains"), CancellationToken.None);
        Assert.Equal("Network", result.Category);
        Assert.Equal("High", result.Priority);
        Assert.Equal("Run nslookup to test resolution.", result.Suggestion);
        Assert.Equal("OpenRouter · test/model", result.Source);
        Assert.Contains("openrouter/free", handler.RequestBody);
        Assert.DoesNotContain("unit-test-placeholder", handler.RequestBody);
    }

    [Theory]
    [InlineData(401, 502)]
    [InlineData(429, 429)]
    [InlineData(500, 502)]
    public async Task ProviderErrorsAreNotSubstitutedWithAdvice(int upstream, int expected)
    {
        var handler = new StubHandler((HttpStatusCode)upstream, "{}");
        using var http = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<AssistantUnavailable>(() => new TicketAssistant(http, Config(true)).Suggest(new("DNS error", "Cannot resolve domains"), CancellationToken.None));
        Assert.Equal(expected, error.Status);
    }

    [Fact]
    public void BusinessSlaSkipsWeekend()
    {
        var friday = new DateTime(2026, 12, 11, 16, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc), SlaCalendar.BusinessDeadline(friday, 2, 9, 17));
    }
}
