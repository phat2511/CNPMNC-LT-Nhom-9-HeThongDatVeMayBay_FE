using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using AirCloud.Pages.Services;

namespace AirCloud.Controllers.Api
{
    [ApiController]
    [Route("api/support")] 
    public class SupportApiController : ControllerBase
    {
        private readonly AirCloudContext _db;
        private readonly INotificationService _noti;
        private readonly IActivityService _act;
        private readonly IHubContext<SupportHub> _hub;
        public SupportApiController(AirCloudContext db, INotificationService noti, IActivityService act, IHubContext<SupportHub> hub)
        { _db = db; _noti = noti; _act = act; _hub = hub; }

        // gợi ý tự động phản hồi dựa trên từ khóa mẫu trong CustomerSupportAuto
        [HttpGet("auto")] 
        [AllowAnonymous]
        public async Task<IActionResult> AutoSuggest([FromQuery] string q)
        {
            var query = (q ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(query)) return Ok(new { ok = true, suggestions = Array.Empty<object>() });

            var autos = await _db.CustomerSupportAutos
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();

            // match đơn giản: keyword có trong câu hỏi (case-insensitive)
            var matches = autos
                .Where(a => !string.IsNullOrWhiteSpace(a.Keyword) &&
                            query.Contains(a.Keyword!, StringComparison.OrdinalIgnoreCase))
                .Select(a => new { a.AutoResponseId, a.Keyword, a.ResponseText })
                .Take(5)
                .ToList();

            // nếu không khớp chính xác, thử tách từ (fuzzy nhẹ)
            if (matches.Count == 0)
            {
                var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                matches = autos
                    .Where(a => tokens.Any(t => (a.Keyword ?? string.Empty).Contains(t, StringComparison.OrdinalIgnoreCase)))
                    .Select(a => new { a.AutoResponseId, a.Keyword, a.ResponseText })
                    .Take(5)
                    .ToList();
            }

            return Ok(new { ok = true, suggestions = matches });
        }

