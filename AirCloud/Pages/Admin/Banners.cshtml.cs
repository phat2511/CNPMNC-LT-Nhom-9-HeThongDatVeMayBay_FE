using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Pages.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using System.IO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class BannersModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IBannerService _svc;
        private readonly IWebHostEnvironment _env;

        public BannersModel(AirCloudContext db, IBannerService svc, IWebHostEnvironment env)
        { _db = db; _svc = svc; _env = env; }

        public List<BannerItem> Items { get; set; } = new();

        [BindProperty(SupportsGet = true)] public bool? FilterActive { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? FilterFrom { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? FilterTo { get; set; }
        [BindProperty(SupportsGet = true)] public bool FilterOldestFirst { get; set; }

        public int StatTotal { get; set; }
        public int StatActive { get; set; }
        public int StatScheduled { get; set; }
        public int StatExpired { get; set; }

        public class BannerItem
        {
            public int BannerId { get; set; }
            public string Title { get; set; } = string.Empty;
            public string ImageUrl { get; set; } = string.Empty;
            public DateTime? StartDate { get; set; }
            public DateTime? EndDate { get; set; }
            public bool IsActive { get; set; }
            public int? PromotionId { get; set; }
            public string BannerType { get; set; } = string.Empty;
            public string? PromotionCode { get; set; }
        }

        public async Task OnGet()
        {
            await LoadData();
        }

        private async Task LoadData()
        {
            var items = await _svc.GetBannersFilteredAsync(FilterActive, FilterFrom, FilterTo, FilterOldestFirst);
            var banners = items.Cast<Banner>().ToList();
            var promoIds = banners.Where(x => x.PromotionId.HasValue)
                                  .Select(x => x.PromotionId!.Value)
                                  .Distinct()
                                  .ToList();
            var promoMap = promoIds.Count == 0
                ? new Dictionary<int, string>()
                : await _db.Promotions
                    .Where(p => promoIds.Contains(p.PromotionId))
                    .ToDictionaryAsync(p => p.PromotionId, p => p.Code);

            Items = banners.Select(b => new BannerItem
            {
                BannerId = b.BannerId,
                Title = b.Title,
                ImageUrl = b.ImageUrl,
                StartDate = b.StartDate,
                EndDate = b.EndDate,
                IsActive = b.IsActive ?? false,
                PromotionId = b.PromotionId,
                BannerType = b.BannerType,
                PromotionCode = b.PromotionId.HasValue && promoMap.TryGetValue(b.PromotionId.Value, out var code) ? code : null
            }).ToList();

            var now = DateTime.Now;
            StatTotal = await _db.Banners.CountAsync();
            StatActive = await _db.Banners.CountAsync(b => (b.IsActive ?? false)
                                                        && (b.StartDate == null || b.StartDate <= now)
                                                        && (b.EndDate == null || b.EndDate >= now));
            StatScheduled = await _db.Banners.CountAsync(b => b.StartDate != null && b.StartDate > now);
            StatExpired = await _db.Banners.CountAsync(b => b.EndDate != null && b.EndDate < now);
        }

        public class CreateBannerForm
        {
            public string Title { get; set; } = string.Empty;
            public string ImageUrl { get; set; } = string.Empty;
            public DateTime? StartDate { get; set; }
            public DateTime? EndDate { get; set; }
            public int? PromotionId { get; set; }
            public bool IsActive { get; set; } = true;
            public IFormFile? ImageFile { get; set; }
            public string BannerType { get; set; } = "Quảng cáo";
            public string? PromotionCode { get; set; }
        }

        public async Task<IActionResult> OnPostCreate(CreateBannerForm form)
        {
            if (string.IsNullOrWhiteSpace(form.Title))
            { ModelState.AddModelError(string.Empty, "Thiếu tiêu đề"); await LoadData(); return Page(); }

            string imageUrl = (form.ImageUrl ?? string.Empty).Trim();
            if (form.ImageFile != null && form.ImageFile.Length > 0)
            {
                // ensure folder exists
                var folder = Path.Combine(_env.WebRootPath, "uploads", "banners");
                Directory.CreateDirectory(folder);
                var ext = Path.GetExtension(form.ImageFile.FileName);
                var fileName = $"banner_{DateTime.UtcNow:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}{ext}";
                var savePath = Path.Combine(folder, fileName);
                using (var stream = new FileStream(savePath, FileMode.Create))
                {
                    await form.ImageFile.CopyToAsync(stream);
                }
                imageUrl = $"/uploads/banners/{fileName}";
            }

            if (string.IsNullOrWhiteSpace(imageUrl))
            { ModelState.AddModelError(string.Empty, "Vui lòng chọn ảnh hoặc nhập URL ảnh"); await LoadData(); return Page(); }

            // Resolve PromotionId from PromotionCode when type is Khuyến mãi
            int? promoId = form.PromotionId;
            var typeNorm = (form.BannerType ?? "Quảng cáo").Trim();
            if (string.Equals(typeNorm, "Khuyến mãi", StringComparison.OrdinalIgnoreCase))
            {
                if ((!promoId.HasValue || promoId.Value <= 0) && !string.IsNullOrWhiteSpace(form.PromotionCode))
                {
                    var code = form.PromotionCode.Trim();
                    var promo = await _db.Promotions.FirstOrDefaultAsync(p => p.Code == code);
                    promoId = promo?.PromotionId;
                }
            }
            var b = new Banner
            {
                Title = form.Title.Trim(),
                ImageUrl = imageUrl,
                StartDate = form.StartDate,
                EndDate = form.EndDate,
                PromotionId = promoId,
                IsActive = form.IsActive,
                CreatedAt = DateTime.UtcNow,
                BannerType = typeNorm
            };
            await _svc.CreateBannerAsync(b);
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString("yyyy-MM-dd"), to = FilterTo?.ToString("yyyy-MM-dd"), oldestFirst = FilterOldestFirst });
        }

        public class EditBannerForm
        {
            public int BannerId { get; set; }
            public string Title { get; set; } = string.Empty;
            public string ImageUrl { get; set; } = string.Empty;
            public DateTime? StartDate { get; set; }
            public DateTime? EndDate { get; set; }
            public int? PromotionId { get; set; }
            public bool IsActive { get; set; }
            public string BannerType { get; set; } = "Quảng cáo";
            public string? PromotionCode { get; set; }
        }

        public async Task<IActionResult> OnPostEdit(EditBannerForm form)
        {
            if (form.BannerId <= 0) { await LoadData(); return Page(); }
            // Resolve PromotionId from code if needed
            int? promoId = form.PromotionId;
            var typeNorm = (form.BannerType ?? "Quảng cáo").Trim();
            if (string.Equals(typeNorm, "Khuyến mãi", StringComparison.OrdinalIgnoreCase))
            {
                if ((!promoId.HasValue || promoId.Value <= 0) && !string.IsNullOrWhiteSpace(form.PromotionCode))
                {
                    var code = form.PromotionCode.Trim();
                    var promo = await _db.Promotions.FirstOrDefaultAsync(p => p.Code == code);
                    promoId = promo?.PromotionId;
                }
            }
            // Preserve IsActive if checkbox not posted
            var current = await _db.Banners.FirstOrDefaultAsync(x => x.BannerId == form.BannerId);
            bool isActive = Request.HasFormContentType && Request.Form.ContainsKey("IsActive")
                ? form.IsActive
                : (current?.IsActive ?? false);
            var b = new Banner
            {
                BannerId = form.BannerId,
                Title = form.Title.Trim(),
                ImageUrl = form.ImageUrl.Trim(),
                StartDate = form.StartDate,
                EndDate = form.EndDate,
                PromotionId = promoId,
                IsActive = isActive,
                BannerType = typeNorm
            };
            await _svc.UpdateBannerAsync(b);
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString("yyyy-MM-dd"), to = FilterTo?.ToString("yyyy-MM-dd"), oldestFirst = FilterOldestFirst });
        }

        public async Task<IActionResult> OnPostDelete(int id)
        {
            await _svc.DeleteBannerAsync(id);
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString("yyyy-MM-dd"), to = FilterTo?.ToString("yyyy-MM-dd"), oldestFirst = FilterOldestFirst });
        }

        public async Task<IActionResult> OnPostToggle(int id)
        {
            var b = await _db.Banners.FirstOrDefaultAsync(x => x.BannerId == id);
            if (b != null)
            {
                b.IsActive = !(b.IsActive ?? false);
                await _db.SaveChangesAsync();
            }
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString("yyyy-MM-dd"), to = FilterTo?.ToString("yyyy-MM-dd"), oldestFirst = FilterOldestFirst });
        }
    }
}
