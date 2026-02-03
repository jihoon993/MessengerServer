using MessengerServer.Models;
using Microsoft.EntityFrameworkCore;

namespace MessengerServer.Repositories
{
    public class MessageRepository : Repository<Message>, IMessageRepository
    {
        public MessageRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<IEnumerable<Message>> GetChatRoomMessagesAsync(int chatRoomId)
        {
            return await _dbSet
                .Where(m => m.ChatRoomId == chatRoomId)
                .Include(m => m.Sender)
                .Include(m => m.Images)
                .OrderBy(m => m.SentAt)
                .ToListAsync();
        }

        public async Task<IEnumerable<Message>> GetUnreadMessagesAsync(int userId)
        {
            return await _dbSet
                .Where(m => !m.IsRead && m.ChatRoom!.Participants.Any(p => p.UserId == userId))
                .Include(m => m.Sender)
                .Include(m => m.ChatRoom)
                .OrderBy(m => m.SentAt)
                .ToListAsync();
        }

        public async Task MarkMessageAsReadAsync(int messageId)
        {
            var message = await GetByIdAsync(messageId);
            if (message != null)
            {
                message.IsRead = true;
                await UpdateAsync(message);
            }
        }

        public async Task<IEnumerable<Message>> GetMessagesBySenderAsync(int senderId)
        {
            return await _dbSet
                .Where(m => m.SenderUserId == senderId)
                .Include(m => m.ChatRoom)
                .Include(m => m.Images)
                .OrderByDescending(m => m.SentAt)
                .ToListAsync();
        }
    }
}
