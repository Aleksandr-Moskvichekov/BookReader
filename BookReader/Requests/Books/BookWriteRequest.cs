using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Requests.Books;

public class BookWriteRequest
{
    [Required]
    [StringLength(300)]
    [ValidText]
    public string Title { get; set; } = string.Empty;

    [Required]
    [ValidText]
    public string Description { get; set; } = string.Empty;

    [Range(1, 9999)]
    public int PublishYear { get; set; }

    public List<int> GenreIds { get; set; } = [];
}
