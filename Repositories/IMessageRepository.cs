using MessengerServer.Models;

namespace MessengerServer.Repositories
{
    public interface IMessageRepository : IRepository<Message>
    {
        Task<IEnumerable<Message>> GetChatRoomMessagesAsync(int chatRoomId);
        Task<IEnumerable<Message>> GetUnreadMessagesAsync(int userId);
        Task MarkMessageAsReadAsync(int messageId);
        Task<IEnumerable<Message>> GetMessagesBySenderAsync(int senderId);
    }
}
