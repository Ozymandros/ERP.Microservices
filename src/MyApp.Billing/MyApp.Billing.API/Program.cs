using MyApp.Billing.Application.Contracts.Ports;
using MyApp.Billing.Application.Contracts.Services;
using MyApp.Billing.Application.DependencyInjection;
using MyApp.Billing.Application.Mapping;
using MyApp.Billing.Application.Services;
using MyApp.Billing.Infrastructure.Adapters;
using MyApp.Billing.Domain.Repositories;
using MyApp.Billing.Infrastructure.Persistence;
using MyApp.Billing.Infrastructure.Repositories;
using MyApp.Shared.Domain.Repositories;
using MyApp.Shared.Infrastructure.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.AddRedisDistributedCache("cache");

builder.AddServiceDefaults(new MicroserviceConfigurationOptions
{
    ServiceName = "MyApp.Billing.API",
    ConnectionStringKey = "billingdb",
    DbContextType = typeof(BillingDbContext),
    AutoMapperAssembly = typeof(BillingMappingProfile).Assembly,
    ConfigureServiceDependencies = services =>
    {
        // Register repositories
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<ICreditNoteRepository, CreditNoteRepository>();
        services.AddScoped<ISupplierInvoiceRepository, SupplierInvoiceRepository>();

        services.AddScoped<IUnitOfWork>(sp =>
            new BillingEfUnitOfWork(sp.GetRequiredService<BillingDbContext>()));

        services.AddScoped<ISalesOrderLookupPort, SalesOrderLookupAdapter>();
        services.AddBillingApplication();

        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<ISupplierInvoiceService, SupplierInvoiceService>();
    }
});

var app = builder.Build();

app.UseServiceDefaults();

await app.RunAsync();
