using Auditorium.Web.Models;
using Auditorium.Core.DTOs;
using Auditorium.Core.Services;
using Auditorium.Core.Interfaces;
using Auditorium.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using System.Diagnostics;
namespace Auditorium.Web.Controllers;
public class HomeController(CampusService campus, ICampusStore store, IClock clock, AppDbContext db) : Controller
{
    public async Task<IActionResult> Index(string? q, int? building, int? floor, string? status)
    {
        status ??= "all";
        if (!ModelState.IsValid || building is not (null or 1 or 3 or 4) ||
            floor is < 0 or > 9 || status is not ("all" or "free" or "busy" or "unknown"))
        {
            TempData["Notice"] = "Некорректные параметры поиска. Выберите значения из списка фильтров.";
            return RedirectToAction(nameof(Index));
        }

        var query = q?.Trim() ?? "";
        return await ReadScheduleSnapshot(async now =>
        {
            var all = await campus.GetRoomsAt(now);
            var next = await db.ScheduleEntries.AsNoTracking()
                .Where(lesson => lesson.StartsAt > now)
                .GroupBy(lesson => lesson.RoomId)
                .Select(group => new { RoomId = group.Key, StartsAt = group.Min(lesson => lesson.StartsAt) })
                .ToDictionaryAsync(lesson => lesson.RoomId, lesson => lesson.StartsAt);

            var rooms = all
                .Where(info => info.Room.Number.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && (!building.HasValue || info.Room.BuildingNumber() == building)
                    && (!floor.HasValue || info.Room.FloorNumber() == floor)
                    && (status switch
                    {
                        "free" => info.State == RoomState.Free,
                        "busy" => info.State == RoomState.Busy,
                        "unknown" => info.State == null,
                        _ => true
                    }))
                .OrderBy(info => info.State == RoomState.Free ? 0 : info.State == RoomState.Busy ? 1 : 2)
                .ThenBy(info => info.Room.Number)
                .Select(info => new RoomCard(info,
                    next.TryGetValue(info.Room.Id, out var start) ? start.ToOffset(now.Offset) : null))
                .ToList();

            var mark = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
                ? await store.GetActiveMarkByIdAsync(userId)
                : null;
            var scheduleState = await store.GetScheduleStateAsync();
            return View(new CampusViewModel(
                rooms, all.Count(info => info.State == RoomState.Free),
                all.Count(info => info.State == RoomState.Busy), all.Count(info => info.State == null), all.Count,
                all.Select(info => info.Room.BuildingNumber()).Where(number => number > 0).Distinct().Order().ToList(),
                all.Select(info => info.Room.FloorNumber()).Distinct().Order().ToList(),
                query, building, floor, status, now, mark, scheduleState));
        });
    }

    public Task<IActionResult> Room(int id) => ReadScheduleSnapshot(async now =>
    {
        var room = await campus.GetRoomAt(id, now);
        if (room is null)
            return NotFound();

        var from = new DateTimeOffset(now.Date, now.Offset);
        var end = from.AddDays(1);
        var lessons = await db.ScheduleEntries.AsNoTracking()
            .Where(lesson => lesson.RoomId == id && lesson.StartsAt < end && lesson.EndsAt > from)
            .OrderBy(lesson => lesson.StartsAt)
            .ToListAsync();
        return View(new RoomDetails(room.RoomInfo, lessons, now));
    });

    private async Task<IActionResult> ReadScheduleSnapshot(Func<DateTimeOffset, Task<IActionResult>> read)
    {
        var now = clock.Now;
        await campus.ReleaseDueMarks(now);
        await db.Database.OpenConnectionAsync();
        try
        {
            // Отложенная транзакция читает единый снимок без резервирования блокировки записи.
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await using var transaction = connection.BeginTransaction(deferred: true);
            await using var attachedTransaction = await db.Database.UseTransactionAsync(transaction);
            var result = await read(now);
            await transaction.CommitAsync();
            return result;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Occupy(int id)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Challenge();
        if (!ModelState.IsValid || id <= 0)
        {
            TempData["Notice"] = "Некорректный идентификатор аудитории.";
            return RedirectToAction(nameof(Index));
        }

        var result = await campus.CreateMark(userId, id);
        TempData["Notice"] = result.Message;
        return result.Code == CampusOperationCode.RoomNotFound
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Room), new { id });
    }
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Release(int id)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Challenge();
        TempData["Notice"] = !ModelState.IsValid || id <= 0
            ? "Некорректный идентификатор отметки занятости."
            : (await campus.CancelMark(userId, id)).Message;
        return RedirectToAction(nameof(Index));
    }
    public IActionResult Privacy() => View();
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
