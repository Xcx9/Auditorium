using Auditorium.Core.Entities;
using NUnit.Framework;

namespace Auditorium.Tests.Unit;

public sealed class LessonTests
{
    private static readonly DateTimeOffset Start =
        new(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(3));

    [TestCase(-1, false)]
    [TestCase(0, true)]
    [TestCase(1, true)]
    [TestCase(5399, true)]
    [TestCase(5400, false)]
    [TestCase(5401, false)]
    public void IsActiveAtRespectsStartInclusiveAndEndExclusive(int seconds, bool expected)
    {
        // Arrange
        var lesson = new Lesson(7, Start, Start.AddMinutes(90));

        // Act
        var actual = lesson.IsActiveAt(Start.AddSeconds(seconds));

        // Assert
        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase(-1, true)]
    [TestCase(0, false)]
    [TestCase(1, false)]
    public void NextStartAfterReturnsOnlyFutureStart(int seconds, bool expected)
    {
        var lesson = new Lesson(7, Start, Start.AddMinutes(90));

        var next = lesson.NextStartAfter(Start.AddSeconds(seconds));

        Assert.That(next, Is.EqualTo(expected ? Start : (DateTimeOffset?)null));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void ConstructorRejectsNonPositiveDuration(int durationSeconds)
    {
        Assert.Throws<ArgumentException>(() =>
            new Lesson(7, Start, Start.AddSeconds(durationSeconds)));
    }

    [Test]
    public void ConstructorWithRoomPreservesRoomAndInterval()
    {
        var room = new Room("3101");
        var end = Start.AddMinutes(90);

        var lesson = new Lesson(room, Start, end);

        Assert.Multiple(() =>
        {
            Assert.That(lesson.Room, Is.SameAs(room));
            Assert.That(lesson.RoomId, Is.EqualTo(room.Id));
            Assert.That(lesson.StartsAt, Is.EqualTo(Start));
            Assert.That(lesson.EndsAt, Is.EqualTo(end));
        });
    }

    [Test]
    public void IsActiveAtComparesInstantsAcrossOffsets()
    {
        var lesson = new Lesson(7, Start, Start.AddMinutes(90));

        var actual = lesson.IsActiveAt(Start.ToUniversalTime());

        Assert.That(actual, Is.True);
    }
}
