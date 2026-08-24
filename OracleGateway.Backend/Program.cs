using HttpGossip;
using OracleGateway.Backend.Infrastructure.Extensions;
using OracleGateway.Backend.Infrastructure.Security.Scalar;
using Rkd.Scalar.Configuration;
using Rkd.Scalar.Extensions;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers(options => options.MaxModelValidationErrors = 50);
builder.Services.AddAuthorization();
builder.Services.AddOracleGateway(builder.Configuration);

await HttpGossipSchema.EnsureLogTableAsync(new HttpGossipSchemaOptions
{
    DatabaseName = builder.Configuration["HttpGossip:DatabaseName"]!,
    ConnectionString = builder.Configuration["HttpGossip:ConnectionString"]!,
    TableQualifiedName = builder.Configuration["HttpGossip:TableQualifiedName"]!
});

var gossipSection = builder.Configuration.GetSection("HttpGossip");
builder.Services.AddHttpGossip(gossipSection.Bind);

builder.Services
    .AddRkdScalar(builder.Configuration)
    .WithApiKeyAuth<ApiKeyValidator>();

var app = builder.Build();

app.UseHttpsRedirection();
app.UseMiddleware<OracleGateway.Backend.Infrastructure.Errors.ApiExceptionMiddleware>();
app.UseMiddleware<OracleGateway.Backend.Infrastructure.Extensions.RequestBodyLimitMiddleware>();

app.UseAuthentication();
app.UseAuthorization();
app.UseHttpGossip();

app.MapControllers();
app.MapOracleGatewayHealthChecks();

app.UseRkdScalar(new RkdScalarConfiguration
{
    Title = "OracleGateway - API",
    ConfigureScalar = opt =>
    {
        opt.DarkMode = true;
        opt.Theme = ScalarTheme.BluePlanet;
    }
});

app.Run();

public partial class Program;
