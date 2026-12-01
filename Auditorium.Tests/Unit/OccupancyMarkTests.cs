using Auditorium.Core.Entities;
using NUnit.Framework;

namespace Auditorium.Tests.Unit;

public sealed class OccupancyMarkTests
{
    private static readonly DateTimeOffset Created =
        new(2026, 11, 30, 9, 0, 0, TimeSpan.FromHours(3));

    [Test]
    public void NewMarkIsActiveWithoutDeadline()
    {
        var mark = new OccupancyMark(7, 9, Created);

        Assert.Multiple(() =>
        {
            Assert.That(mark.RoomId, Is.EqualTo(7));
            Assert.That(mark.UserId, Is.EqualTo(9));
            Assert.That(mark.CreatedAt, Is.EqualTo(Created));
            Assert.That(mark.ClosedAt, Is.Null);
            Assert.That(mark.AutoReleaseAt, Is.Null);
        });
    }

    [TestCase(-1)]
    [TestCase(0)]
    public void SetAutoReleaseAtRejectsDeadlineAtOrBeforeCreation(int seconds)
    {
        var mark = new OccupancyMark(7, 9, Created);

        Assert.Throws<ArgumentException>(() => mark.SetAutoReleaseAt(Created.AddSeconds(seconds)));
        Assert.That(mark.AutoReleaseAt, Is.Null);
    }

    [Test]
    public void SetAutoReleaseAtCanSetAndClearFutureDeadline()
    {
        var mark = new OccupancyMark(7, 9, Created);
        var deadline = Created.AddHours(1);

        mark.SetAutoReleaseAt(deadline);
        Assert.That(mark.AutoReleaseAt, Is.EqualTo(deadline));
        mark.SetAutoReleaseAt(null);

        Assert.That(mark.AutoReleaseAt, Is.Null);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void CloseAcceptsCreationOrLaterInstant(int seconds)
    {
        var mark = new OccupancyMark(7, 9, Created);

        mark.Close(Created.AddSeconds(seconds));

        Assert.That(mark.ClosedAt, Is.EqualTo(Created.AddSeconds(seconds)));
    }

    [Test]
    public void CloseRejectsInstantBeforeCreation()
    {
        var mark = new OccupancyMark(7, 9, Created);

        Assert.Throws<ArgumentException>(() => mark.Close(Created.AddSeconds(-1)));
        Assert.That(mark.ClosedAt, Is.Null);
    }

    [Test]
    public void RepeatedClosePreservesFirstClosingTime()
    {
        var mark = new OccupancyMark(7, 9, Created);
        mark.Close(Created.AddMinutes(10));

        mark.Close(Created.AddMinutes(20));

        Assert.That(mark.ClosedAt, Is.EqualTo(Created.AddMinutes(10)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void IncompleteCoveragePreservesKnownDeadlineWhenReplacementIsLaterOrMissing(bool hasNewLesson)
    {
        var mark = new OccupancyMark(7, 9, Created);
        var known = Created.AddHours(1);
        mark.SetAutoReleaseAt(known);
        DateTimeOffset? replacement = hasNewLesson ? Created.AddHours(2) : null;

        mark.ApplySchedule(replacement, false, Created.AddMinutes(10));

        Assert.That(mark.AutoReleaseAt, Is.EqualTo(known));
        Assert.That(mark.ClosedAt, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EarlierLessonMovesDeadlineRegardlessOfCoverage(bool covered)
    {
        var mark = new OccupancyMark(7, 9, Created);
        mark.SetAutoReleaseAt(Created.AddHours(2));
        var earlier = Created.AddHours(1);

        mark.ApplySchedule(earlier, covered, Created.AddMinutes(10));

        Assert.That(mark.AutoReleaseAt, Is.EqualTo(earlier));
        Assert.That(mark.ClosedAt, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CompleteCoverageCanReplaceOrRemoveOldDeadline(bool hasNewLesson)
    {
        var mark = new OccupancyMark(7, 9, Created);
        mark.SetAutoReleaseAt(Created.AddHours(1));
        DateTimeOffset? replacement = hasNewLesson ? Created.AddHours(2) : null;

        mark.ApplySchedule(replacement, true, Created.AddMinutes(10));

        Assert.That(mark.AutoReleaseAt, Is.EqualTo(replacement));
        Assert.That(mark.ClosedAt, Is.Null);
    }

    [TestCase(0)]
    [TestCase(600)]
    public void ApplyScheduleClosesAtKnownDeadlineEvenWhenHandledLate(int delaySeconds)
    {
        var mark = new OccupancyMark(7, 9, Created);
        var deadline = Created.AddHours(1);
        mark.SetAutoReleaseAt(deadline);

        mark.ApplySchedule(Created.AddHours(2), true, deadline.AddSeconds(delaySeconds));

        Assert.That(mark.ClosedAt, Is.EqualTo(deadline));
    }

    [Test]
    public void ApplyScheduleClosesAtNewLessonThatAlreadyStarted()
    {
        var mark = new OccupancyMark(7, 9, Created);
        var lessonStart = Created.AddMinutes(20);

        mark.ApplySchedule(lessonStart, true, Created.AddMinutes(30));

        Assert.That(mark.ClosedAt, Is.EqualTo(lessonStart));
    }

    [Test]
    public void ApplyScheduleLeavesClosedMarkUnchanged()
    {
        var mark = new OccupancyMark(7, 9, Created);
        var deadline = Created.AddHours(1);
        mark.SetAutoReleaseAt(deadline);
        mark.Close(Created.AddMinutes(10));

        mark.ApplySchedule(Created.AddHours(2), true, Created.AddMinutes(30));

        Assert.That(mark.ClosedAt, Is.EqualTo(Created.AddMinutes(10)));
        Assert.That(mark.AutoReleaseAt, Is.EqualTo(deadline));
    }

    [Test]
    public void ApplyScheduleWithoutLessonsKeepsMarkActive()
    {
        var mark = new OccupancyMark(7, 9, Created);

        mark.ApplySchedule(null, true, Created.AddDays(1));

        Assert.That(mark.AutoReleaseAt, Is.Null);
        Assert.That(mark.ClosedAt, Is.Null);
    }
}
