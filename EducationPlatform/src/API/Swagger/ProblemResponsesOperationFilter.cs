using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace API.Swagger
{
    /// <summary>
    /// Every endpoint can answer with a problem-details body for these statuses (see GlobalExceptionHandler), so a client
    /// generator knows about them. They are added to the document here and NOT as <c>[ProducesResponseType]</c> filters:
    /// declaring any response type makes ApiExplorer stop inferring the success response from the action's return type,
    /// which left the document without a single success schema.
    /// </summary>
    public class ProblemResponsesOperationFilter : IOperationFilter
    {
        private static readonly (int Status, string Description)[] Statuses =
        {
            (StatusCodes.Status400BadRequest, "Bad Request"),
            (StatusCodes.Status401Unauthorized, "Unauthorized"),
            (StatusCodes.Status403Forbidden, "Forbidden"),
            (StatusCodes.Status404NotFound, "Not Found"),
            (StatusCodes.Status409Conflict, "Conflict"),
            (StatusCodes.Status429TooManyRequests, "Too Many Requests"),
            (StatusCodes.Status500InternalServerError, "Internal Server Error"),
        };

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var schema = context.SchemaGenerator.GenerateSchema(typeof(ProblemDetails), context.SchemaRepository);
            operation.Responses ??= new OpenApiResponses();

            foreach (var (status, description) in Statuses)
            {
                var key = status.ToString();
                if (operation.Responses.ContainsKey(key))
                    continue;

                operation.Responses[key] = new OpenApiResponse
                {
                    Description = description,
                    Content = new Dictionary<string, IOpenApiMediaType>
                    {
                        ["application/problem+json"] = new OpenApiMediaType { Schema = schema }
                    }
                };
            }
        }
    }
}
