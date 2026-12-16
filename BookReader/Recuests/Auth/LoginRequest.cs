using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Recuests.Auth
{
    public class LoginRequest
    {
        [Required, EmailAddress]
        [ValidText]
        public string Email { get; set; } = string.Empty;

        [Required]
        [ValidText]
        public string Password { get; set; } = string.Empty;
    }
}
