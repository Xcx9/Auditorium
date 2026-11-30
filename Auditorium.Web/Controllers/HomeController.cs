using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Auditorium.Web.Models;

namespace Auditorium.Web.Controllers
{
    [Authorize] // Доступ только после входа
    public class HomeController : Controller
    {
        public IActionResult Index(string search)
        {
            // ==========================================
            // ЗАГЛУШКА (MOCK DATA)
            // Позже бэкендеры заменят это на вызов из БД
            // ==========================================
            var allRooms = new List<RoomStatusDto>
            {
                new() { Id = 1, Number = "3102а л ПМТ", IsOccupied = true, StatusMessage = "Занята. 3-я пара с 12:00 до 13:50" },
                new() { Id = 2, Number = "3104 м", IsOccupied = false, StatusMessage = "Свободна. Следующая пара с 14:00 до 15:30" },
                new() { Id = 3, Number = "3107 м", IsOccupied = false, StatusMessage = "Свободна до конца дня" },
                new() { Id = 4, Number = "3120а", IsOccupied = false, StatusMessage = "Свободна. Следующая пара с 14:00" },
                new() { Id = 5, Number = "31206", IsOccupied = true, StatusMessage = "Занята. 2-я пара с 10:15 до 11:50" },
                new() { Id = 6, Number = "3201л МПСУ", IsOccupied = false, StatusMessage = "Свободна" },
                new() { Id = 7, Number = "3202л МПСУ", IsOccupied = true, StatusMessage = "Занята. 1-я пара с 09:00 до 10:35" },
                new() { Id = 8, Number = "3205 МПСУ", IsOccupied = false, StatusMessage = "Свободна" },
                new() { Id = 9, Number = "3208л МПСУ", IsOccupied = false, StatusMessage = "Свободна" },
                new() { Id = 10, Number = "4307", IsOccupied = true, StatusMessage = "Занята. 3-я пара с 12:00 до 13:50" }
            };

            // Логика поиска по части номера
            if (!string.IsNullOrEmpty(search))
            {
                allRooms = allRooms.Where(r => r.Number.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            // Группируем: если номер начинается на "3", то это Корпус 3.
            var model = new MainViewModel
            {
                SearchQuery = search,
                RoomsByBuilding = allRooms
                    .GroupBy(r => $"Корпус {r.Number[0]}")
                    .ToDictionary(g => g.Key, g => g.ToList())
            };

            return View(model);
        }

        [HttpPost]
        public IActionResult MarkOccupied(int roomId)
        {
            // ЗАГЛУШКА: Здесь бэкендеры должны вызывать метод сохранения в БД.
            TempData["Success"] = "Аудитория успешно отмечена как занятая!";
            return RedirectToAction(nameof(Index));
        }

        public IActionResult Settings()
        {
            return View();
        }
    }
}