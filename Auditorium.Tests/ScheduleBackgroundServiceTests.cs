using System.Threading.Channels;
using Auditorium.Core.DTOs;
using Auditorium.Core.Entities;
using Auditorium.Core.Interfaces;
using Auditorium.Core.Services;
using Auditorium.Infrastructure.Data;
using Auditorium.Infrastructure.Time;
using Auditorium.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace Auditorium.Tests;

public sealed class ScheduleBackgroundServiceTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task RefreshesAtStartupAndRecoversOnHourlyTick(bool unexpectedException)
    {
        var time = new ManualTime();
        var parser = new RecordingParser { FailFirst = true, ThrowFirst = unexpectedException };
        await using var fixture = await Fixture.Create(time, parser);
        using var worker = fixture.Worker;
        await worker.StartAsync(CancellationToken.None);
        try
        {
            var first = await parser.Requests.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(first.DetectSemester, Is.True);
            Assert.That(first.Semester, Is.Empty);
            Assert.That(first.From, Is.EqualTo(new DateOnly(2026, 12, 14)));
            Assert.That(first.Through, Is.EqualTo(first.From.AddDays(27)));
            await WaitFor(() => fixture.HasRoom("3101"));
            await WaitFor(() => Task.FromResult(time.TimerCount >= 2));

            time.Advance(TimeSpan.FromHours(1));
            var second = await parser.Requests.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(second.DetectSemester, Is.True);
            await WaitFor(fixture.SuccessfulUpdate);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Test]
    public async Task NeverStartsASecondImportUntilFirstFinishesAndCancelsOnStop()
    {
        var time = new ManualTime();
        var parser = new RecordingParser { Block = true };
        await using var fixture = await Fixture.Create(time, parser);
        using var worker = fixture.Worker;
        await worker.StartAsync(CancellationToken.None);
        await parser.Requests.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        await WaitFor(() => Task.FromResult(time.TimerCount >= 2));
        time.Advance(TimeSpan.FromHours(2));
        Assert.That(parser.Requests.Reader.TryRead(out _), Is.False);
        await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(parser.Cancelled, Is.True);
    }

    [Test]
    public async Task ReleasesDueMarksWithoutUserRequests()
    {
        var time = new ManualTime();
        var parser = new RecordingParser { Block = true };
        await using var fixture = await Fixture.Create(time, parser);
        await fixture.AddMark(time.GetUtcNow().AddSeconds(30));
        using var worker = fixture.Worker;
        await worker.StartAsync(CancellationToken.None);
        await parser.Requests.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            await WaitFor(() => Task.FromResult(time.TimerCount >= 2));
            time.Advance(TimeSpan.FromSeconds(30));
            await WaitFor(fixture.MarkClosedAtDeadline);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    private static async Task WaitFor(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await condition())
            await Task.Delay(20, timeout.Token);
    }

    private sealed class RecordingParser : IScheduleParser
    {
        public Channel<ScheduleLoadRequest> Requests { get; } = Channel.CreateUnbounded<ScheduleLoadRequest>();
        public bool FailFirst { get; init; }
        public bool ThrowFirst { get; init; }
        public bool Block { get; init; }
        public bool Cancelled { get; private set; }
        private int _calls;

        public async Task<ScheduleLoadResult> LoadAndValidate(ScheduleLoadRequest request, CancellationToken cancellationToken)
        {
            Requests.Writer.TryWrite(request);
            if (Block)
            {
                try { await Task.Delay(Timeout.Infinite, cancellationToken); }
                catch (OperationCanceledException) { Cancelled = true; throw; }
            }
            if (++_calls == 1 && FailFirst)
            {
                if (ThrowFirst) throw new InvalidOperationException("Test failure");
                return new ScheduleLoadResult.Failed(ScheduleLoadError.SourceUnavailable, "Test network failure");
            }
            var room = new Room("1101");
            room.ScheduleDates.Add(request.From);
            return new ScheduleLoadResult.Loaded([new RoomSchedule(11, room, [])]);
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "auditorium-worker-" + Guid.NewGuid());
        private ServiceProvider _services = null!;
        private readonly ManualTime _time;
        public ScheduleBackgroundService Worker { get; private set; } = null!;
        private DateTimeOffset _deadline;

        private Fixture(ManualTime time) => _time = time;

        public static async Task<Fixture> Create(ManualTime time, RecordingParser parser)
        {
            var fixture = new Fixture(time);
            Directory.CreateDirectory(fixture._directory);
            var services = new ServiceCollection();
            services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite($"Data Source={Path.Combine(fixture._directory, "test.db")};Pooling=False"));
            services.AddSingleton<IClock>(new MoscowClock(time));
            services.AddSingleton<IScheduleParser>(parser);
            services.AddScoped<IScheduleSnapshotStore, ScheduleSnapshotStore>();
            services.AddScoped<ICampusStore, CampusStore>();
            services.AddScoped<ScheduleUpdater>();
            services.AddScoped<CampusService>();
            fixture._services = services.BuildServiceProvider();
            await using var db = fixture.Open();
            await db.Database.EnsureCreatedAsync();
            db.Rooms.Add(new Room("3101"));
            await db.SaveChangesAsync();
            fixture.Worker = new ScheduleBackgroundService(
                fixture._services.GetRequiredService<IServiceScopeFactory>(), time,
                NullLogger<ScheduleBackgroundService>.Instance);
            return fixture;
        }

        private AppDbContext Open() => _services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();
        public async Task<bool> HasRoom(string number)
        {
            await using var db = Open();
            return await db.Rooms.AnyAsync(room => room.Number == number);
        }
        public async Task<bool> SuccessfulUpdate()
        {
            await using var db = Open();
            return await db.ScheduleImportStates.AnyAsync(state => !state.UpdateFailed && state.LastSuccessfulUpdate == _time.GetUtcNow());
        }
        public async Task AddMark(DateTimeOffset deadline)
        {
            _deadline = deadline;
            await using var db = Open();
            var user = new User("alice", "testhash");
            db.Users.Add(user);
            await db.SaveChangesAsync();
            var mark = new OccupancyMark((await db.Rooms.SingleAsync()).Id, user.Id, _time.GetUtcNow());
            mark.SetAutoReleaseAt(deadline);
            db.OccupancyMarks.Add(mark);
            await db.SaveChangesAsync();
        }
        public async Task<bool> MarkClosedAtDeadline()
        {
            await using var db = Open();
            return await db.OccupancyMarks.AnyAsync(mark => mark.ClosedAt == _deadline);
        }
        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync();
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
        private readonly List<ManualTimer> _timers = [];
        public int TimerCount { get { lock (_timers) return _timers.Count; } }
        public override DateTimeOffset GetUtcNow() => _now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state, dueTime, period);
            lock (_timers) _timers.Add(timer);
            return timer;
        }
        public void Advance(TimeSpan by)
        {
            _now += by;
            ManualTimer[] timers;
            lock (_timers) timers = _timers.ToArray();
            foreach (var timer in timers) timer.FireIfDue();
        }
        private sealed class ManualTimer : ITimer
        {
            private readonly ManualTime _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private DateTimeOffset _next;
            private TimeSpan _period;
            private bool _disposed;
            public ManualTimer(ManualTime owner, TimerCallback callback, object? state, TimeSpan due, TimeSpan period)
            {
                _owner = owner; _callback = callback; _state = state;
                Change(due, period);
            }
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _next = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : _owner._now + dueTime;
                _period = period;
                return !_disposed;
            }
            public void FireIfDue()
            {
                if (_disposed || _next > _owner._now) return;
                _next = _period == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : _owner._now + _period;
                _callback(_state);
            }
            public void Dispose() => _disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
