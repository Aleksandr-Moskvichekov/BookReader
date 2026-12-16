using System.ComponentModel.DataAnnotations;
using BookReader.Services;

namespace BookReader.Recuests.Admin
{
    public class ChangeUserRoleRequest
    {
        [Required]
        [ValidText]
        public string Role { get; set; } = string.Empty;
    }
}
