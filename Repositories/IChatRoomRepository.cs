using MessengerServer.Models;

namespace MessengerServer.Repositories
{
    public interface IChatRoomRepository : IRepository<ChatRoom>
    {
        Task<IEnumerable<ChatRoom>> GetUserChatRoomsAsync(int userId);
        Task<IEnumerable<ChatRoom>> GetGroupChatRoomsAsync();
        Task<ChatRoom?> GetChatRoomWithParticipantsAsync(int chatRoomId);
        Task<ChatRoom?> GetPrivateChatRoomAsync(int userId1, int userId2);
    }
}
