namespace AirCloud.Pages.Services
{
    public interface ISupportService
    {
        Task<List<object>> GetApprovedReviewsAsync();
        Task<List<object>> GetAllReviewsAsync();
        Task<object?> GetReviewByIdAsync(int id);
        Task CreateReviewAsync(object review);
        Task ApproveReviewAsync(int id);
        Task DeleteReviewAsync(int id);
        Task<List<object>> GetAllReviewsForAdminAsync();
        Task RejectReviewAsync(int id);
        Task<List<object>> SearchReviewsAsync(string? searchTerm, string? status);
        Task<Dictionary<string, int>> GetReviewStatisticsAsync();
    }
}
