using Auditorium.Core.DTOs;
using Auditorium.Core.Services;
using Auditorium.Core.Entities;
namespace Auditorium.Web.Models;
public sealed record RoomCard(RoomStatusInfo Info, DateTimeOffset? Next);
public sealed record CampusViewModel(List<RoomCard> Rooms, int Free, int Busy, int Unknown, int Total, List<int> Buildings, List<int> Floors, string Query, int? Building, int? Floor, string Status, DateTimeOffset Now, OccupancyMark? Mark, ScheduleSnapshotState ScheduleState);
public sealed record RoomDetails(RoomStatusInfo Info, List<Lesson> Lessons, DateTimeOffset Now);
