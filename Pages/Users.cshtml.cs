using MessengerServer.Models;
using MessengerServer.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MessengerServer.Pages
{
    public class UsersModel : PageModel
    {
        private readonly IUserRepository _userRepository;

        public UsersModel(IUserRepository userRepository)
        {
            _userRepository = userRepository;
        }

        public IEnumerable<User> Users { get; set; } = new List<User>();

        [BindProperty]
        public User NewUser { get; set; } = new User();

        public async Task OnGetAsync()
        {
            Users = await _userRepository.GetAllAsync();
        }

        public async Task<IActionResult> OnPostCreateAsync()
        {
            if (!ModelState.IsValid)
            {
                Users = await _userRepository.GetAllAsync();
                return Page();
            }

            await _userRepository.AddAsync(NewUser);
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostDeleteAsync(int id)
        {
            await _userRepository.DeleteAsync(id);
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostUpdateStatusAsync(int userId, string status)
        {
            await _userRepository.UpdateUserStatusAsync(userId, status);
            return RedirectToPage();
        }
    }
}
