using System.ComponentModel.DataAnnotations;

namespace BookReader.Requests.Users;

public class UpdateProfileRequest
{
    [Required]
    [StringLength(128, ErrorMessage = "Имя не должно превышать 128 символов.")]
    public string DisplayName { get; set; } = string.Empty;
}
