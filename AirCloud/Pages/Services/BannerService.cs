using AirCloud.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AirCloud.Pages.Services
{
    public class BannerService : IBannerService
    {
        private readonly Data.AirCloudContext _db;

        public BannerService(Data.AirCloudContext db)
        {
            _db = db;
        }

        public async Task<List<object>> GetActiveBannersAsync()
        {
            var now = DateTime.Now;
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                System.Linq.Queryable.Where(_db.Banners,
                    b => (b.IsActive ?? false)
                         && (b.StartDate == null || b.StartDate <= now)
                         && (b.EndDate == null || b.EndDate >= now))
            );
            return new List<object>(items);
        }

        public async Task<List<object>> GetAllBannersAsync()
        {
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(_db.Banners);
            return new List<object>(items);
        }

        public async Task<object?> GetBannerByIdAsync(int id)
        {
            return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Banners, b => b.BannerId == id);
        }

        public async Task CreateBannerAsync(object banner)
        {
            var b = banner as Models.Banner;
            if (b == null) throw new ArgumentException("Invalid banner object");
            b.CreatedAt = b.CreatedAt ?? DateTime.UtcNow;
            await _db.Banners.AddAsync(b);
            await _db.SaveChangesAsync();
        }

        public async Task UpdateBannerAsync(object banner)
        {
            var b = banner as Models.Banner;
            if (b == null) throw new ArgumentException("Invalid banner object");
            var current = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Banners, x => x.BannerId == b.BannerId);
            if (current == null) throw new KeyNotFoundException("Banner not found");
            current.Title = b.Title;
            current.ImageUrl = b.ImageUrl;
            current.StartDate = b.StartDate;
            current.EndDate = b.EndDate;
            current.IsActive = b.IsActive;
            current.PromotionId = b.PromotionId;
            current.BannerType = b.BannerType;
            await _db.SaveChangesAsync();
        }

        public async Task DeleteBannerAsync(int id)
        {
            var current = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                _db.Banners, x => x.BannerId == id);
            if (current == null) return;
            _db.Banners.Remove(current);
            await _db.SaveChangesAsync();
        }

        public async Task<List<object>> GetBannersFilteredAsync(bool? isActive, DateTime? from, DateTime? to, bool oldestFirst)
        {
            var q = _db.Banners.AsQueryable();
            var now = DateTime.Now;
            if (isActive.HasValue)
            {
                if (isActive.Value)
                {
                    // Đang hiển thị: bật và trong khung thời gian hiện tại
                    q = q.Where(b => (b.IsActive ?? false)
                                  && (b.StartDate == null || b.StartDate <= now)
                                  && (b.EndDate == null || b.EndDate >= now));
                }
                else
                {
                    // Đã tắt: IsActive = false
                    q = q.Where(b => !(b.IsActive ?? false));
                }
            }
            // Lọc theo khoảng ngày: logic giao nhau (overlap)
            if (from.HasValue)
            {
                var f = from.Value;
                q = q.Where(b => b.EndDate == null || b.EndDate >= f);
            }
            if (to.HasValue)
            {
                var t = to.Value;
                q = q.Where(b => b.StartDate == null || b.StartDate <= t);
            }
            q = oldestFirst ? q.OrderBy(b => b.BannerId) : q.OrderByDescending(b => b.BannerId);
            var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(q);
            return new List<object>(items);
        }
    }
}
