using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Requests.Users;

public class ChangePasswordRequest
{
    [Required]
    [ValidText]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required]
    [MinLength(8)]
    [ValidText]
    public string NewPassword { get; set; } = string.Empty;
}
