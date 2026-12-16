using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Requests.Users;

public class UpdateProfileRequest
{
    [Required]
    [StringLength(128, ErrorMessage = "Имя не должно превышать 128 символов.")]
    [ValidText]
    public string DisplayName { get; set; } = string.Empty;
}
