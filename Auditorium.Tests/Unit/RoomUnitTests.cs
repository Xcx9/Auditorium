using Auditorium.Core.Entities;
using Auditorium.Core.Services;
using NUnit.Framework;

namespace Auditorium.Tests.Unit;

public sealed class RoomUnitTests
{
    private static readonly DateOnly Today = new(2026, 11, 30);

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void StatusRequiresCoverageAndUsesOccupancy(bool covered, bool occupied)
    {
        var room = new Room("3101");
        room.ApplySchedule(10, "3101", covered ? [Today] : []);

        var actual = room.Status(Today, occupied);

        RoomState? expected = covered ? occupied ? RoomState.Busy : RoomState.Free : null;
        Assert.That(actual, Is.EqualTo(expected));
    }

    [Test]
    public void ApplyScheduleSortsAndDeduplicatesDates()
    {
        var room = new Room("3101");

        room.ApplySchedule(10, "4102", [Today.AddDays(1), Today, Today]);

        Assert.Multiple(() =>
        {
            Assert.That(room.SourceScheduleCode, Is.EqualTo(10));
            Assert.That(room.GetScheduleDates(), Is.EqualTo(new[] { Today, Today.AddDays(1) }));
            Assert.That(room.FullName(), Is.EqualTo("4102"));
            Assert.That(room.BuildingNumber(), Is.EqualTo(4));
            Assert.That(room.FloorNumber(), Is.EqualTo(1));
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(11)]
    public void ApplyScheduleRejectsInvalidOrChangedSourceWithoutChangingState(int sourceCode)
    {
        var room = new Room("3101");
        room.ApplySchedule(10, "3101", [Today]);

        Assert.Throws<ArgumentException>(() => room.ApplySchedule(sourceCode, "4102", []));
        Assert.Multiple(() =>
        {
            Assert.That(room.Number, Is.EqualTo("3101"));
            Assert.That(room.SourceScheduleCode, Is.EqualTo(10));
            Assert.That(room.ScheduleDates, Is.EqualTo(new[] { Today }));
        });
    }

    [Test]
    public void ApplyScheduleWithSameSourceReplacesCoverage()
    {
        var room = new Room("3101");
        room.ApplySchedule(10, "3101", [Today]);

        room.ApplySchedule(10, "4102", [Today.AddDays(1)]);

        Assert.That(room.Status(Today, false), Is.Null);
        Assert.That(room.Status(Today.AddDays(1), false), Is.EqualTo(RoomState.Free));
    }

    [TestCase(19, true)]
    [TestCase(20, true)]
    [TestCase(21, false)]
    public void NumberValidationRespectsMaximumLength(int length, bool expected)
    {
        var number = "3101" + new string('а', length - 4);

        var valid = Room.IsValidNumber(number);

        Assert.That(valid, Is.EqualTo(expected));
    }
}
