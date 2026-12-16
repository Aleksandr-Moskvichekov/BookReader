using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Recuests.Auth
{
    public class RefreshTokenRequest
    {
        [Required]
        [ValidText]
        public string RefreshToken { get; set; } = string.Empty;
    }
}