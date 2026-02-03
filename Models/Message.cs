using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MessengerServer.Models
{
    [Table("Messages")]
    public class Message
    {
        [Key]
        public int MessageId { get; set; }

        public int ChatRoomId { get; set; }

        public int SenderUserId { get; set; }

        [Required]
        [MaxLength(20)]
        public string MessageType { get; set; } = "Text";

        public string? Content { get; set; }

        public DateTime SentAt { get; set; } = DateTime.Now;

        public bool IsRead { get; set; } = false;

        [ForeignKey("ChatRoomId")]
        public ChatRoom? ChatRoom { get; set; }

        [ForeignKey("SenderUserId")]
        public User? Sender { get; set; }

        public ICollection<Image> Images { get; set; } = new List<Image>();
    }
}
