using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace HRIS.BuildingBlocks;

/// <summary>
/// Dokumentasi API yang sama untuk semua service: dokumen OpenAPI di <c>/openapi/v1.json</c>
/// dan halaman Scalar di <c>/scalar</c>, lengkap dengan tombol "Authorize" untuk token JWT.
/// </summary>
public static class ApiDocs
{
    public const string BearerScheme = "Bearer";

    /// <summary>
    /// Pengaturan dokumen OpenAPI bersama. Dipanggil di dalam <c>builder.Services.AddOpenApi(o => o.UseHrisDefaults(...))</c>
    /// di project API masing-masing: generator komentar XML .NET hanya membaca pemanggilan AddOpenApi di project itu sendiri.
    /// </summary>
    public static OpenApiOptions UseHrisDefaults(this OpenApiOptions o, string title, string description)
    {
        o.AddDocumentTransformer((document, _, _) =>
        {
            document.Info = new OpenApiInfo { Title = title, Version = "v1", Description = description };

            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Access token dari POST /auth/login di Identity API.",
            };
            return Task.CompletedTask;
        });

        // Endpoint yang butuh login ditandai memakai token JWT, supaya Scalar mengirim header Authorization.
        o.AddOperationTransformer((operation, context, _) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            var needsAuth = metadata.OfType<Microsoft.AspNetCore.Authorization.IAuthorizeData>().Any()
                && !metadata.OfType<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Any();
            if (needsAuth)
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = [],
                });
            }
            return Task.CompletedTask;
        });
        return o;
    }

    /// <summary>Memetakan <c>/openapi/v1.json</c> dan halaman Scalar di <c>/scalar</c>.</summary>
    public static IEndpointRouteBuilder MapApiDocs(this IEndpointRouteBuilder app)
    {
        app.MapOpenApi();
        app.MapScalarApiReference(o => o
            .WithTitle("HRIS API")
            .AddPreferredSecuritySchemes(BearerScheme));
        return app;
    }
}
