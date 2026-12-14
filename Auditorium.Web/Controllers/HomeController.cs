using Auditorium.Web.Models;
using Auditorium.Core.Services;
using Auditorium.Core.Interfaces;
using Auditorium.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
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

        var all = await campus.GetRooms();
        q = q?.Trim() ?? "";
        var now = clock.Now;
        var next = await db.ScheduleEntries.AsNoTracking()
            .Where(lesson => lesson.StartsAt > now)
            .GroupBy(lesson => lesson.RoomId)
            .Select(group => new { RoomId = group.Key, StartsAt = group.Min(lesson => lesson.StartsAt) })
            .ToDictionaryAsync(lesson => lesson.RoomId, lesson => lesson.StartsAt);
        var rooms = all.Where(x => x.Room.Number.Contains(q, StringComparison.OrdinalIgnoreCase) && (!building.HasValue || x.Room.BuildingNumber() == building) && (!floor.HasValue || x.Room.FloorNumber() == floor) && (status switch { "free" => x.State == RoomState.Free, "busy" => x.State == RoomState.Busy, "unknown" => x.State == null, _ => true })).OrderBy(x => x.State == RoomState.Free ? 0 : x.State == RoomState.Busy ? 1 : 2).ThenBy(x => x.Room.Number).Select(x => new RoomCard(x, next.TryGetValue(x.Room.Id, out var start) ? start.ToOffset(now.Offset) : null)).ToList();
        var mark = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? await store.GetActiveMarkByIdAsync(userId) : null;
        var scheduleState = await store.GetScheduleStateAsync();
        return View(new CampusViewModel(rooms, all.Count(x => x.State == RoomState.Free), all.Count(x => x.State == RoomState.Busy), all.Count(x => x.State == null), all.Count, all.Select(x => x.Room.BuildingNumber()).Where(x => x > 0).Distinct().Order().ToList(), all.Select(x => x.Room.FloorNumber()).Distinct().Order().ToList(), q, building, floor, status, now, mark, scheduleState));
    }
    public async Task<IActionResult> Room(int id)
    {
        var room = await campus.GetRoom(id); if (room is null) return NotFound();
        var now = clock.Now; var from = new DateTimeOffset(now.Date, now.Offset); var end = from.AddDays(1);
        var lessons = await db.ScheduleEntries.AsNoTracking().Where(x => x.RoomId == id && x.StartsAt < end && x.EndsAt > from).OrderBy(x => x.StartsAt).ToListAsync();
        return View(new RoomDetails(room.RoomInfo, lessons, now));
    }
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Occupy(int id)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Challenge();
        TempData["Notice"] = (await campus.CreateMark(userId, id)).Message; return RedirectToAction(nameof(Room), new { id });
    }
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Release(int id)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Challenge();
        TempData["Notice"] = (await campus.CancelMark(userId, id)).Message; return RedirectToAction(nameof(Index));
    }
    public IActionResult Privacy() => View();
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
