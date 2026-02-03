using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MessengerServer.Models
{
    [Table("ChatRoomParticipants")]
    public class ChatRoomParticipant
    {
        [Key]
        public int ParticipantId { get; set; }

        public int ChatRoomId { get; set; }

        public int UserId { get; set; }

        public DateTime JoinedAt { get; set; } = DateTime.Now;

        [ForeignKey("ChatRoomId")]
        public ChatRoom? ChatRoom { get; set; }

        [ForeignKey("UserId")]
        public User? User { get; set; }
    }
}
