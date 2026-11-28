
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;

namespace SchoolManagement.Controllers
{
    [Authorize(Roles = "Admin,Principal")]
    public class ClassesController : Controller
    {
        private readonly SchoolDbContext _context;

        public ClassesController(SchoolDbContext context)
        {
            _context = context;
        }

        // READ: Display all classes
        public async Task<IActionResult> Index()
        {
            var classes = await _context.Classes
                .AsNoTracking()
                .OrderBy(c => c.ClassName)
                .ThenBy(c => c.Section)
                .ToListAsync();

            return View(classes);
        }

        // DETAILS: Display one class and its students
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var schoolClass = await _context.Classes
                .Include(c => c.Students)
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClassId == id);

            if (schoolClass == null)
                return NotFound();

            return View(schoolClass);
        }

        // CREATE: Open form
        public IActionResult Create()
        {
            return View();
        }

        // CREATE: Save class
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Class schoolClass)
        {
            bool duplicate = await _context.Classes.AnyAsync(c =>
                c.ClassName == schoolClass.ClassName &&
                c.Section == schoolClass.Section);

            if (duplicate)
            {
                ModelState.AddModelError(
                    "Section",
                    "This class and section already exist.");
            }

            if (ModelState.IsValid)
            {
                _context.Classes.Add(schoolClass);
                await _context.SaveChangesAsync();

                TempData["Success"] = "Class added successfully!";

                return RedirectToAction(nameof(Index));
            }

            return View(schoolClass);
        }

        // EDIT: Open form
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
                return NotFound();

            var schoolClass = await _context.Classes.FindAsync(id);

            if (schoolClass == null)
                return NotFound();

            return View(schoolClass);
        }

        // EDIT: Update class
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id, Class schoolClass)
        {
            if (id != schoolClass.ClassId)
                return NotFound();

            var existingClass = await _context.Classes.FindAsync(id);

            if (existingClass == null)
                return NotFound();

            bool duplicate = await _context.Classes.AnyAsync(c =>
                c.ClassName == schoolClass.ClassName &&
                c.Section == schoolClass.Section &&
                c.ClassId != id);

            if (duplicate)
            {
                ModelState.AddModelError(
                    "Section",
                    "This class and section already exist.");
            }

            if (ModelState.IsValid)
            {
                existingClass.ClassName = schoolClass.ClassName;
                existingClass.Section = schoolClass.Section;

                await _context.SaveChangesAsync();

                TempData["Success"] = "Class updated successfully!";

                return RedirectToAction(nameof(Index));
            }

            return View(schoolClass);
        }

        // DELETE: Confirmation page
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
                return NotFound();

            var schoolClass = await _context.Classes
                .Include(c => c.Students)
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClassId == id);

            if (schoolClass == null)
                return NotFound();

            return View(schoolClass);
        }

        // DELETE: Remove class
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var schoolClass = await _context.Classes
                .Include(c => c.Students)
                .FirstOrDefaultAsync(c => c.ClassId == id);

            if (schoolClass == null)
                return NotFound();

            var hasEnrollmentHistory = await _context.Sections
                .AnyAsync(s => s.ClassId == id && s.Enrollments.Any());
            var hasSubjectHistory = await _context.ClassSubjects
                .AnyAsync(s => s.ClassId == id && (s.TeacherAssignments.Any() || s.ExamSubjects.Any()));

            if (schoolClass.Students.Any() || hasEnrollmentHistory || hasSubjectHistory || await _context.Sections.AnyAsync(s => s.ClassId == id) || await _context.ClassSubjects.AnyAsync(s => s.ClassId == id))
            {
                TempData["Error"] =
                    "This class has students, sections, subject assignments or academic history. Deactivate or reuse it instead of deleting it.";

                return RedirectToAction(nameof(Index));
            }

            _context.Classes.Remove(schoolClass);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Class deleted successfully!";

            return RedirectToAction(nameof(Index));
        }
    }
}
