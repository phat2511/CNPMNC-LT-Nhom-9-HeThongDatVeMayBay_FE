using Microsoft.Extensions.Logging;

namespace AirCloud.Services
{
    public class SmsSender : ISmsSender
    {
        private readonly ILogger<SmsSender> _logger;
        public SmsSender(ILogger<SmsSender> logger) { _logger = logger; }
        public Task SendAsync(string phoneNumber, string message)
        {
            _logger.LogInformation("Sending SMS to {Phone}: {Message}", phoneNumber, message);
            return Task.CompletedTask;
        }
    }
}