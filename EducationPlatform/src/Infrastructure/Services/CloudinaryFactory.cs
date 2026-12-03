using CloudinaryDotNet;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Services
{
    public static class CloudinaryFactory
    {
        /// <summary>Null when Cloudinary is not configured (empty or still the example placeholders): files then live in local storage.</summary>
        public static Cloudinary? TryCreate(IConfiguration configuration)
        {
            var cloudName = configuration["Cloudinary:CloudName"];
            var apiKey = configuration["Cloudinary:ApiKey"];
            var apiSecret = configuration["Cloudinary:ApiSecret"];

            if (string.IsNullOrEmpty(cloudName) || string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(apiSecret) ||
                cloudName == "YOUR_CLOUD_NAME" || apiKey == "YOUR_API_KEY" || apiSecret == "YOUR_API_SECRET")
            {
                return null;
            }

            // Delivery URLs built by the SDK would otherwise be plain http
            return new Cloudinary(new Account(cloudName, apiKey, apiSecret)) { Api = { Secure = true } };
        }
    }
}
