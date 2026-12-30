using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Alliances;
using GestorReservas.Application.Auth;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Tours;
using GestorReservas.Application.Users;
using GestorReservas.Infrastructure.Persistence;
using GestorReservas.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GestorReservas.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("GestorReservas")
            ?? throw new InvalidOperationException("ConnectionStrings:GestorReservas is not set.");

        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.Configure<JwtOptions>(config.GetSection(JwtOptions.Section));
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<AuthService>();
        services.AddScoped<Catalogs>();
        services.AddScoped<CompanyService>();
        services.AddScoped<UserService>();
        services.AddScoped<AllianceService>();
        services.AddScoped<TourService>();
        services.AddScoped<InclusionService>();
        services.AddScoped<NotificationQueue>();
        services.AddScoped<GestorReservas.Application.Notifications.NotificationDispatcher>();
        services.Configure<Notifications.SmtpOptions>(config.GetSection(Notifications.SmtpOptions.Section));
        if (string.IsNullOrWhiteSpace(config[$"{Notifications.SmtpOptions.Section}:Host"]))
            services.AddSingleton<GestorReservas.Application.Notifications.INotificationSender, Notifications.LogNotificationSender>();
        else
            services.AddSingleton<GestorReservas.Application.Notifications.INotificationSender, Notifications.SmtpNotificationSender>();
        services.AddScoped<ReservationService>();
        services.AddScoped<GestorReservas.Application.Websites.WebsiteService>();
        services.AddScoped<GestorReservas.Application.Websites.WebBookingService>();
        services.AddScoped<GestorReservas.Application.Settlements.SettlementService>();
        services.AddScoped<GestorReservas.Application.Admin.AdminService>();
        services.AddScoped<GestorReservas.Application.Reports.DailyOperationsService>();
        services.AddScoped<SuperAdminBootstrapper>();
        return services;
    }
}
