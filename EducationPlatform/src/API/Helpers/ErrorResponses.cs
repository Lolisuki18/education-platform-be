using Asp.Versioning;
using API.Models.Common;
using Microsoft.AspNetCore.Mvc;

namespace API.Helpers
{
    public static class ErrorResponses
    {
        /// <summary>
        /// An error that the controller itself decides on. API v2 always answers with RFC 9457 problem details, like every
        /// other error of the API; v1 keeps its original <see cref="ApiResponse"/> body so existing clients are not broken.
        /// </summary>
        public static ObjectResult ErrorResponse(this ControllerBase controller, int statusCode, string message)
        {
            var version = controller.HttpContext.GetRequestedApiVersion();
            if (version != null && version.MajorVersion >= 2)
            {
                return new ObjectResult(new ProblemDetails
                {
                    Status = statusCode,
                    Title = ReasonPhrase(statusCode),
                    Detail = message,
                    Instance = $"{controller.Request.Method} {controller.Request.Path}"
                })
                {
                    StatusCode = statusCode,
                    ContentTypes = { "application/problem+json" }
                };
            }

            return new ObjectResult(ApiResponse.Error(message, statusCode)) { StatusCode = statusCode };
        }

        private static string ReasonPhrase(int statusCode) => statusCode switch
        {
            400 => "Bad Request",
            401 => "Unauthorized",
            403 => "Forbidden",
            404 => "Not Found",
            409 => "Conflict",
            _ => "Error"
        };
    }
}
