using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ExclelToSql.Models.DTO
{
    // This is the main request object that wraps the list of classes
    public class CreateClassesBatchRequest
    {
        [Required]
        public string TeacherId { get; set; } = null!;

        [Required]
        [MinLength(1, ErrorMessage = "At least one class is required.")]
        public List<ClassCreateDto> Classes { get; set; } = new List<ClassCreateDto>();
    }

    // This represents a single class item inside the batch
    public class ClassCreateDto
    {
        [Required]
        public int CourseId { get; set; }

        [Required]
        public int GroupCode { get; set; }

        [Required]
        public int Section { get; set; }

        [Required]
        public int? StudentsCount { get; set; }

        [Required]
        public int? SessionsCount { get; set; }

        // These are optional (nullable) based on the '?? 0' in your controller code
        public int? MakeUpSessions { get; set; }

        public bool Compensation { get; set; }
    }
}