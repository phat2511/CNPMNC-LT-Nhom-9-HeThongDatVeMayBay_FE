using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AirCloud.Data;
using AirCloud.Services;
using AirCloud.Pages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class ReviewsModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly ISupportService _support;

        public ReviewsModel(AirCloudContext db, ISupportService support)
        { _db = db; _support = support; }

        public List<ReviewItem> Items { get; set; } = new();

        [BindProperty(SupportsGet = true)] public string? FilterStatus { get; set; }
        [BindProperty(SupportsGet = true)] public int? FilterRating { get; set; }
        [BindProperty(SupportsGet = true)] public string? FilterTargetType { get; set; }
        [BindProperty(SupportsGet = true)] public string? FilterKeyword { get; set; }

        public int StatsTotal { get; set; }
        public int StatsPending { get; set; }
        public int StatsApproved { get; set; }
        public int StatsRejected { get; set; }

        public string BadgeClass(string? status) => (status ?? string.Empty) switch
        {
            "Approved" => "success",
            "Rejected" => "secondary",
            "Pending" => "warning",
            _ => "light"
        };

        public async Task OnGet()
        {
            await LoadData();
        }

        private async Task LoadData()
        {
            var q = _db.Reviews.Include(r => r.Account).AsQueryable();
            if (!string.IsNullOrWhiteSpace(FilterStatus)) q = q.Where(r => r.Status == FilterStatus);
            if (FilterRating.HasValue) q = q.Where(r => r.Rating == FilterRating.Value);
            if (!string.IsNullOrWhiteSpace(FilterTargetType)) q = q.Where(r => r.TargetType == FilterTargetType);
            if (!string.IsNullOrWhiteSpace(FilterKeyword))
            {
                var k = FilterKeyword.Trim();
                q = q.Where(r => (r.Title ?? "").Contains(k) || (r.Content ?? "").Contains(k));
            }
            var list = await q.OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync();
            Items = list.Select(r => new ReviewItem
            {
                ReviewId = r.ReviewId,
                AccountId = r.AccountId,
                AccountName = r.Account?.FullName ?? r.AccountId.ToString(),
                TargetType = r.TargetType,
                TargetId = r.TargetId,
                Rating = r.Rating,
                Title = r.Title ?? string.Empty,
                Status = r.Status,
                CreatedAt = r.CreatedAt
            }).ToList();

            // Stats
            StatsTotal = await _db.Reviews.CountAsync();
            StatsPending = await _db.Reviews.CountAsync(r => r.Status == "Pending");
            StatsApproved = await _db.Reviews.CountAsync(r => r.Status == "Approved");
            StatsRejected = await _db.Reviews.CountAsync(r => r.Status == "Rejected");
        }

        public async Task<IActionResult> OnPostApprove(int id)
        {
            await _support.ApproveReviewAsync(id);
            return RedirectToPage(new { status = FilterStatus, rating = FilterRating, targetType = FilterTargetType, q = FilterKeyword });
        }
        public async Task<IActionResult> OnPostReject(int id)
        {
            await _support.RejectReviewAsync(id);
            return RedirectToPage(new { status = FilterStatus, rating = FilterRating, targetType = FilterTargetType, q = FilterKeyword });
        }
        public async Task<IActionResult> OnPostDelete(int id)
        {
            await _support.DeleteReviewAsync(id);
            return RedirectToPage(new { status = FilterStatus, rating = FilterRating, targetType = FilterTargetType, q = FilterKeyword });
        }

        public class ReviewItem
        {
            public int ReviewId { get; set; }
            public int AccountId { get; set; }
            public string AccountName { get; set; } = string.Empty;
            public string TargetType { get; set; } = string.Empty;
            public int? TargetId { get; set; }
            public int Rating { get; set; }
            public string Title { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public DateTime CreatedAt { get; set; }
        }
    }
}
