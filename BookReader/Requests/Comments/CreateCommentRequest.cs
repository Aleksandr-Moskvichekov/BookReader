using System.ComponentModel.DataAnnotations;

namespace BookReader.Requests.Comments;

public class CreateCommentRequest
{
    [Required]
    [StringLength(10000, ErrorMessage = "Комментарий не должен превышать 10000 символов.")]
    public string Text { get; set; } = string.Empty;
}
