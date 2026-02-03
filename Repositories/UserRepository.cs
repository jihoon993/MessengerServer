using MessengerServer.Models;
using Microsoft.EntityFrameworkCore;

namespace MessengerServer.Repositories
{
    public class UserRepository : Repository<User>, IUserRepository
    {
        public UserRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<User?> GetByEmailAsync(string email)
        {
            return await _dbSet.FirstOrDefaultAsync(u => u.UserEmail == email);
        }

        public async Task<User?> GetByUserNameAsync(string userName)
        {
            return await _dbSet.FirstOrDefaultAsync(u => u.UserName == userName);
        }

        public async Task<IEnumerable<User>> GetOnlineUsersAsync()
        {
            return await _dbSet.Where(u => u.Status == "Online").ToListAsync();
        }

        public async Task UpdateUserStatusAsync(int userId, string status)
        {
            var user = await GetByIdAsync(userId);
            if (user != null)
            {
                user.Status = status;
                await UpdateAsync(user);
            }
        }

        public async Task UpdateLastLoginAsync(int userId)
        {
            var user = await GetByIdAsync(userId);
            if (user != null)
            {
                user.LastLogin = DateTime.Now;
                await UpdateAsync(user);
            }
        }

        public async Task UpdatePasswordAsync(int userId, string newPasswordHash)
        {
            var user = await GetByIdAsync(userId);
            if (user != null)
            {
                user.UserPasswordHash = newPasswordHash;
                await UpdateAsync(user);
            }
        }
    }
}
