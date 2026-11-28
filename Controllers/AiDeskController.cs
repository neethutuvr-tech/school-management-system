using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Services;

namespace SchoolManagement.Controllers;

[Authorize(Roles = "Admin,Principal,Teacher")]
public sealed class AiDeskController(SchoolDbContext db, IConfiguration configuration) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewBag.IsManager = User.IsInRole("Admin") || User.IsInRole("Principal");
        ViewBag.IsConfigured = !string.IsNullOrWhiteSpace(configuration["OpenAI:ApiKey"] ?? configuration["OPENAI_API_KEY"]);
        ViewBag.ChatModel = configuration["OpenAI:ChatModel"] ?? "gpt-4o-mini";
        ViewBag.Documents = await db.KnowledgeDocuments.AsNoTracking().OrderByDescending(x => x.UploadedAtUtc)
            .Select(x => new RagDocumentRow(x.KnowledgeDocumentId, x.Title, x.FileName, x.UploadedAtUtc, x.ChunkCount))
            .ToListAsync(cancellationToken);
        return View();
    }
}
