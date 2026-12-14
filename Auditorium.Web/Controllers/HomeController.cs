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
        var all = await campus.GetRooms();
        q = q?.Trim() ?? ""; status ??= "all";
        var now = clock.Now;
        var future = await db.ScheduleEntries.AsNoTracking().Where(x => x.StartsAt > now).Select(x => new { x.RoomId, x.StartsAt }).ToListAsync();
        var next = future.GroupBy(x => x.RoomId).ToDictionary(g => g.Key, g => g.Min(x => x.StartsAt));
        var rooms = all.Where(x => x.Room.Number.Contains(q, StringComparison.OrdinalIgnoreCase) && (!building.HasValue || x.Room.BuildingNumber() == building) && (!floor.HasValue || x.Room.FloorNumber() == floor) && (status switch { "free" => x.State == RoomState.Free, "busy" => x.State == RoomState.Busy, "unknown" => x.State == null, _ => true })).OrderBy(x => x.State == RoomState.Free ? 0 : x.State == RoomState.Busy ? 1 : 2).ThenBy(x => x.Room.Number).Select(x => new RoomCard(x, next.TryGetValue(x.Room.Id, out var start) ? start.ToOffset(now.Offset) : null)).ToList();
        var mark = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? await store.GetActiveMarkByIdAsync(userId) : null;
        var updated = await db.ScheduleImportStates.AsNoTracking().Select(x => x.LastSuccessfulUpdate).FirstOrDefaultAsync();
        return View(new CampusViewModel(rooms, all.Count(x => x.State == RoomState.Free), all.Count(x => x.State == RoomState.Busy), all.Count(x => x.State == null), all.Count, all.Select(x => x.Room.BuildingNumber()).Where(x => x > 0).Distinct().Order().ToList(), all.Select(x => x.Room.FloorNumber()).Where(x => x > 0).Distinct().Order().ToList(), q, building, floor, status, now, mark, updated?.ToOffset(now.Offset)));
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
