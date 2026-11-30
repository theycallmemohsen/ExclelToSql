using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ExclelToSql.Data;

namespace ExclelToSql.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OtherTeachersApi : ControllerBase
    {
        private readonly ExclelToSqlContext _context;

        public OtherTeachersApi(ExclelToSqlContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var data = await _context.OtherTeachers.ToListAsync();

            return Ok(data);
        }
    }
}