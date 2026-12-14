using Microsoft.AspNetCore.DataProtection;
using System.Diagnostics;
using System.Reflection;
using Auditorium.Web.Services;
using Auditorium.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Auditorium.Infrastructure.Scheduling;
using Auditorium.Core.DTOs;
using Auditorium.Core.Interfaces;
using Auditorium.Infrastructure.Time;
using Auditorium.Core.Services;
using Auditorium.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

var refreshSchedule = args.FirstOrDefault() == "refresh-schedule";
var desktopBuild = typeof(Program).Assembly
    .GetCustomAttributes<AssemblyMetadataAttribute>()
    .Any(attribute => attribute.Key == "DesktopBuild" && attribute.Value == "true");
var desktopMode = desktopBuild && !refreshSchedule;
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = refreshSchedule ? [] : args,
    ContentRootPath = desktopBuild ? AppContext.BaseDirectory : null
});

if (desktopBuild)
{
    var dataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Auditorium");
    Directory.CreateDirectory(dataDirectory);
    var databasePath = Path.Combine(dataDirectory, "auditorium.db");
    builder.Configuration["ConnectionStrings:DefaultConnection"] =
        new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
    builder.WebHost.UseUrls("http://127.0.0.1:5053");
    builder.Services.AddDataProtection().PersistKeysToFileSystem(
        new DirectoryInfo(Path.Combine(dataDirectory, "keys")));
}

builder.Services.AddControllersWithViews();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options => {
    options.LoginPath = "/Account/Login";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddAuthorization();
builder.Services.AddHttpClient<IScheduleParser, ScheduleParser>(client =>
    client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, MoscowClock>();
builder.Services.AddScoped<ICampusStore, CampusStore>();
builder.Services.AddScoped<CampusService>();
builder.Services.AddScoped<IScheduleSnapshotStore, ScheduleSnapshotStore>();
builder.Services.AddScoped<ScheduleUpdater>();
if (!refreshSchedule && builder.Configuration.GetValue("BackgroundTasks:Enabled", true))
{
    builder.Services.AddSingleton<ScheduleBackgroundService>();
    builder.Services.AddHostedService(provider => provider.GetRequiredService<ScheduleBackgroundService>());
}

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlite(
        builder.Configuration.GetConnectionString("DefaultConnection")));

await using var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (refreshSchedule)
{
    if (args.Length != 4 || !DateOnly.TryParseExact(args[2], "yyyy-MM-dd", out var from) ||
        !DateOnly.TryParseExact(args[3], "yyyy-MM-dd", out var through))
    {
        Console.Error.WriteLine("Использование: refresh-schedule <семестр> <ГГГГ-ММ-ДД> <ГГГГ-ММ-ДД>");
        Environment.ExitCode = 2;
        return;
    }

    await using var scope = app.Services.CreateAsyncScope();
    var updater = scope.ServiceProvider.GetRequiredService<ScheduleUpdater>();
    var result = await updater.Refresh(new ScheduleLoadRequest(args[1], from, through));
    if (result.Succeeded)
        Console.WriteLine("Расписание сохранено.");
    else
    {
        Console.Error.WriteLine(result.Error);
        Environment.ExitCode = 1;
    }

    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

if (!desktopMode)
    app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

if (desktopMode)
{
    app.Lifetime.ApplicationStarted.Register(() => _ = OpenDesktopBrowser());

    async Task OpenDesktopBrowser()
    {
        try
        {
            var background = app.Services.GetService<ScheduleBackgroundService>();
            if (background is not null)
                await background.InitialRefreshCompleted.WaitAsync(app.Lifetime.ApplicationStopping);
            Process.Start(new ProcessStartInfo("http://127.0.0.1:5053") { UseShellExecute = true });
        }
        catch (OperationCanceledException) when (app.Lifetime.ApplicationStopping.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error)
        {
            app.Logger.LogWarning(error, "Откройте http://127.0.0.1:5053 в браузере.");
        }
    }
}

app.Run();