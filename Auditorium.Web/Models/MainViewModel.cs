namespace Auditorium.Web.Models
{
    public class MainViewModel
    {
        public string SearchQuery { get; set; }
        // Группировка по корпусам: Ключ (Корпус 3) -> Список аудиторий
        public Dictionary<string, List<RoomStatusDto>> RoomsByBuilding { get; set; } = new();
    }

    public class RoomStatusDto
    {
        public int Id { get; set; }
        public string Number { get; set; }
        public bool IsOccupied { get; set; }
        public string StatusMessage { get; set; }
    }
}