        // tạo ticket thủ công từ người dùng
        [HttpPost("ticket")] 
        [Authorize]
        public async Task<IActionResult> CreateTicket([FromBody] CreateTicketRequest req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Content))
                return BadRequest(new { message = "Nội dung không được trống." });

            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var accountId)) return Unauthorized();

            var ticket = new SupportTicket
            {
                AccountId = accountId,
                Subject = string.IsNullOrWhiteSpace(req.Subject) ? "Hỗ trợ" : req.Subject!.Trim(),
                Content = req.Content.Trim(),
                Status = "Open",
                CreatedAt = DateTime.UtcNow
            };
            _db.SupportTickets.Add(ticket);
            await _db.SaveChangesAsync();
            var firstMsg = new TicketMessage
            {
                TicketId = ticket.TicketId,
                AccountId = accountId,
                MessageContent = ticket.Content ?? string.Empty,
                SentAt = DateTime.UtcNow,
                IsStaffReply = false,
                SenderRole = "User"
            };
            _db.TicketMessages.Add(firstMsg);
            await _db.SaveChangesAsync();
            // notify admin + activity
            var username = User.FindFirstValue(ClaimTypes.Name) ?? $"user:{accountId}";
            _act.Log(username, "Tạo yêu cầu hỗ trợ", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Yêu cầu hỗ trợ mới", $"{username}: {System.Net.WebUtility.HtmlEncode(ticket.Content)}", "Support");
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventTicketNew, new { ticketId = ticket.TicketId, subject = ticket.Subject, content = ticket.Content, status = ticket.Status, createdAt = ticket.CreatedAt });
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventMessageNew, new { firstMsg.MessageId, firstMsg.TicketId, firstMsg.AccountId, firstMsg.MessageContent, firstMsg.SentAt, firstMsg.IsStaffReply, firstMsg.SenderRole });
            await _hub.Clients.Group(SupportHub.TicketGroup(ticket.TicketId)).SendAsync(SupportHub.EventMessageNew, new { firstMsg.MessageId, firstMsg.TicketId, firstMsg.AccountId, firstMsg.MessageContent, firstMsg.SentAt, firstMsg.IsStaffReply, firstMsg.SenderRole });
            return Ok(new { ok = true, ticketId = ticket.TicketId });
        }

        // danh sách ticket của chính người dùng
        [HttpGet("my")] 
        [Authorize]
        public async Task<IActionResult> MyTickets()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var accountId)) return Unauthorized();

            var items = await _db.SupportTickets
                .Where(t => t.AccountId == accountId)
                .OrderByDescending(t => t.CreatedAt)
                .Take(50)
                .Select(t => new { t.TicketId, t.Subject, t.Content, t.Status, t.CreatedAt })
                .ToListAsync();

            return Ok(new { ok = true, items });
        }

        public class CreateTicketRequest
        {
            public string? Subject { get; set; }
            public string Content { get; set; } = string.Empty;
        }

        // endpoint hợp nhất: hỏi -> auto nếu khớp, không thì tạo ticket
        public class AskRequest { public string Content { get; set; } = string.Empty; }

        [HttpPost("ask")]
        [Authorize]
        public async Task<IActionResult> Ask([FromBody] AskRequest req)
        {
            var content = (req?.Content ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(content)) return BadRequest(new { message = "Nội dung không được trống." });

            // 1) thử tìm auto
            var autos = await _db.CustomerSupportAutos.OrderByDescending(a => a.CreatedAt).ToListAsync();
            var match = autos.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a.Keyword) &&
                                                  content.Contains(a.Keyword!, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                var tokens = content.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                match = autos.FirstOrDefault(a => tokens.Any(t => (a.Keyword ?? string.Empty).Contains(t, StringComparison.OrdinalIgnoreCase)));
            }
            if (match != null)
            {
                var username = User.FindFirstValue(ClaimTypes.Name) ?? "user";
                _act.Log(username, $"Nhận trả lời tự động: {match.Keyword}", HttpContext.Connection.RemoteIpAddress?.ToString());
                return Ok(new { ok = true, mode = "auto", reply = match.ResponseText });
            }

            // 2) không có auto -> tạo ticket
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var accountId)) return Unauthorized();
            var ticket = new SupportTicket
            {
                AccountId = accountId,
                Subject = "Hỗ trợ",
                Content = content,
                Status = "Open",
                CreatedAt = DateTime.UtcNow
            };
            _db.SupportTickets.Add(ticket);
            await _db.SaveChangesAsync();
            // create first message from user's question
            var firstMsg = new TicketMessage
            {
                TicketId = ticket.TicketId,
                AccountId = accountId,
                MessageContent = content,
                SentAt = DateTime.UtcNow,
                IsStaffReply = false,
                SenderRole = "User"
            };
            _db.TicketMessages.Add(firstMsg);
            await _db.SaveChangesAsync();

            var un = User.FindFirstValue(ClaimTypes.Name) ?? $"user:{accountId}";
            _act.Log(un, "Tạo ticket hỗ trợ qua chat", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Yêu cầu hỗ trợ mới", $"{un}: {System.Net.WebUtility.HtmlEncode(content)}", "Support");
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventTicketNew, new { ticketId = ticket.TicketId, subject = ticket.Subject, content = ticket.Content, status = ticket.Status, createdAt = ticket.CreatedAt });
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventMessageNew, new { firstMsg.MessageId, firstMsg.TicketId, firstMsg.AccountId, firstMsg.MessageContent, firstMsg.SentAt, firstMsg.IsStaffReply, firstMsg.SenderRole });
            await _hub.Clients.Group(SupportHub.TicketGroup(ticket.TicketId)).SendAsync(SupportHub.EventMessageNew, new { firstMsg.MessageId, firstMsg.TicketId, firstMsg.AccountId, firstMsg.MessageContent, firstMsg.SentAt, firstMsg.IsStaffReply, firstMsg.SenderRole });
            return Ok(new { ok = true, mode = "human", ticketId = ticket.TicketId });
        }

        // lấy danh sách tin nhắn theo ticket (user chỉ xem ticket của mình, admin xem tất cả)
        [HttpGet("tickets/{id}/messages")]
        [Authorize]
        public async Task<IActionResult> GetMessages(int id)
        {
            var ticket = await _db.SupportTickets.FirstOrDefaultAsync(t => t.TicketId == id);
            if (ticket == null) return NotFound();

            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isAdmin = User.IsInRole("Admin");
            if (!isAdmin)
            {
                if (!int.TryParse(idStr, out var accountId)) return Unauthorized();
                if (ticket.AccountId != accountId) return Forbid();
            }

            var items = await _db.TicketMessages
                .Where(m => m.TicketId == id)
                .OrderBy(m => m.SentAt)
                .Select(m => new {
                    m.MessageId,
                    m.TicketId,
                    m.AccountId,
                    m.MessageContent,
                    m.SentAt,
                    m.IsStaffReply,
                    m.SenderRole
                })
                .ToListAsync();

            return Ok(new { ok = true, items });
        }

        public class MessageRequest { public string Content { get; set; } = string.Empty; }

        // người dùng gửi tin nhắn vào ticket của mình
        [HttpPost("tickets/{id}/messages")]
        [Authorize]
        public async Task<IActionResult> SendMessage(int id, [FromBody] MessageRequest req)
        {
            var content = (req?.Content ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(content)) return BadRequest(new { message = "Nội dung không được trống." });

            var ticket = await _db.SupportTickets.FirstOrDefaultAsync(t => t.TicketId == id);
            if (ticket == null) return NotFound();

            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var accountId)) return Unauthorized();
            if (ticket.AccountId != accountId) return Forbid();

            var msg = new TicketMessage
            {
                TicketId = id,
                AccountId = accountId,
                MessageContent = content,
                SentAt = DateTime.UtcNow,
                IsStaffReply = false,
                SenderRole = "User"
            };
            _db.TicketMessages.Add(msg);
            await _db.SaveChangesAsync();

            var username = User.FindFirstValue(ClaimTypes.Name) ?? $"user:{accountId}";
            _act.Log(username, $"Gửi tin nhắn ticket #{id}", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Tin nhắn hỗ trợ mới", $"{username}: {System.Net.WebUtility.HtmlEncode(content)}", "Support");

            await _hub.Clients.Group(SupportHub.TicketGroup(id)).SendAsync(SupportHub.EventMessageNew, new {
                msg.MessageId, msg.TicketId, msg.AccountId, msg.MessageContent, msg.SentAt, msg.IsStaffReply, msg.SenderRole
            });
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventMessageNew, new {
                msg.MessageId, msg.TicketId, msg.AccountId, msg.MessageContent, msg.SentAt, msg.IsStaffReply, msg.SenderRole
            });
            return Ok(new { ok = true, messageId = msg.MessageId });
        }

        // nhân viên phản hồi (Admin)
        [HttpPost("tickets/{id}/reply")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> StaffReply(int id, [FromBody] MessageRequest req)
        {
            var content = (req?.Content ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(content)) return BadRequest(new { message = "Nội dung không được trống." });

            var ticket = await _db.SupportTickets.FirstOrDefaultAsync(t => t.TicketId == id);
            if (ticket == null) return NotFound();

            var adminName = User.FindFirstValue(ClaimTypes.Name) ?? "admin";

            var msg = new TicketMessage
            {
                TicketId = id,
                AccountId = null,
                MessageContent = content,
                SentAt = DateTime.UtcNow,
                IsStaffReply = true,
                SenderRole = "Admin"
            };
            _db.TicketMessages.Add(msg);
            await _db.SaveChangesAsync();

            _act.Log(adminName, $"Phản hồi ticket #{id}", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Phản hồi hỗ trợ", $"Admin: {System.Net.WebUtility.HtmlEncode(content)}", "Support");

            await _hub.Clients.Group(SupportHub.TicketGroup(id)).SendAsync(SupportHub.EventMessageNew, new {
                msg.MessageId, msg.TicketId, msg.AccountId, msg.MessageContent, msg.SentAt, msg.IsStaffReply, msg.SenderRole
            });
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventMessageNew, new {
                msg.MessageId, msg.TicketId, msg.AccountId, msg.MessageContent, msg.SentAt, msg.IsStaffReply, msg.SenderRole
            });
            return Ok(new { ok = true, messageId = msg.MessageId });
        }

        // ADMIN: danh sách tickets với preview
        [HttpGet("tickets")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ListTickets([FromQuery] string? status = "open", [FromQuery] int take = 50)
        {
            var q = _db.SupportTickets.AsQueryable();
            var st = (status ?? "open").ToLowerInvariant();
            if (st == "open")
                q = q.Where(t => t.Status != "Closed");
            else if (st == "pending")
                q = q.Where(t => t.Status != "Closed" && !t.TicketMessages.Any(m => m.IsStaffReply == true));
            else if (st == "closed")
                q = q.Where(t => t.Status == "Closed");
            // else 'all' -> no extra filter
            var items = await q
                .OrderByDescending(t => t.CreatedAt)
                .Take(Math.Clamp(take, 1, 200))
                .Select(t => new {
                    t.TicketId,
                    t.Subject,
                    t.Content,
                    t.Status,
                    t.CreatedAt,
                    LastMessageAt = t.TicketMessages.OrderByDescending(m => m.SentAt).Select(m => m.SentAt).FirstOrDefault(),
                    LastMessage = t.TicketMessages.OrderByDescending(m => m.SentAt).Select(m => m.MessageContent).FirstOrDefault(),
                    UserName = t.Account != null ? t.Account.FullName : "User",
                    HasStaffReply = t.TicketMessages.Any(m => m.IsStaffReply == true)
                })
                .ToListAsync();
            return Ok(new { ok = true, items });
        }

        // ADMIN: summary counters
        [HttpGet("summary")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Summary()
        {
            var total = await _db.SupportTickets.CountAsync();
            var active = await _db.SupportTickets.CountAsync(t => t.Status != "Closed");
            // pending: ticket open and no staff reply yet
            var pending = await _db.SupportTickets.CountAsync(t => t.Status != "Closed" && !t.TicketMessages.Any(m => m.IsStaffReply == true));
            decimal averageRating = 0m; // placeholder
            return Ok(new { ok = true, total, active, pending, averageRating });
        }

        // ADMIN: ticket info with user details and recent booking codes
        [HttpGet("tickets/{id}/info")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> TicketInfo(int id)
        {
            var t = await _db.SupportTickets.Include(x => x.Account).FirstOrDefaultAsync(x => x.TicketId == id);
            if (t == null) return NotFound();
            var acc = t.Account;
            var bookings = await _db.Bookings
                .Where(b => b.AccountId == acc!.AccountId)
                .OrderByDescending(b => b.CreatedAt)
                .Take(5)
                .Select(b => new { b.BookingId, Code = b.BookingCode, b.CreatedAt })
                .ToListAsync();
            return Ok(new
            {
                ok = true,
                ticket = new { t.TicketId, t.Subject, t.Status, t.CreatedAt },
                user = acc == null ? null : new { acc.AccountId, acc.FullName, acc.Email, acc.Phone },
                bookings
            });
        }

        // ADMIN: đóng ticket
        [HttpPost("tickets/{id}/close")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CloseTicket(int id)
        {
            var t = await _db.SupportTickets.FirstOrDefaultAsync(x => x.TicketId == id);
            if (t == null) return NotFound();
            t.Status = "Closed";
            await _db.SaveChangesAsync();
            return Ok(new { ok = true });
        }

        // ADMIN: danh sách admin để chuyển ticket
        [HttpGet("admins")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ListAdmins()
        {
            var items = await _db.Accounts
                .Where(a => a.RoleId == 2 && a.IsLocked != true)
                .OrderBy(a => a.FullName)
                .Select(a => new { a.AccountId, name = a.FullName, a.Email })
                .ToListAsync();
            return Ok(new { ok = true, items });
        }

        public class TransferRequest { public int ToAdminId { get; set; } }

        // ADMIN: chuyển ticket cho admin khác (ghi nhận bằng system message, broadcast sự kiện)
        [HttpPost("tickets/{id}/transfer")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> TransferTicket(int id, [FromBody] TransferRequest req)
        {
            var t = await _db.SupportTickets.FirstOrDefaultAsync(x => x.TicketId == id);
            if (t == null) return NotFound();
            var to = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == req.ToAdminId && a.RoleId == 2);
            if (to == null) return BadRequest(new { message = "Admin đích không hợp lệ." });

            var by = User.FindFirstValue(ClaimTypes.Name) ?? "admin";
            var content = $"[System] Ticket được chuyển cho {to.FullName} ({to.AccountId}) bởi {by}.";
            var msg = new TicketMessage
            {
                TicketId = id,
                AccountId = null,
                MessageContent = content,
                SentAt = DateTime.UtcNow,
                IsStaffReply = true,
                SenderRole = "System"
            };
            _db.TicketMessages.Add(msg);
            await _db.SaveChangesAsync();

            _act.Log(by, $"Chuyển ticket #{id} cho {to.FullName}", HttpContext.Connection.RemoteIpAddress?.ToString());
            await _hub.Clients.Group(SupportHub.TicketGroup(id)).SendAsync(SupportHub.EventMessageNew, new { msg.MessageId, msg.TicketId, msg.AccountId, msg.MessageContent, msg.SentAt, msg.IsStaffReply, msg.SenderRole });
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventMessageNew, new { msg.MessageId, msg.TicketId, msg.AccountId, msg.MessageContent, msg.SentAt, msg.IsStaffReply, msg.SenderRole });
            return Ok(new { ok = true });
        }

        public class AdminCreateTicketRequest { public int? AccountId { get; set; } public string? AccountUsername { get; set; } public string? Subject { get; set; } public string? Content { get; set; } }

        // ADMIN: tạo ticket (phòng chat) thủ công
        [HttpPost("tickets/admin-create")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AdminCreateTicket([FromBody] AdminCreateTicketRequest req)
        {
            var subject = string.IsNullOrWhiteSpace(req.Subject) ? "Hỗ trợ" : req.Subject!.Trim();
            int? accountId = req.AccountId;
            if ((!accountId.HasValue || accountId.Value <= 0) && !string.IsNullOrWhiteSpace(req.AccountUsername))
            {
                var uname = req.AccountUsername.Trim();
                var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.Username == uname);
                accountId = acc?.AccountId;
            }
            var t = new SupportTicket
            {
                AccountId = accountId,
                Subject = subject,
                Content = req.Content,
                Status = "Open",
                CreatedAt = DateTime.UtcNow
            };
            _db.SupportTickets.Add(t);
            await _db.SaveChangesAsync();

            // nếu có nội dung ban đầu, tạo như admin reply đầu tiên
            if (!string.IsNullOrWhiteSpace(req.Content))
            {
                var msg = new TicketMessage
                {
                    TicketId = t.TicketId,
                    AccountId = null,
                    MessageContent = req.Content!.Trim(),
                    SentAt = DateTime.UtcNow,
                    IsStaffReply = true,
                    SenderRole = "Admin"
                };
                _db.TicketMessages.Add(msg);
                await _db.SaveChangesAsync();
                await _hub.Clients.Group(SupportHub.TicketGroup(t.TicketId)).SendAsync(SupportHub.EventMessageNew, new { msg.MessageId, msg.TicketId, msg.AccountId, msg.MessageContent, msg.SentAt, msg.IsStaffReply, msg.SenderRole });
            }

            var adminName = User.FindFirstValue(ClaimTypes.Name) ?? "admin";
            _act.Log(adminName, $"Tạo ticket thủ công #{t.TicketId}", HttpContext.Connection.RemoteIpAddress?.ToString());
            await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync(SupportHub.EventTicketNew, new { ticketId = t.TicketId, subject = t.Subject, content = t.Content, status = t.Status, createdAt = t.CreatedAt });
            return Ok(new { ok = true, ticketId = t.TicketId });
        }
    }
}
