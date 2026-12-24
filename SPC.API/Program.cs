// =============================================
// SPC - Sistema de Gestión Comercial
// API REST con ASP.NET Core
// =============================================

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration.UserSecrets;
using SPC.API.Data;
using SPC.API.Endpoints;
using SPC.API.Security;
using SPC.API.Services;
using SPC.API.Services.CurrentAccount;
using SPC.API.Services.Security;
using SPC.Shared.Licensing;
using SPC.Shared.Security;

[assembly: UserSecretsId("SPC.API")]

DeliveryNoteFontResolver.Register();
var builder = WebApplication.CreateBuilder(args);

// Configure JSON to ignore circular references
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
});

// Configure Licensing (feature flags)
builder.Services.Configure<LicensingOptions>(
    builder.Configuration.GetSection(LicensingOptions.SectionName));
builder.Services.AddSingleton<ILicenseService, LicenseService>();

// Configure Entity Framework with SQL Server (LocalDB in development)
// PENDING: Add [Column] attributes to all entities for ES→EN mapping OR rename DB columns to English
builder.Services.AddDbContext<SPCDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
    options.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
});

// Identity: users and roles in a separate DbContext (schema auth), same database
builder.Services.AddSpcIdentity(builder.Configuration, builder.Configuration.GetConnectionString("DefaultConnection"));

// Authentication: JWT bearer access tokens, rotating refresh tokens, login rate limit
builder.Services.AddSpcAuthentication(builder.Configuration);

// Acting user for audit fields (S6), read from the request's claims
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

// Register business services
builder.Services.AddScoped<ICustomersService, CustomersService>();
builder.Services.AddScoped<IProductsService, ProductsService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<IInvoiceQueryService, InvoiceQueryService>();
builder.Services.AddScoped<IInvoiceCommandService, InvoiceCommandService>();
builder.Services.AddScoped<IQuoteQueryService, QuoteQueryService>();
builder.Services.AddScoped<IQuoteCommandService, QuoteCommandService>();
builder.Services.AddScoped<ICreditNoteQueryService, CreditNoteQueryService>();
builder.Services.AddScoped<ICreditNoteCommandService, CreditNoteCommandService>();
builder.Services.AddScoped<IDebitNoteQueryService, DebitNoteQueryService>();
builder.Services.AddScoped<IDebitNoteCommandService, DebitNoteCommandService>();
builder.Services.AddScoped<ITaxConfigurationService, TaxConfigurationService>();
builder.Services.AddScoped<IPricingService, PricingService>();
builder.Services.AddScoped<ICompanySettingsService, CompanySettingsService>();
builder.Services.AddScoped<ICurrentAccountService, CurrentAccountService>();
builder.Services.AddScoped<IDocumentTypeResolver, DocumentTypeResolver>();
builder.Services.AddScoped<IDocumentTypeCatalogVerifier, DocumentTypeCatalogVerifier>();
builder.Services.AddScoped<IPaymentQueryService, PaymentQueryService>();
builder.Services.AddScoped<IReceivableDocumentQueryService, ReceivableDocumentQueryService>();
builder.Services.AddScoped<IPaymentAllocationService, PaymentAllocationService>();
builder.Services.AddScoped<IDeliveryNoteCommandService, DeliveryNoteCommandService>();
builder.Services.AddScoped<IDeliveryNoteQueryService, DeliveryNoteQueryService>();
builder.Services.AddSingleton<IDeliveryNotePdfService, DeliveryNotePdfService>();
builder.Services.Configure<CompanyPrintOptions>(builder.Configuration.GetSection(CompanyPrintOptions.SectionName));
builder.Services.AddScoped<IPaymentReceiptQueryService, PaymentReceiptQueryService>();
builder.Services.AddSingleton<IPaymentReceiptPdfService, PaymentReceiptPdfService>();
builder.Services.AddScoped<SPC.API.Services.FiscalDocumentPdf.IInvoicePrintQueryService, SPC.API.Services.FiscalDocumentPdf.InvoicePrintQueryService>();
builder.Services.AddSingleton<SPC.API.Services.FiscalDocumentPdf.IInvoicePdfService, InvoicePdfService>();
builder.Services.AddScoped<SPC.API.Services.FiscalDocumentPdf.ICreditNotePrintQueryService, SPC.API.Services.FiscalDocumentPdf.CreditNotePrintQueryService>();
builder.Services.AddSingleton<SPC.API.Services.FiscalDocumentPdf.ICreditNotePdfService, CreditNotePdfService>();
builder.Services.AddScoped<SPC.API.Services.FiscalDocumentPdf.IDebitNotePrintQueryService, SPC.API.Services.FiscalDocumentPdf.DebitNotePrintQueryService>();
builder.Services.AddSingleton<SPC.API.Services.FiscalDocumentPdf.IDebitNotePdfService, DebitNotePdfService>();
builder.Services.AddScoped<SPC.API.Services.FiscalDocumentPdf.IQuotePrintQueryService, SPC.API.Services.FiscalDocumentPdf.QuotePrintQueryService>();
builder.Services.AddSingleton<SPC.API.Services.FiscalDocumentPdf.IQuotePdfService, QuotePdfService>();
    builder.Services.AddScoped<IPaymentCommandService, PaymentCommandService>();
