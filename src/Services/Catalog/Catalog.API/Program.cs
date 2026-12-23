
using Catalog.API.Data;
using Catalog.API.Middleware;
using Catalog.API.Repositories;
using Catalog.API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Controllers and custom validation response
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(x => x.Value?.Errors.Count > 0)
                .ToDictionary(
                    x => x.Key,
                    x => x.Value!.Errors
                        .Select(e => e.ErrorMessage)
                        .ToArray()
                );

            var response = new
            {
                statusCode = StatusCodes.Status400BadRequest,
                message = "Validation failed.",
                errors
            };

            return new BadRequestObjectResult(response);
        };
    });

// Repository registration
builder.Services.AddScoped<IProductRepository, ProductRepository>();

// Service registration
builder.Services.AddScoped<IProductService, ProductService>();

// Database registration
builder.Services.AddDbContext<CatalogDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("CatalogConnection")));

// OpenAPI
builder.Services.AddOpenApi();

var app = builder.Build();

// Global exception handling
// Correlation ID middleware
app.UseMiddleware<CorrelationIdMiddleware>();

// Global exception handling
app.UseMiddleware<ExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
