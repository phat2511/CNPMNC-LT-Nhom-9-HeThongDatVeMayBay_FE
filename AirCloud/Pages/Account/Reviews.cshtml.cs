using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AirCloud.Data;
using AirCloud.Services;
using AirCloud.Pages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Account
{
    [Authorize]
    public class ReviewsModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly ISupportService _support;
        public ReviewsModel(AirCloudContext db, ISupportService support)
        { _db = db; _support = support; }

        public List<BookingItem> Items { get; set; } = new();

        public class BookingItem
        {
            public int BookingId { get; set; }
            public string BookingCode { get; set; } = string.Empty;
            public decimal Amount { get; set; }
            public DateTime CreatedAt { get; set; }
            public int? ReviewId { get; set; }
            public int Rating { get; set; }
            public string Title { get; set; } = string.Empty;
        }

        public async Task OnGetAsync()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var accountId)) return;

            // Completed bookings of current user, include existing review if any
            var bookings = await _db.Bookings
                .Where(b => b.AccountId == accountId && b.BookingStatus == "Completed")
                .OrderByDescending(b => b.CreatedAt)
                .Take(50)
                .Select(b => new { b.BookingId, b.BookingCode, b.TotalAmount, b.CreatedAt })
                .ToListAsync();

            var bookingIds = bookings.Select(b => b.BookingId).ToList();
            var reviews = await _db.Reviews
                .Where(r => r.AccountId == accountId && r.TargetType == "Booking" && r.TargetId != null && bookingIds.Contains(r.TargetId.Value))
                .ToListAsync();
            var map = reviews.ToDictionary(r => r.TargetId!.Value, r => r);

            Items = bookings.Select(b => new BookingItem
            {
                BookingId = b.BookingId,
                BookingCode = b.BookingCode ?? "N/A",
                Amount = b.TotalAmount,
                CreatedAt = b.CreatedAt ?? DateTime.UtcNow,
                ReviewId = map.TryGetValue(b.BookingId, out var r) ? r.ReviewId : (int?)null,
                Rating = map.TryGetValue(b.BookingId, out r) ? r.Rating : 0,
                Title = map.TryGetValue(b.BookingId, out r) ? (r.Title ?? string.Empty) : string.Empty
            }).ToList();
        }

        public class CreateReviewForm
        {
            public int BookingId { get; set; }
            public int Rating { get; set; }
            public string? Title { get; set; }
            public string? Content { get; set; }
        }

        public async Task<IActionResult> OnPostCreate(CreateReviewForm form)
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var accountId)) return Unauthorized();

            var review = new AirCloud.Models.Review
            {
                AccountId = accountId,
                TargetType = "Booking",
                TargetId = form.BookingId,
                Rating = (byte)Math.Clamp(form.Rating, 1, 5),
                Title = form.Title?.Trim(),
                Content = form.Content?.Trim()
            };

            await _support.CreateReviewAsync(review);
            return RedirectToPage();
        }
    }
}