builder.Services.AddScoped<IAuxiliaryTablesService, AuxiliaryTablesService>();
builder.Services.Configure<CurrentAccountGuardrailOptions>(
    builder.Configuration.GetSection(CurrentAccountGuardrailOptions.SectionName));

builder.AddApiHardening();

// Swagger/OpenAPI for documentation
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "SPC API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Access token from POST /api/auth/login"
    });
    c.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

// Fail fast on a missing or weak JWT signing key
app.Services.ValidateSpcAuthenticationOptions();

// Enable Swagger UI in development
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SPC API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseApiHardening();

// Apply pending migrations automatically (only for relational databases)
if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
    db.Database.Migrate();

    var catalogVerifier = scope.ServiceProvider.GetRequiredService<IDocumentTypeCatalogVerifier>();
    await catalogVerifier.ValidateRequiredShortCodesAsync();

    await app.Services.InitializeSpcIdentityAsync();
}

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// =============================================
// ROOT ENDPOINT
// =============================================
// Every business route (and / and /api/license) is mapped in this group: GET requires ReadAccess,
// any other method WriteAccess (S4). Routes outside it fall back to ReadAccess.
var business = app.MapGroup(string.Empty).RequireBusinessAuthorization();

business.MapGet("/", (ILicenseService license) => new 
{ 
    sistema = "SPC - Sistema de Gestion Comercial",
    version = "1.0",
    license = license.GetLicenseInfo().Tier,
    endpoints = new[]
    {
        "/api/clientes",
        "/api/productos",
        "/api/stock",
        "/api/invoices",
        "/api/quotes",
        "/api/facturas (legacy)",
        "/api/presupuestos (legacy)",
        "/api/notas-credito",
        "/api/notas-debito",
        "/api/current-accounts",
        "/api/payments",
        "/api/TaxConditions",
        "/api/license"
    }
});

// =============================================
// LICENSE ENDPOINT
// =============================================
business.MapGet("/api/license", (ILicenseService license) =>
{
    var info = license.GetLicenseInfo();
    return Results.Ok(new
    {
        tier = info.Tier,
        customerId = info.CustomerId,
        isValid = info.IsValid,
        expiresAt = info.ExpiresAt,
        features = new
        {
            dualLineCurrentAccount = license.IsFeatureEnabled(Features.DualLineCurrentAccount),
            multiBranch = license.IsFeatureEnabled(Features.MultiBranch)
        }
    });
});

// =============================================
// BUSINESS ENDPOINTS (modular)
// =============================================
business.MapCustomersEndpoints();
business.MapProductsEndpoints();
business.MapStockEndpoints();
business.MapInvoicesEndpoints();
business.MapQuotesEndpoints();
business.MapCreditNotesEndpoints();
business.MapDebitNotesEndpoints();
business.MapCurrentAccountEndpoints();
business.MapPaymentsEndpoints();
business.MapReceivablesEndpoints();
business.MapDeliveryNotesEndpoints();
business.MapAuxiliaryTablesEndpoints();

// Auth routes declare their own rules (anonymous login/refresh, self-service while must_change_password)
app.MapAuthEndpoints();

// User management: outside the business group, AdminOnly on every method (S4)
app.MapUsersEndpoints();


app.Run();

// Make Program accessible to integration tests
public partial class Program { }
