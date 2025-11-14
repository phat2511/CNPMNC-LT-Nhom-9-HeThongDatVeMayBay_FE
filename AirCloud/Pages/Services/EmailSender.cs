using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Net.Mail;

namespace AirCloud.Services
{
    public class EmailSender : IEmailSender
    {
        private readonly ILogger<EmailSender> _logger;
        private readonly IConfiguration _config;
        public EmailSender(ILogger<EmailSender> logger, IConfiguration config)
        {
            _logger = logger; _config = config;
        }
        public async Task SendAsync(string to, string subject, string htmlBody)
        {
            var section = _config.GetSection("Smtp");
            var host = section["Host"];
            var port = int.Parse(section["Port"] ?? "587");
            var user = section["User"];
            var pass = section["Pass"];
            var from = section["From"] ?? user;

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(user, pass)
            };
            using var msg = new MailMessage(from!, to, subject, htmlBody) { IsBodyHtml = true };
            await client.SendMailAsync(msg);
            _logger.LogInformation("SMTP sent to {To} - {Subject}", to, subject);
        }
    }
}