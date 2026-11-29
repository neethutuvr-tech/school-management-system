using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;
using System.Net.Mail;

namespace SchoolManagement.Services;

/// <summary>
/// Sends account messages through Resend's HTTPS API. No API key or sender
/// identity is embedded in source; both are supplied by deployment configuration.
/// </summary>
public sealed class ResendEmailSender(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<ResendEmailSender> logger) : IEmailSender
{
    private const string Endpoint = "https://api.resend.com/emails";

    public async Task SendAsync(
        string recipient,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        var apiKey = configuration["RESEND_API_KEY"];
        var fromAddress = configuration["EMAIL_FROM_ADDRESS"];
        var fromName = configuration["EMAIL_FROM_NAME"] ?? "School Management";

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromAddress))
            throw new InvalidOperationException(
                "Email delivery is not configured. Set RESEND_API_KEY and EMAIL_FROM_ADDRESS in the hosting secret settings.");

        // Validate addresses before sending; never log the key, body, or token URL.
        var sender = new MailAddress(fromAddress, fromName);
        var destination = new MailAddress(recipient);

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(new
        {
            from = sender.ToString(),
            to = new[] { destination.Address },
            subject,
            html = htmlBody
        });

        using var response = await httpClient.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("Resend email request failed with HTTP status {StatusCode}.",
                (int)response.StatusCode);
            throw new InvalidOperationException(
                $"Email provider rejected the message (HTTP {(int)response.StatusCode}). Check Resend configuration and sender verification.");
        }

        logger.LogInformation("Account email accepted by Resend for recipient domain {RecipientDomain}.",
            destination.Host);
    }
}
