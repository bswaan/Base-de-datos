
using System.Net;
using System.Net.Mail;

namespace MAJ_DB.Services
{
    public class EmailService
    {
        private readonly IConfiguration _configuration;

        public EmailService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task EnviarCorreoAsync(
            string destinatario,
            string asunto,
            string mensaje)
        {
            var correo = _configuration["EmailSettings:SenderEmail"];
            var password = _configuration["EmailSettings:AppPassword"];

            if (string.IsNullOrWhiteSpace(correo) ||
                string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "No se configuraron las credenciales del correo.");
            }

            using var smtp = new SmtpClient("smtp.gmail.com", 587)
            {
                Credentials = new NetworkCredential(correo, password),
                EnableSsl = true
            };

            using var mail = new MailMessage
            {
                From = new MailAddress(correo, "MAJ_DB"),
                Subject = asunto,
                Body = mensaje,
                IsBodyHtml = true
            };

            mail.To.Add(destinatario);

            await smtp.SendMailAsync(mail);
        }
    }
}
