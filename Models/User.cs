using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MessengerServer.Models
{
    [Table("Users")]
    public class User
    {
        [Key]
        public int UserId { get; set; }

        [Required]
        [MaxLength(50)]
        public string UserName { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? UserEmail { get; set; }

        [Required]
        [MaxLength(256)]
        public string UserPasswordHash { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public DateTime? LastLogin { get; set; }

        [MaxLength(20)]
        public string Status { get; set; } = "Offline";

        public ICollection<ChatRoom> OwnedChatRooms { get; set; } = new List<ChatRoom>();
        public ICollection<ChatRoomParticipant> Participations { get; set; } = new List<ChatRoomParticipant>();
        public ICollection<Message> Messages { get; set; } = new List<Message>();
    }
}
