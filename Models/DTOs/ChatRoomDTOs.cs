namespace MessengerServer.Models.DTOs
{
    public class ChatRoomWithParticipants
    {
        public int ChatRoomId { get; set; }
        public string RoomName { get; set; } = string.Empty;
        public bool IsGroup { get; set; }
        public int OwnerUserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<ParticipantDto> Participants { get; set; } = new();
        public MessageDto? LastMessage { get; set; }
    }

    public class ParticipantDto
    {
        public int UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }

    public class MessageDto
    {
        public int MessageId { get; set; }
        public string Content { get; set; } = string.Empty;
        public DateTime SentAt { get; set; }
        public string SenderName { get; set; } = string.Empty;
    }
}
