using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Threading.Tasks;

namespace AirCloud.Hubs
{
    [Authorize]
    public class SupportHub : Hub
    {
        public const string AdminsGroup = "admins";
        public const string EventTicketNew = "ticket:new";
        public const string EventMessageNew = "message:new";
        public const string EventTyping = "typing";
        public const string EventSeen = "seen";

        public override Task OnConnectedAsync()
        {
            return base.OnConnectedAsync();
        }

        public Task JoinTicketGroup(int ticketId)
        {
            return Groups.AddToGroupAsync(Context.ConnectionId, TicketGroup(ticketId));
        }

        public Task LeaveTicketGroup(int ticketId)
        {
            return Groups.RemoveFromGroupAsync(Context.ConnectionId, TicketGroup(ticketId));
        }

        public static string TicketGroup(int id) => $"ticket:{id}";

        [Authorize(Roles = "Admin")]
        public Task JoinAdmins()
        {
            return Groups.AddToGroupAsync(Context.ConnectionId, AdminsGroup);
        }

        // broadcast typing status within a ticket group
        public Task Typing(int ticketId, string senderRole, bool isTyping)
        {
            return Clients.Group(TicketGroup(ticketId)).SendAsync(EventTyping, new { ticketId, senderRole, isTyping });
        }

        // broadcast seen status (e.g., lastMessageId has been seen)
        public Task Seen(int ticketId, string senderRole, int lastMessageId)
        {
            return Clients.Group(TicketGroup(ticketId)).SendAsync(EventSeen, new { ticketId, senderRole, lastMessageId });
        }
    }
}
