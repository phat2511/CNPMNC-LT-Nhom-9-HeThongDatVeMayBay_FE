using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AirCloud.Pages.Support
{
    [Authorize]
    public class TicketChatModel : PageModel
    {
        [FromRoute]
        public int Id { get; set; }

        public int TicketId => Id;

        public void OnGet(int id)
        {
            Id = id;
        }
    }
}
