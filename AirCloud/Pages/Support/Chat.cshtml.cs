using System.Security.Claims;
using AirCloud.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Support
{
    [Authorize]
    public class ChatModel : PageModel
    {
        private readonly AirCloudContext _db;
        public ChatModel(AirCloudContext db) { _db = db; }

        public List<Item> MyTickets { get; set; } = new();

        public class Item
        {
            public int TicketId { get; set; }
            public string Subject { get; set; } = string.Empty;
            public string Content { get; set; } = string.Empty;
            public string Status { get; set; } = "Open";
            public DateTime? CreatedAt { get; set; }
        }

        public async Task OnGetAsync()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var accountId)) return;

            MyTickets = await _db.SupportTickets
                .Where(t => t.AccountId == accountId)
                .OrderByDescending(t => t.CreatedAt)
                .Take(20)
                .Select(t => new Item
                {
                    TicketId = t.TicketId,
                    Subject = t.Subject ?? "Hỗ trợ",
                    Content = t.Content ?? string.Empty,
                    Status = t.Status ?? "Open",
                    CreatedAt = t.CreatedAt
                })
                .ToListAsync();
        }
    }
}
