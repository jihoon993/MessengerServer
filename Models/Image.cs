using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MessengerServer.Models
{
    [Table("Images")]
    public class Image
    {
        [Key]
        public int ImageId { get; set; }

        public int MessageId { get; set; }

        [Required]
        [MaxLength(255)]
        public string FileName { get; set; } = string.Empty;

        [Required]
        [MaxLength(500)]
        public string FilePath { get; set; } = string.Empty;

        public int FileSize { get; set; }

        [Required]
        [MaxLength(50)]
        public string ContentType { get; set; } = string.Empty;

        public DateTime UploadedAt { get; set; } = DateTime.Now;

        [ForeignKey("MessageId")]
        public Message? Message { get; set; }
    }
}
