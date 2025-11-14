using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Pages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class PromotionsModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IPromotionService _svc;
        public PromotionsModel(AirCloudContext db, IPromotionService svc)
        { _db = db; _svc = svc; }

        public List<Promotion> Items { get; set; } = new();

        [BindProperty(SupportsGet = true)] public bool? FilterActive { get; set; }
        [BindProperty(SupportsGet = true)] public DateOnly? FilterFrom { get; set; }
        [BindProperty(SupportsGet = true)] public DateOnly? FilterTo { get; set; }
        [BindProperty(SupportsGet = true)] public bool FilterOldestFirst { get; set; }

        public int StatTotal { get; set; }
        public int StatActive { get; set; }
        public int StatExpired { get; set; }
        public int StatExpiring { get; set; }

        public async Task OnGet()
        {
            await LoadData();
        }

        private async Task LoadData()
        {
            var list = await _svc.GetPromotionsFilteredAsync(FilterActive, FilterFrom, FilterTo, FilterOldestFirst);
            Items = list.Cast<Promotion>().ToList();

            var today = DateOnly.FromDateTime(DateTime.Now);
            StatTotal = await _db.Promotions.CountAsync();
            StatActive = await _db.Promotions.CountAsync(p => (p.IsActive ?? false) && (p.StartDate == null || p.StartDate <= today) && (p.EndDate == null || p.EndDate >= today));
            StatExpired = await _db.Promotions.CountAsync(p => p.EndDate != null && p.EndDate < today);
            // Expiring: sẽ hết hạn trong 7 ngày tới
            var soon = today.AddDays(7);
            StatExpiring = await _db.Promotions.CountAsync(p => (p.IsActive ?? false) && p.EndDate != null && p.EndDate >= today && p.EndDate <= soon);
        }

        public class CreatePromotionForm
        {
            public string? Code { get; set; }
            public string? Description { get; set; }
            public decimal? DiscountPercent { get; set; }
            public decimal? DiscountAmount { get; set; }
            public DateOnly? StartDate { get; set; }
            public DateOnly? EndDate { get; set; }
            public bool IsActive { get; set; } = true;
        }

        public async Task<IActionResult> OnPostCreate(CreatePromotionForm form)
        {
            if (string.IsNullOrWhiteSpace(form.Code)) { ModelState.AddModelError(string.Empty, "Thiếu mã khuyến mãi"); await LoadData(); return Page(); }
            if (!form.DiscountPercent.HasValue || form.DiscountPercent <= 0 || form.DiscountPercent > 100)
            { ModelState.AddModelError(string.Empty, "Giảm (%) phải trong khoảng 0 - 100"); await LoadData(); return Page(); }
            var p = new Promotion
            {
                Code = form.Code?.Trim(),
                Description = form.Description?.Trim(),
                DiscountPercent = form.DiscountPercent,
                DiscountAmount = null,
                StartDate = form.StartDate,
                EndDate = form.EndDate,
                IsActive = form.IsActive
            };
            await _svc.CreatePromotionAsync(p);
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString(), to = FilterTo?.ToString(), oldestFirst = FilterOldestFirst });
        }

        public async Task<IActionResult> OnPostDelete(int id)
        {
            await _svc.DeletePromotionAsync(id);
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString(), to = FilterTo?.ToString(), oldestFirst = FilterOldestFirst });
        }

        public class EditPromotionForm
        {
            public int PromotionId { get; set; }
            public string? Code { get; set; }
            public string? Description { get; set; }
            public decimal? DiscountPercent { get; set; }
            public decimal? DiscountAmount { get; set; }
            public DateOnly? StartDate { get; set; }
            public DateOnly? EndDate { get; set; }
            public bool IsActive { get; set; }
        }

        public async Task<IActionResult> OnPostEdit(EditPromotionForm form)
        {
            if (form.PromotionId <= 0) { await LoadData(); return Page(); }
            if (!form.DiscountPercent.HasValue || form.DiscountPercent <= 0 || form.DiscountPercent > 100)
            { ModelState.AddModelError(string.Empty, "Giảm (%) phải trong khoảng 0 - 100"); await LoadData(); return Page(); }
            var p = new Promotion
            {
                PromotionId = form.PromotionId,
                Code = form.Code?.Trim(),
                Description = form.Description?.Trim(),
                DiscountPercent = form.DiscountPercent,
                DiscountAmount = null,
                StartDate = form.StartDate,
                EndDate = form.EndDate,
                IsActive = form.IsActive
            };
            await _svc.UpdatePromotionAsync(p);
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString(), to = FilterTo?.ToString(), oldestFirst = FilterOldestFirst });
        }

        public async Task<IActionResult> OnPostToggle(int id)
        {
            var promo = await _db.Promotions.FirstOrDefaultAsync(x => x.PromotionId == id);
            if (promo != null)
            {
                promo.IsActive = !(promo.IsActive ?? false);
                await _db.SaveChangesAsync();
            }
            return RedirectToPage(new { active = FilterActive, from = FilterFrom?.ToString(), to = FilterTo?.ToString(), oldestFirst = FilterOldestFirst });
        }
    }
}
