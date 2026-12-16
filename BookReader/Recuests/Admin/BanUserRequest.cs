using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Recuests.Admin
{
    public class BanUserRequest
    {
        [Required, MaxLength(1000)]
        [ValidText]
        public string Reason { get; set; } = string.Empty;
    }
}
