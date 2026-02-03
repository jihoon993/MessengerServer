using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MessengerServer.Models
{
    [Table("ChatRooms")]
    public class ChatRoom
    {
        [Key]
        public int ChatRoomId { get; set; }

        [Required]
        [MaxLength(100)]
        public string RoomName { get; set; } = string.Empty;

        public bool IsGroup { get; set; } = true;

        public int OwnerUserId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("OwnerUserId")]
        public User? Owner { get; set; }

        public ICollection<ChatRoomParticipant> Participants { get; set; } = new List<ChatRoomParticipant>();
        public ICollection<Message> Messages { get; set; } = new List<Message>();
    }
}
