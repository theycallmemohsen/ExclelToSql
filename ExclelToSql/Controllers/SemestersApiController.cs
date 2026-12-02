using ExclelToSql.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExclelToSql.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class SemestersApiController : ControllerBase
    {
        private readonly ExclelToSqlContext _context;

        public SemestersApiController(ExclelToSqlContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var semesters = await _context.Semesters
                .AsNoTracking()
                .OrderByDescending(semester => semester.SemesterCode)
                .ThenBy(semester => semester.Id)
                .Select(semester => new
                {
                    semester.Id,
                    semester.SemesterCode,
                    semester.Title,
                    semester.IsCurrent,
                    semester.Archieved
                })
                .ToListAsync();

            return Ok(semesters);
        }
    }
}
