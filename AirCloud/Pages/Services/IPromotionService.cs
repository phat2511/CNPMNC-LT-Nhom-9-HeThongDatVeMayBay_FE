using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AirCloud.Pages.Services
{
    public interface IPromotionService
    {
        Task<List<object>> GetActivePromotionsAsync();
        Task<List<object>> GetAllPromotionsAsync();
        Task<object> GetPromotionByIdAsync(int promotionId);
        Task<object?> GetPromotionByCodeAsync(string code);
        Task<object?> ValidatePromotionAsync(string code, decimal orderAmount);
        Task CreatePromotionAsync(object promotion);
        Task UpdatePromotionAsync(object promotion);
        Task DeletePromotionAsync(int id);
        Task<List<object>> GetPromotionsFilteredAsync(bool? isActive, DateOnly? from, DateOnly? to, bool oldestFirst);
    }
}
