using System.ComponentModel.DataAnnotations;

namespace AuthService.Models
{
    public class RefreshToken
    {
        public int Id { get; set; }
        [Required]
        public string UserId { get; set; }
        [Required]
        public string TokenHash { get; set; }
        [Required]
        public string DeviceId { get; set; }
        public DateTime IssuedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public bool IsRevoked { get; set; }
    }
}