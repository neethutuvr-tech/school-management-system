using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.Services;

namespace SchoolManagement.Controllers;

[ApiController]
[Route("api/ai")]
[Authorize(Roles = "Admin,Principal,Teacher")]
[EnableRateLimiting("ai")]
public sealed class AiController(SchoolDbContext db, IRagService rag, IConfiguration configuration) : ControllerBase
{
    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken ct) => Ok(new
    {
        configured = AiProviderOptions.IsChatConfigured(configuration),
        documents = await db.KnowledgeDocuments.CountAsync(ct),
        provider = AiProviderOptions.ChatProvider(configuration),
        model = AiProviderOptions.ChatModel(configuration)
    });

    [HttpGet("documents")]
    public async Task<IActionResult> Documents(CancellationToken ct) => Ok(await db.KnowledgeDocuments.AsNoTracking()
        .OrderByDescending(x => x.UploadedAtUtc)
        .Select(x => new RagDocumentRow(x.KnowledgeDocumentId, x.Title, x.FileName, x.UploadedAtUtc, x.ChunkCount))
        .ToListAsync(ct));

    [HttpPost("documents")]
    [Authorize(Roles = "Admin,Principal")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(600_000)]
    public async Task<IActionResult> UploadDocument([FromForm] IFormFile? file, [FromForm] string? title, CancellationToken ct)
    {
        if (file is null || file.Length is <= 0 or > 550_000)
            return BadRequest(new { message = "Choose a text document smaller than 550 KB." });
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not ".txt" and not ".md" and not ".csv")
            return BadRequest(new { message = "Upload a .txt, .md or .csv text document." });

        string content;
        await using (var stream = file.OpenReadStream())
        using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            content = await reader.ReadToEndAsync(ct);
        if (string.IsNullOrWhiteSpace(content)) return BadRequest(new { message = "This document is empty." });
        if (content.Length > 500_000) return BadRequest(new { message = "This document is too large after decoding." });

        try
        {
            var safeName = Path.GetFileName(file.FileName);
            var documentTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(safeName) : title.Trim();
            var id = await rag.IndexAsync(documentTitle, safeName, content, ct);
            return Ok(new { id, message = "Document indexed and ready for retrieval." });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("documents/{id:int}")]
    [Authorize(Roles = "Admin,Principal")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDocument(int id, CancellationToken ct)
    {
        var document = await db.KnowledgeDocuments.SingleOrDefaultAsync(x => x.KnowledgeDocumentId == id, ct);
        if (document is null) return NotFound();
        db.KnowledgeDocuments.Remove(document);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("ask")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask(AiQuestionInput input, CancellationToken ct)
    {
        try { return Ok(await rag.AskAsync(input.Question, ct)); }
        catch (InvalidOperationException ex) { return Problem(title: "AI request failed", detail: ex.Message, statusCode: 502); }
        catch (HttpRequestException) { return Problem(title: "AI service unavailable", detail: "Could not reach the configured language model service.", statusCode: 502); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return Problem(title: "AI request timed out", detail: "The language model took too long to respond. Please try again.", statusCode: 504); }
    }
}
