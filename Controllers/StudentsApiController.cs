using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using SchoolManagement.Data;
using SchoolManagement.Models;

namespace SchoolManagement.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin,Principal")]
    public class StudentsApiController : ControllerBase
    {
        private readonly SchoolDbContext _context;

        public StudentsApiController(SchoolDbContext context)
        {
            _context = context;
        }

        // INSERT STUDENT
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            CreateStudentRequest request)
        {
            bool classExists = await _context.Classes
                .AnyAsync(c => c.ClassId == request.ClassId);

            if (!classExists)
            {
                return BadRequest("Invalid ClassId.");
            }

            var student = new Student
            {
                StudentName = request.StudentName,
                AdmissionNumber = request.AdmissionNumber,
                Age = request.Age,
                Gender = request.Gender,
                ClassId = request.ClassId
            };

            _context.Students.Add(student);

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Student inserted successfully",
                studentId = student.StudentId
            });
        }

        // GET ALL STUDENTS WITH CLASS DETAILS
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var students = await _context.Students
                .Select(s => new
                {
                    s.StudentId,
                    s.StudentName,
                    s.AdmissionNumber,
                    s.Age,
                    s.Gender,
                    s.ClassId,
                    ClassName = s.Class!.ClassName,
                    Section = s.Class.Section
                })
                .ToListAsync();

            return Ok(students);
        }
    }
}
