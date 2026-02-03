using MessengerServer.Models;

namespace MessengerServer.Repositories
{
    public interface IUserRepository : IRepository<User>
    {
        Task<User?> GetByEmailAsync(string email);
        Task<User?> GetByUserNameAsync(string userName);
        Task<IEnumerable<User>> GetOnlineUsersAsync();
        Task UpdateUserStatusAsync(int userId, string status);
        Task UpdateLastLoginAsync(int userId);
        Task UpdatePasswordAsync(int userId, string newPasswordHash);
    }
}
