using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AirCloud.Pages.Services
{
    public class PromotionService : IPromotionService
    {
        private readonly Data.AirCloudContext _db;

        public PromotionService(Data.AirCloudContext db)
        {
            _db = db;
        }

        public async Task<List<object>> GetActivePromotionsAsync()
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                System.Linq.Queryable.Where(_db.Promotions,
                    p => (p.IsActive ?? false)
                         && (p.StartDate == null || p.StartDate <= today)
                         && (p.EndDate == null || p.EndDate >= today))
            );
            return new List<object>(items);
        }

        public async Task<List<object>> GetAllPromotionsAsync()
        {
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(_db.Promotions);
            return new List<object>(items);
        }

        public async Task<object> GetPromotionByIdAsync(int promotionId)
        {
            var item = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Promotions, p => p.PromotionId == promotionId);
            return item!;
        }

        public async Task<object?> GetPromotionByCodeAsync(string code)
        {
            var norm = (code ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(norm)) return null;
            return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Promotions, p => p.Code != null && p.Code == norm);
        }

        public async Task<object?> ValidatePromotionAsync(string code, decimal orderAmount)
        {
            var promo = await GetPromotionByCodeAsync(code) as Models.Promotion;
            if (promo == null) return null;
            var today = DateOnly.FromDateTime(DateTime.Now);
            var active = (promo.IsActive ?? false)
                        && (promo.StartDate == null || promo.StartDate <= today)
                        && (promo.EndDate == null || promo.EndDate >= today);
            if (!active) return null;

            decimal discount = 0m;
            if (promo.DiscountPercent.HasValue)
            {
                discount += Math.Round(orderAmount * (promo.DiscountPercent.Value / 100m), 2);
            }
            if (promo.DiscountAmount.HasValue)
            {
                discount += promo.DiscountAmount.Value;
            }
            if (discount < 0m) discount = 0m;
            if (discount > orderAmount) discount = orderAmount;
            return new { promotionId = promo.PromotionId, code = promo.Code, discount };
        }

        public async Task CreatePromotionAsync(object promotion)
        {
            var p = promotion as Models.Promotion;
            if (p == null) throw new ArgumentException("Invalid promotion object");
            if (!string.IsNullOrWhiteSpace(p.Code))
            {
                var exists = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
                    _db.Promotions, x => x.Code == p.Code);
                if (exists) throw new InvalidOperationException("Code already exists");
            }
            await _db.Promotions.AddAsync(p);
            await _db.SaveChangesAsync();
        }

        public async Task UpdatePromotionAsync(object promotion)
        {
            var p = promotion as Models.Promotion;
            if (p == null) throw new ArgumentException("Invalid promotion object");
            var current = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Promotions, x => x.PromotionId == p.PromotionId);
            if (current == null) throw new KeyNotFoundException("Promotion not found");
            if (!string.IsNullOrWhiteSpace(p.Code) && p.Code != current.Code)
            {
                var exists = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
                    _db.Promotions, x => x.Code == p.Code && x.PromotionId != p.PromotionId);
                if (exists) throw new InvalidOperationException("Code already exists");
            }
            current.Code = p.Code;
            current.Description = p.Description;
            current.DiscountPercent = p.DiscountPercent;
            current.DiscountAmount = p.DiscountAmount;
            current.StartDate = p.StartDate;
            current.EndDate = p.EndDate;
            current.IsActive = p.IsActive;
            await _db.SaveChangesAsync();
        }

        public async Task DeletePromotionAsync(int id)
        {
            var current = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Promotions, x => x.PromotionId == id);
            if (current == null) return;
            _db.Promotions.Remove(current);
            await _db.SaveChangesAsync();
        }

        public async Task<List<object>> GetPromotionsFilteredAsync(bool? isActive, DateOnly? from, DateOnly? to, bool oldestFirst)
        {
            var q = _db.Promotions.AsQueryable();
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (isActive.HasValue)
            {
                if (isActive.Value)
                {
                    // Đang hiển thị: bật và trong khung thời gian hiện tại
                    q = q.Where(p => (p.IsActive ?? false)
                                  && (p.StartDate == null || p.StartDate <= today)
                                  && (p.EndDate == null || p.EndDate >= today));
                }
                else
                {
                    // Đã tắt
                    q = q.Where(p => !(p.IsActive ?? false));
                }
            }
            // Lọc theo khoảng ngày: giao nhau (overlap)
            if (from.HasValue)
            {
                var f = from.Value;
                q = q.Where(p => p.EndDate == null || p.EndDate >= f);
            }
            if (to.HasValue)
            {
                var t = to.Value;
                q = q.Where(p => p.StartDate == null || p.StartDate <= t);
            }
            q = oldestFirst ? q.OrderBy(p => p.PromotionId) : q.OrderByDescending(p => p.PromotionId);
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(q);
            return new List<object>(items);
        }
    }
}
