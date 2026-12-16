using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Requests.Genres;

public class GenreWriteRequest
{
    [Required]
    [StringLength(100)]
    [ValidText]
    public string Name { get; set; } = string.Empty;
}
