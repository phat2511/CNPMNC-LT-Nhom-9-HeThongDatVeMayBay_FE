using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AirCloud.Data;
using AirCloud.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Account
{
    public class PromotionsModel : PageModel
    {
        private readonly AirCloudContext _db;
        public PromotionsModel(AirCloudContext db) { _db = db; }

        [BindProperty(SupportsGet = true)]
        public string? Code { get; set; }

        public string? HighlightCode => string.IsNullOrWhiteSpace(Code) ? null : Code;

        public List<Promotion> Items { get; set; } = new();

        public async Task OnGet()
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var q = _db.Promotions.AsQueryable();
            if (!string.IsNullOrWhiteSpace(Code))
            {
                var c = Code.Trim();
                q = q.Where(p => p.Code != null && p.Code == c);
            }
            q = q.Where(p => (p.IsActive ?? false)
                             && (p.StartDate == null || p.StartDate <= today)
                             && (p.EndDate == null || p.EndDate >= today));
            q = q.OrderByDescending(p => p.PromotionId);
            Items = await q.ToListAsync();
        }
    }
}
