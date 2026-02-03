using MessengerServer.Models;
using Microsoft.EntityFrameworkCore;

namespace MessengerServer.Repositories
{
    public class ChatRoomRepository : Repository<ChatRoom>, IChatRoomRepository
    {
        public ChatRoomRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<IEnumerable<ChatRoom>> GetUserChatRoomsAsync(int userId)
        {
            return await _context.ChatRoomParticipants
                .Where(p => p.UserId == userId)
                .Include(p => p.ChatRoom)
                    .ThenInclude(c => c!.Owner)
                .Include(p => p.ChatRoom)
                    .ThenInclude(c => c!.Participants)
                        .ThenInclude(p => p.User)
                .Select(p => p.ChatRoom!)
                .Distinct()
                .ToListAsync();
        }

        public async Task<IEnumerable<ChatRoom>> GetGroupChatRoomsAsync()
        {
            return await _dbSet
                .Where(c => c.IsGroup)
                .Include(c => c.Owner)
                .Include(c => c.Participants)
                    .ThenInclude(p => p.User)
                .ToListAsync();
        }

        public async Task<ChatRoom?> GetChatRoomWithParticipantsAsync(int chatRoomId)
        {
            return await _dbSet
                .Include(c => c.Owner)
                .Include(c => c.Participants)
                    .ThenInclude(p => p.User)
                .FirstOrDefaultAsync(c => c.ChatRoomId == chatRoomId);
        }

        public async Task<ChatRoom?> GetPrivateChatRoomAsync(int userId1, int userId2)
        {
            return await _dbSet
                .Where(c => !c.IsGroup)
                .Include(c => c.Participants)
                    .ThenInclude(p => p.User)
                .Where(c => c.Participants.Any(p => p.UserId == userId1) &&
                           c.Participants.Any(p => p.UserId == userId2))
                .FirstOrDefaultAsync();
        }
    }
}
