using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Requests.Comments;

public class CreateCommentRequest
{
    [Required]
    [StringLength(10000, ErrorMessage = "Комментарий не должен превышать 10000 символов.")]
    [ValidText]
    public string Text { get; set; } = string.Empty;
}
