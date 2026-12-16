using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Recuests.Auth
{
    public class RegisterRequest
    {
        [Required, EmailAddress]
        [ValidText]
        public string Email { get; set; } = string.Empty;

        [Required, MinLength(8)]
        [ValidText]
        public string Password { get; set; } = string.Empty;

        [Required]
        [StringLength(128, ErrorMessage = "Имя не должно превышать 128 символов.")]
        [ValidText]
        public string DisplayName { get; set; } = string.Empty;
    }
}
