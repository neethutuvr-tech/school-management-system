using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SchoolManagement.Services;
using Xunit;

namespace SchoolManagement.Tests;

public sealed class EmailSenderConfigurationTests
{
    [Fact]
    public async Task MissingResendConfigurationFailsClosedWithoutAttemptingDelivery()
    {
        using var client = new HttpClient(new RecordingHandler());
        var sender = new ResendEmailSender(
            client,
            new ConfigurationBuilder().Build(),
            NullLogger<ResendEmailSender>.Instance);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendAsync("test@example.test", "Test", "<p>Test</p>"));

        Assert.Contains("RESEND_API_KEY", error.Message);
    }

    [Fact]
    public async Task ConfiguredSenderUsesResendHttpsApiAndBearerCredential()
    {
        var handler = new RecordingHandler();
        using var client = new HttpClient(handler);
        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RESEND_API_KEY"] = "re_test_only_not_a_real_secret",
                ["EMAIL_FROM_ADDRESS"] = "school@example.test",
                ["EMAIL_FROM_NAME"] = "School Test"
            })
            .Build();
        var sender = new ResendEmailSender(
            client, settings, NullLogger<ResendEmailSender>.Instance);

        await sender.SendAsync("student@example.test", "Confirm account", "<p>Confirm</p>");

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://api.resend.com/emails", handler.RequestUri?.ToString());
        Assert.Equal("Bearer", handler.AuthorizationScheme);
        Assert.Equal("re_test_only_not_a_real_secret", handler.AuthorizationParameter);
        Assert.Contains("school@example.test", handler.Body);
        Assert.Contains("student@example.test", handler.Body);
        Assert.Contains("Confirm account", handler.Body);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? AuthorizationScheme { get; private set; }
        public string? AuthorizationParameter { get; private set; }
        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            AuthorizationScheme = request.Headers.Authorization?.Scheme;
            AuthorizationParameter = request.Headers.Authorization?.Parameter;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
