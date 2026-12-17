using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace CatalogService.API.Authentication;

public class CatalogSecurityOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var authorization = context.MethodInfo.GetCustomAttribute<AuthorizeAttribute>()
            ?? context.MethodInfo.DeclaringType?.GetCustomAttribute<AuthorizeAttribute>();
        if (authorization is null)
        {
            return;
        }

        var scheme = authorization.AuthenticationSchemes ?? "Bearer";
        operation.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(scheme, context.Document)] = []
            }
        ];
    }
}
