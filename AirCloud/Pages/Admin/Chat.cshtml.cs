using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class ChatModel : PageModel
    {
        public int TotalChats { get; set; } = 0;
        public int ActiveChats { get; set; } = 0;
        public int PendingChats { get; set; } = 0;
        public decimal AverageRating { get; set; } = 0m;

        public void OnGet()
        {
            // Load chat data here
        }
    }
}