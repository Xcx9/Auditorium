using Auditorium.Core.DTOs;
using Auditorium.Core.Interfaces;
using Auditorium.Core.Services;

namespace Auditorium.Web.Services;

public sealed class ScheduleBackgroundService(
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    ILogger<ScheduleBackgroundService> logger) : BackgroundService
{
    private readonly TaskCompletionSource _initialRefresh = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task InitialRefreshCompleted => _initialRefresh.Task;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.WhenAll(UpdateSchedule(stoppingToken), ReleaseMarks(stoppingToken));

    private async Task UpdateSchedule(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), timeProvider);
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var clock = scope.ServiceProvider.GetRequiredService<IClock>();
                    var today = clock.Today;
                    var request = new ScheduleLoadRequest(string.Empty, today, today.AddDays(27))
                    {
                        DetectSemester = true
                    };
                    var updater = scope.ServiceProvider.GetRequiredService<ScheduleUpdater>();
                    logger.LogInformation("Загрузка расписания с {From} по {Through}.", request.From, request.Through);
                    var result = await updater.Refresh(request, stoppingToken);
                    if (result.Succeeded)
                        logger.LogInformation("Расписание обновлено.");
                    else
                        logger.LogWarning("Расписание не обновлено: {Error}", result.Error);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception error)
                {
                    logger.LogError(error, "Ошибка фонового обновления расписания. Следующая попытка через час.");
                }
                finally
                {
                    _initialRefresh.TrySetResult();
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Завершение приложения отменяет ожидание следующего обновления.
        }
    }

    private async Task ReleaseMarks(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), timeProvider);
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<CampusService>().ReleaseDueMarks();
                }
                catch (Exception error)
                {
                    logger.LogError(error, "Не удалось обработать автоматическое снятие отметок.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Завершение приложения отменяет ожидание таймера.
        }
    }
}
