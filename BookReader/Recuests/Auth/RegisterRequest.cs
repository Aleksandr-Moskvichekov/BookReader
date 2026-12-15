using System.ComponentModel.DataAnnotations;

namespace BookReader.Recuests.Auth
{
    public class RegisterRequest
    {
        [Required, EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required, MinLength(6)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [StringLength(128, ErrorMessage = "Имя не должно превышать 128 символов.")]
        public string DisplayName { get; set; } = string.Empty;
    }
}
