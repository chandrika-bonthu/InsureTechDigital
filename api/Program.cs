var builder = WebApplication.CreateBuilder(args);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("UiPolicy", policy =>
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("ETag"));
});

builder.Services.AddOpenApi();
builder.Services.AddControllers();
builder.Services.AddSingleton<IClaimRepository, ClaimsRepository>();
builder.Services.AddScoped<IClaimsService, ClaimsService>();
builder.Services.AddSingleton<VendorStub>();
builder.Services.AddHostedService<NotificationWorker>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseCors("UiPolicy");
app.UseHttpsRedirection();

app.MapGet("/api/health", () => Results.Ok(new { status = "healthy" }));
app.MapControllers();

app.Run();
