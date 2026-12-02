using ExclelToSql.Data;
using ExclelToSql.Data.Filters;
using ExclelToSql.Models;
using ExclelToSql.Models.DTO;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExclelToSql.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ClassesApiController : ControllerBase
    {
        private readonly ExclelToSqlContext _context;

        public ClassesApiController(ExclelToSqlContext context)
        {
            _context = context;
        }
        public record PagedResult<T>(List<T> Data, int TotalCount, int Page, int PageSize);
        //
        // DELETE: api/ClassesApi/{id}
        [HttpDelete("{id:int}")]
        [SessionAuthorize]
        public async Task<IActionResult> DeleteClass(int id)
        {
            try
            {
                var classRecord = await _context.Classes
                    .FirstOrDefaultAsync(c => c.Id == id);

                if (classRecord == null)
                    return NotFound(new { message = "Class not found." });

                _context.Classes.Remove(classRecord);
                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "Class deleted successfully.",
                    id = classRecord.Id
                });
            }
            catch (DbUpdateException)
            {
                return Conflict(new
                {
                    message = "The class could not be deleted because of a database constraint or update error."
                });
            }
            catch (Exception)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "An error occurred while deleting the class."
                });
            }
        }

        // DELETE: api/ClassesApi/Teacher/{personalCode}
        [HttpDelete("Teacher/{personalCode}")]
        [SessionAuthorize]
        public async Task<IActionResult> DeleteTeacherClasses(string personalCode)
        {
            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var teacherExists = await _context.Teachers
                    .AnyAsync(t => t.PersonalCode == personalCode);

                if (!teacherExists)
                    return NotFound(new { message = "Teacher not found." });

                var classRecords = await _context.Classes
                    .Where(c => c.TeacherId == personalCode)
                    .ToListAsync();

                _context.Classes.RemoveRange(classRecords);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new { deletedCount = classRecords.Count });
            }
            catch (DbUpdateException)
            {
                return Conflict(new
                {
                    message = "The teacher's classes could not be deleted because of a database constraint or update error."
                });
            }
            catch (Exception)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "An error occurred while deleting the teacher's classes."
                });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateClassesBatchRequest request)
        {
            if (request.Classes == null || request.Classes.Count == 0)
                return BadRequest(new { message = "At least one class is required." });

            if (request.Classes.Any(item => item is null))
                return BadRequest(new { message = "Class entries cannot be null." });

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var teacher = await _context.Teachers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.PersonalCode == request.TeacherId);

                if (teacher == null)
                    return NotFound(new { message = "Teacher not found." });

                if (!teacher.SemesterCode.HasValue)
                    return Conflict(new { message = "The teacher does not have an assigned semester." });

                var courseIds = request.Classes.Select(c => c.CourseId).Distinct().ToArray();
                var groupCodes = request.Classes.Select(c => c.GroupCode).Distinct().ToArray();
                var sectionIds = request.Classes.Select(c => c.Section).Distinct().ToArray();

                var existingCourseIds = (await _context.Courses.AsNoTracking()
                    .Where(c => courseIds.Contains(c.CourseId))
                    .Select(c => c.CourseId)
                    .ToListAsync()).ToHashSet();
                var existingGroupCodes = (await _context.EducationalGroups.AsNoTracking()
                    .Where(g => groupCodes.Contains(g.Id))
                    .Select(g => g.Id)
                    .ToListAsync()).ToHashSet();
                var existingSectionIds = (await _context.Sections.AsNoTracking()
                    .Where(s => sectionIds.Contains(s.Id))
                    .Select(s => s.Id)
                    .ToListAsync()).ToHashSet();

                var invalidReferences = request.Classes
                    .Select((item, index) => new
                    {
                        index,
                        courseId = existingCourseIds.Contains(item.CourseId) ? (int?)null : item.CourseId,
                        groupCode = existingGroupCodes.Contains(item.GroupCode) ? (int?)null : item.GroupCode,
                        section = existingSectionIds.Contains(item.Section) ? (int?)null : item.Section
                    })
                    .Where(item => item.courseId.HasValue || item.groupCode.HasValue || item.section.HasValue)
                    .ToList();

                if (invalidReferences.Count > 0)
                    return NotFound(new
                    {
                        message = "One or more class entries reference records that do not exist.",
                        errors = invalidReferences
                    });

                var creationDate = DateOnly.FromDateTime(DateTime.Today);
                var classRecords = request.Classes.Select(item => new Class
                {
                    TeacherId = teacher.PersonalCode,
                    CourseId = item.CourseId,
                    GroupCode = item.GroupCode,
                    Section = item.Section,
                    StudentsCount = item.StudentsCount!.Value,
                    SessionsCount = item.SessionsCount!.Value,
                    MakeUpSessions = item.MakeUpSessions ?? 0,
                    Compensation = item.Compensation,
                    SemesterCode = teacher.SemesterCode,
                    NationalCode = teacher.NationalCode,
                    FirstName = teacher.FirstName,
                    LastName = teacher.LastName,
                    CreationDate = creationDate
                }).ToList();

                _context.Classes.AddRange(classRecords);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return StatusCode(StatusCodes.Status201Created, new
                {
                    message = "Classes created successfully.",
                    teacherId = teacher.PersonalCode,
                    classIds = classRecords.Select(c => c.Id).ToArray(),
                    classes = classRecords.Select(c => new
                    {
                        id = c.Id,
                        courseId = c.CourseId,
                        groupCode = c.GroupCode,
                        section = c.Section,
                        studentsCount = c.StudentsCount,
                        sessionsCount = c.SessionsCount,
                        semesterCode = c.SemesterCode,
                        makeUpSessions = c.MakeUpSessions,
                        compensation = c.Compensation
                    })
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        //

        // GET: api/ClassesApi

        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? expand,
            [FromQuery] string? search,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 50)
        {
            // Prevent excessively large page sizes
            if (pageSize > 100) pageSize = 100;
            if (page < 1) page = 1;

            IQueryable<Class> query = _context.Classes;

            bool includeCourse = false;
            bool includeTeacher = false;
            bool includeSection = false;
            bool includesemester = false;
            bool includegroup = false;

            if (!string.IsNullOrWhiteSpace(expand))
            {
                var expands = expand
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => x.ToLower());

                includeCourse = expands.Contains("course") || expands.Contains("all");
                includeTeacher = expands.Contains("teacher") || expands.Contains("all");
                includeSection = expands.Contains("section") || expands.Contains("all");
                includesemester = expands.Contains("semester") || expands.Contains("all");
                includegroup = expands.Contains("group") || expands.Contains("all");
            }

            if (includeCourse)
                query = query.Include(c => c.Course);

            if (includeTeacher)
                query = query.Include(c => c.Teacher);

            if (includeSection)
                query = query.Include(c => c.SectionNavigation);

            if (includesemester)
                query = query.Include(c => c.SemesterCodeNavigation);

            if (includegroup)
                query = query.Include(c => c.GroupCodeNavigation);

            // --- SEARCH LOGIC ---
            if (!string.IsNullOrWhiteSpace(search))
            {
                var searchTerm = search.Trim().ToLower();
                query = query.Where(c =>
                    (c.TempCourse != null && c.TempCourse.ToLower().Contains(searchTerm)) ||
                    (c.CourseId.HasValue && c.CourseId.Value.ToString().Contains(searchTerm)) ||
                    (c.Section.HasValue && c.Section.Value.ToString().Contains(searchTerm)) ||
                    (c.TeacherId != null && c.TeacherId.ToLower().Contains(searchTerm)) ||
                    (c.GroupCode.HasValue && c.GroupCode.Value.ToString().Contains(searchTerm))
                );
            }

            // --- PAGINATION LOGIC ---
            var totalCount = await query.CountAsync();

            var result = await query
                 .Skip((page - 1) * pageSize)
                 .Take(pageSize)
                 .Select(c => new
                 {
                     c.Id,
                     c.NationalCode,
                     c.CourseId,
                     c.TeacherId,
                     c.Section,
                     c.StudentsCount,
                     c.SessionsCount,
                     c.GroupCode,
                     c.SemesterCode,
                     c.PresentationCode,
                     c.MakeUpSessions,

                     Course = includeCourse && c.Course != null
                         ? new
                         {
                             c.Course.CourseId,
                             c.Course.CourseName,
                             c.Course.Theoretical,
                             c.Course.Practical,
                             c.Course.CreditsCoefficients
                         }
                         : null,

                     Teacher = includeTeacher && c.Teacher != null
                         ? new
                         {
                             c.Teacher.Id,
                             c.Teacher.PersonalCode,
                             c.Teacher.FirstName,
                             c.Teacher.LastName,
                             c.Teacher.AccountNumber,
                             c.Teacher.InsuranceNumber,
                             c.Teacher.NationalCode,
                             c.Teacher.Grade,
                             c.Teacher.Ranking
                         }
                         : null,

                     SectionInfo = includeSection && c.SectionNavigation != null
                         ? new
                         {
                             c.SectionNavigation.Id,
                             c.SectionNavigation.Section1
                         }
                         : null,
                     Group = includegroup && c.GroupCodeNavigation != null
                         ? new
                         {
                             c.GroupCodeNavigation.Id,
                             c.GroupCodeNavigation.GroupName,
                         }
                         : null
                 })
                 .ToListAsync();

            return Ok(new PagedResult<object>(result.Cast<object>().ToList(), totalCount, page, pageSize));
        }

        //To search: GET /api/ClassesApi? search = ریاضی & page = 1 & pageSize = 50

        //To go to page 2: GET /api/ClassesApi? page = 2 & pageSize = 50

        //To combine: GET /api/ClassesApi? search = معارف & expand = fee & page = 2 & pageSize = 5


        // GET: api/ClassesApi/14
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id, [FromQuery] string? expand)
        {
            IQueryable<Class> query = _context.Classes;

            bool includeCourse = false;
            bool includeTeacher = false;
            bool includeSection = false;
            bool includesemester = false;
            bool includegroup = false;




            if (!string.IsNullOrWhiteSpace(expand))
            {
                var expands = expand
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => x.ToLower());

                includeCourse = expands.Contains("courseid") || expands.Contains("all");
                includeTeacher = expands.Contains("teacherid") || expands.Contains("all");
                includeSection = expands.Contains("section") || expands.Contains("all");
                includesemester = expands.Contains("semester") || expands.Contains("all");
                includegroup = expands.Contains("group") || expands.Contains("all");


            }


            if (includeCourse)
                query = query.Include(c => c.Course);

            if (includeTeacher)
                query = query.Include(c => c.Teacher);

            if (includeSection)
                query = query.Include(c => c.SectionNavigation);

            if (includesemester)
                query = query.Include(c => c.SemesterCodeNavigation);

            if (includegroup)
                query = query.Include(c => c.GroupCodeNavigation);



            var classResult = await query
                .Where(c => c.Id == id)
                .Select(c => new
                {
                    c.Id,
                    c.NationalCode,
                    c.CourseId,
                    c.TeacherId,
                    c.Section,
                    c.StudentsCount,
                    c.SessionsCount,
                    c.GroupCode,
                    c.SemesterCode,
                    c.PresentationCode,
                    c.MakeUpSessions,



                    Course = includeCourse && c.Course != null
                        ? new
                        {

                            c.Course.CourseId,
                            c.Course.CourseName,
                            c.Course.Theoretical,
                            c.Course.Practical,
                            c.Course.CreditsCoefficients
                        }
                        : null,


                    Teacher = includeTeacher && c.Teacher != null
                        ? new
                        {
                            c.Teacher.Id,
                            c.Teacher.PersonalCode,
                            c.Teacher.FirstName,
                            c.Teacher.LastName,
                            c.Teacher.AccountNumber,
                            c.Teacher.InsuranceNumber,
                            c.Teacher.NationalCode,
                            c.Teacher.Grade,
                            c.Teacher.Ranking
                        }
                        : null,


                    SectionInfo = includeSection && c.SectionNavigation != null
                        ? new
                        {
                            c.SectionNavigation.Id,
                            c.SectionNavigation.Section1
                        }
                        : null,

                    Group = includegroup && c.GroupCodeNavigation != null
                         ? new
                         {
                             c.GroupCodeNavigation.Id,
                             c.GroupCodeNavigation.GroupName,

                         }
                         : null





                })
                .FirstOrDefaultAsync();


            if (classResult == null)
                return NotFound();


            return Ok(classResult);
        }
        //==========================
        //PATCH CODES//
        //==========================
        [HttpPatch("{Id}")]
        public async Task<IActionResult> UpdateClass(
        int Id,
        ClassChangeRequest request)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                // -------------------------------------------------
                // 0. Get the logged-in user's username from Session
                // -------------------------------------------------

                //var editorId = HttpContext.Session.GetString("Username");

                //if (string.IsNullOrEmpty(editorId))
                //{
                //    return Unauthorized("You must be logged in to edit a teacher.");
                //}

                // -------------------------------------------------
                // Find the existing class
                // -------------------------------------------------

                var Class = await _context.Classes
                    .FirstOrDefaultAsync(t => t.Id == Id);

                if (Class == null)
                {
                    return NotFound("Class not found.");
                }

                // -------------------------------------------------
                // 1. Save the CURRENT version into ClassesHistory
                // -------------------------------------------------

                var historyRecords = await _context.ClassesHistories
                    .Where(h => h.Id == Id)
                    .OrderBy(h => h.UpdateFlag)
                    .ToListAsync();

                // If there are already 3 history records,
                // delete the oldest one and shift the others.
                if (historyRecords.Count >= 3)
                {
                    var oldestRecord = historyRecords.First();

                    _context.ClassesHistories.Remove(oldestRecord);

                    foreach (var record in historyRecords
                        .Where(h => h.HistoryId != oldestRecord.HistoryId)
                        .OrderBy(h => h.UpdateFlag))
                    {
                        record.UpdateFlag--;
                    }
                }

                // Determine the new history flag
                var remainingHistoryCount = historyRecords.Count >= 3
                    ? 2
                    : historyRecords.Count;

                int newUpdateFlag = remainingHistoryCount + 1;

                // -------------------------------------------------
                // Create history from the CURRENT class
                // -------------------------------------------------

                var history = new ClassesHistory
                {
                    Id = Class.Id,
                    CourseId = Class.CourseId,
                    TeacherId = Class.TeacherId,
                    Section = Class.Section,
                    StudentsCount = Class.StudentsCount,
                    SessionsCount = Class.SessionsCount,
                    MakeUpSessions = Class.MakeUpSessions,
                    CreationDate = DateOnly.FromDateTime(DateTime.Now),
                    UpdateFlag = newUpdateFlag

                    // The logged-in user who made the change
                    //EditorName = editorId
                };

                _context.ClassesHistories.Add(history);

                // -------------------------------------------------
                // 2. Modify ONLY the fields supplied by the client
                // -------------------------------------------------

                if (request.Section.HasValue)
                    Class.Section = request.Section;

                if (request.StudentsCount.HasValue)
                    Class.StudentsCount = request.StudentsCount;

                if (request.SessionsCount.HasValue)
                    Class.SessionsCount = request.SessionsCount;

                if (request.MakeUpSessions.HasValue)
                    Class.MakeUpSessions = request.MakeUpSessions;


                // PersonalCode is NEVER modified.
                // Id is NEVER modified.

                // -------------------------------------------------
                // 3. Save history + teacher update
                // -------------------------------------------------

                await _context.SaveChangesAsync();

                // -------------------------------------------------
                // 4. Commit transaction
                // -------------------------------------------------

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Class updated successfully.",
                    Id = Class.Id,
                    historyUpdateFlag = history.UpdateFlag,
                    editorId = history.EditorName
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                return StatusCode(500, new
                {
                    exception = ex.GetType().FullName,
                    message = ex.Message,
                    innerException = ex.InnerException?.GetType().FullName,
                    innerMessage = ex.InnerException?.Message,
                    fullException = ex.ToString()
                });
            }
        }
    }
}
