namespace AirCloud.Services
{
    public interface ISmsSender
    {
        Task SendAsync(string phoneNumber, string message);
    }
}