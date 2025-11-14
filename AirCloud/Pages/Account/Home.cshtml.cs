using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Pages.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Account
{
    public class HomeModel : PageModel
    {
        private readonly IBannerService _bannerSvc;
        private readonly AirCloudContext _db;
        public HomeModel(IBannerService bannerSvc, AirCloudContext db)
        { _bannerSvc = bannerSvc; _db = db; }

        public List<BannerVm> Banners { get; set; } = new();

        public class BannerVm
        {
            public int Id { get; set; }
            public string Title { get; set; } = string.Empty;
            public string ImageUrl { get; set; } = string.Empty;
            public string? Href { get; set; }
        }

        public async Task OnGet()
        {
            var items = await _bannerSvc.GetActiveBannersAsync();
            var list = items.Cast<Banner>().ToList();
            var promoIds = list.Where(b => b.BannerType == "Khuyến mãi" && b.PromotionId != null)
                                .Select(b => b.PromotionId!.Value).Distinct().ToList();
            var codesById = await _db.Promotions.Where(p => promoIds.Contains(p.PromotionId))
                                                .ToDictionaryAsync(p => p.PromotionId, p => p.Code);
            Banners = list.Select(b => new BannerVm
            {
                Id = b.BannerId,
                Title = b.Title,
                ImageUrl = b.ImageUrl,
                Href = (b.BannerType == "Khuyến mãi" && b.PromotionId != null &&
                        codesById.TryGetValue(b.PromotionId.Value, out var code) &&
                        !string.IsNullOrEmpty(code))
                    ? $"/Account/Promotions?code={Uri.EscapeDataString(code)}"
                    : null
            }).ToList();
        }
    }
}
