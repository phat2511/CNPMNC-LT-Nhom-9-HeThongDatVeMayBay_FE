using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AirCloud.Pages.Services
{
    public interface IBannerService
    {
        Task<List<object>> GetActiveBannersAsync();
        Task<List<object>> GetAllBannersAsync();
        Task<object?> GetBannerByIdAsync(int id);
        Task CreateBannerAsync(object banner);
        Task UpdateBannerAsync(object banner);
        Task DeleteBannerAsync(int id);
        Task<List<object>> GetBannersFilteredAsync(bool? isActive, DateTime? from, DateTime? to, bool oldestFirst);
    }
}
