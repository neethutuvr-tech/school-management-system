using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SchoolManagement.Services;
using Xunit;

namespace SchoolManagement.Tests;

public sealed class EmailSenderConfigurationTests
{
    [Fact]
    public async Task MissingSmtpConfigurationFailsClosedWithoutAttemptingDelivery()
    {
        var sender = new SmtpEmailSender(Options.Create(new SmtpEmailOptions()), NullLogger<SmtpEmailSender>.Instance);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendAsync("test@example.test", "Test", "<p>Test</p>"));
        Assert.Contains("EMAIL_SMTP_HOST", error.Message);
    }
}
