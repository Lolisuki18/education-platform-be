using System.Threading.Tasks;

namespace Application.Interface
{
    public interface IEmailService
    {
        Task SendVerificationEmailAsync(string toEmail, string otp);
        Task SendPasswordResetEmailAsync(string toEmail, string otp);

        /// <summary>Tells the owner that the password was changed or reset, so they notice if it was not them.</summary>
        Task SendPasswordChangedEmailAsync(string toEmail);
        Task SendEmailAsync(string toEmail, string subject, string body);

        /// <summary>Several messages at once; implementations that store them should do it in one round trip.</summary>
        async Task SendEmailsAsync(IReadOnlyCollection<(string To, string Subject, string Body)> messages)
        {
            foreach (var (to, subject, body) in messages)
                await SendEmailAsync(to, subject, body);
        }
    }
}
