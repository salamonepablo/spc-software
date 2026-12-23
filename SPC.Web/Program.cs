using SPC.Web.Components;
using SPC.Web.Configuration;
using SPC.Web.Localization;
using SPC.Web.Security;
using SPC.Web.Services;

DisplayCulture.Configure();

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Configure HttpClient for API communication. Every API call carries the session bearer token (S5).
var apiBaseUrl = new Uri(builder.Configuration["ApiSettings:BaseUrl"] ?? "http://localhost:5233");
builder.Services.AddSpcWebSecurity(builder.Environment, apiBaseUrl);
builder.Services.AddWebDataProtection();
builder.Services.AddSpcLocalization();
builder.Services.AddSingleton<IQrCodeRenderer, QrCodeRenderer>();
builder.Services.AddHttpClient<IApiService, ApiService>(client => WebSecurityExtensions.ConfigureApiClient(client, apiBaseUrl))
    .AddBearerToken();

var app = builder.Build();

// Establish the trusted scheme and client IP before redirects, HSTS and the login limiter.
app.UseTrustedWebProxy();
app.UseMiddleware<WebResponseHardening>();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseSpcWebSecurity();
// After authentication: the stored language travels as a claim of the session cookie.
app.UseSpcLocalization();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous().WithMetadata(new PublicWebAsset());
app.MapWebSecurityEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
