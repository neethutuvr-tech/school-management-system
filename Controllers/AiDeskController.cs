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
        ViewBag.IsConfigured = AiProviderOptions.IsChatConfigured(configuration);
        ViewBag.ChatProvider = AiProviderOptions.ChatProvider(configuration);
        ViewBag.ChatModel = AiProviderOptions.ChatModel(configuration);
        ViewBag.Documents = await db.KnowledgeDocuments.AsNoTracking().OrderByDescending(x => x.UploadedAtUtc)
            .Select(x => new RagDocumentRow(x.KnowledgeDocumentId, x.Title, x.FileName, x.UploadedAtUtc, x.ChunkCount))
            .ToListAsync(cancellationToken);
        return View();
    }
}
