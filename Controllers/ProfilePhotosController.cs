using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Services;

namespace SchoolManagement.Controllers;

[Route("profile-photos")]
[Authorize(Roles = "Admin,Principal")]
public sealed class ProfilePhotosController(SchoolDbContext db, PhotoStorageService storage) : Controller
{
    [HttpGet("{category}/{fileName}")]
    public async Task<IActionResult> Get(string category, string fileName, CancellationToken ct)
    {
        if (category is not "students" and not "teachers"
            || Path.GetFileName(fileName) != fileName
            || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _))
            return NotFound();

        var storedPath = $"/profile-photos/{category}/{fileName}";
        var isReferenced = category == "students"
            ? await db.Students.AsNoTracking().AnyAsync(x => x.ImagePath == storedPath, ct)
            : await db.Teachers.AsNoTracking().AnyAsync(x => x.ImagePath == storedPath, ct);
        if (!isReferenced) return NotFound();

        var image = await storage.ReadAsync(category, fileName, ct);
        if (image is null) return NotFound();

        Response.Headers.CacheControl = "private, max-age=60";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image.Content, image.ContentType);
    }
}
