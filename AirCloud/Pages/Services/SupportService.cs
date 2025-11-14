using AirCloud.Pages.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AirCloud.Services
{
    public class SupportService : ISupportService
    {
        private readonly Data.AirCloudContext _db;

        public SupportService(Data.AirCloudContext db)
        {
            _db = db;
        }

        public async Task<List<object>> GetApprovedReviewsAsync()
        {
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                System.Linq.Queryable.Where(_db.Reviews, r => r.Status == "Approved"));
            return new List<object>(items);
        }

        public async Task<List<object>> GetAllReviewsAsync()
        {
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(_db.Reviews);
            return new List<object>(items);
        }

        public async Task<object?> GetReviewByIdAsync(int id)
        {
            return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Reviews, r => r.ReviewId == id);
        }

        public async Task CreateReviewAsync(object review)
        {
            var r = review as AirCloud.Models.Review;
            if (r == null) throw new ArgumentException("Invalid review object");

            var acc = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Accounts, a => a.AccountId == r.AccountId);
            if (acc == null) throw new KeyNotFoundException("Account not found");

            // Validate rating 1-5
            if (r.Rating < 1 || r.Rating > 5) throw new ArgumentOutOfRangeException(nameof(r.Rating), "Rating must be 1-5");

            // Prevent duplicate per account/target
            if (!string.IsNullOrWhiteSpace(r.TargetType) && r.TargetId.HasValue)
            {
                var dup = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
                    _db.Reviews, x => x.AccountId == r.AccountId && x.TargetType == r.TargetType && x.TargetId == r.TargetId);
                if (dup) throw new InvalidOperationException("Bạn đã đánh giá đối tượng này rồi.");
            }

            // Guard: if review for Booking, ensure booking belongs to user and is Completed
            if (string.Equals(r.TargetType, "Booking", StringComparison.OrdinalIgnoreCase))
            {
                if (!r.TargetId.HasValue) throw new ArgumentException("BookingId is required for Booking review");
                var booking = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                    _db.Bookings, b => b.BookingId == r.TargetId.Value);
                if (booking == null) throw new KeyNotFoundException("Booking not found");
                if (booking.AccountId != r.AccountId) throw new InvalidOperationException("Bạn chỉ có thể đánh giá đơn của mình");
                if (!string.Equals(booking.BookingStatus, "Completed", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Chỉ đánh giá đơn đã hoàn tất");
            }

            var tierName = acc.MembershipTierId.HasValue
                ? (await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                    _db.MembershipTiers, t => t.MembershipTierId == acc.MembershipTierId))?.Name
                : null;

            var autoApprove = string.Equals(tierName, "Gold", StringComparison.OrdinalIgnoreCase)
                              || string.Equals(tierName, "Platinum", StringComparison.OrdinalIgnoreCase);

            r.Status = autoApprove ? "Approved" : "Pending";
            r.CreatedAt = DateTime.UtcNow;
            r.ApprovedAt = autoApprove ? DateTime.UtcNow : null;

            await _db.Reviews.AddAsync(r);
            await _db.SaveChangesAsync();
        }

        public async Task ApproveReviewAsync(int id)
        {
            var r = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Reviews, x => x.ReviewId == id);
            if (r == null) return;
            r.Status = "Approved";
            r.ApprovedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        public async Task RejectReviewAsync(int id)
        {
            var r = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Reviews, x => x.ReviewId == id);
            if (r == null) return;
            r.Status = "Rejected";
            r.ApprovedAt = null;
            await _db.SaveChangesAsync();
        }

        public async Task DeleteReviewAsync(int id)
        {
            var r = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Reviews, x => x.ReviewId == id);
            if (r == null) return;
            _db.Reviews.Remove(r);
            await _db.SaveChangesAsync();
        }

        public async Task<List<object>> GetAllReviewsForAdminAsync()
        {
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                System.Linq.Queryable.OrderByDescending(_db.Reviews, r => r.CreatedAt));
            return new List<object>(items);
        }

        public async Task<List<object>> SearchReviewsAsync(string? searchTerm, string? status)
        {
            var q = _db.Reviews.AsQueryable();
            var term = (searchTerm ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(term))
            {
                q = q.Where(r => (r.Title ?? "").Contains(term) || (r.Content ?? "").Contains(term));
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                q = q.Where(r => r.Status == status);
            }
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(q);
            return new List<object>(items);
        }

        public async Task<Dictionary<string, int>> GetReviewStatisticsAsync()
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var groups = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                _db.Reviews.GroupBy(r => r.Status).Select(g => new { Status = g.Key, Count = g.Count() }));
            foreach (var g in groups)
            {
                result[g.Status ?? "Unknown"] = g.Count;
            }
            return result;
        }
    }
}
