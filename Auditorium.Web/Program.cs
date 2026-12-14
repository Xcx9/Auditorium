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
var builder = WebApplication.CreateBuilder(refreshSchedule ? [] : args);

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

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();