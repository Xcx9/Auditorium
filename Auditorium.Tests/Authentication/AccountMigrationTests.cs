using NUnit.Framework;
using NUnit.Framework.Legacy;
using Auditorium.Core.Entities;
using Auditorium.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Auditorium.Tests.Authentication;

public sealed class AccountMigrationTests
{
    [Test]
    public async Task Fresh_database_migrates_and_snapshot_matches_model()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        ClassicAssert.IsFalse(db.Database.HasPendingModelChanges());
        await db.Database.MigrateAsync();
        db.Users.Add(new User("alice", new IdentityPasswordHasher().Hash("password1")));
        await db.SaveChangesAsync();
        await db.Database.MigrateAsync();
        Assert.That(await db.Users.ToListAsync(), Has.Exactly(1).Items);
        ClassicAssert.IsEmpty(await db.Database.GetPendingMigrationsAsync());
        var integrity = await db.Database.SqlQueryRaw<string>("PRAGMA integrity_check").ToListAsync();
        ClassicAssert.AreEqual("ok", integrity.Single());
    }

    [Test]
    public async Task Historical_schedule_rows_and_relations_survive_upgrade()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        await db.GetService<IMigrator>().MigrateAsync("20260930130609_AddAudiencesTable");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Audiences (Id, Name) VALUES (7, '101');
            INSERT INTO Lessons (Id, AudienceId, Subject, GroupName, Semester)
            VALUES (11, 7, 'Алгоритмы', 'ПИН-311', '2026');
            """);
        await db.Database.MigrateAsync();
        await db.Database.MigrateAsync();
        var rows = await db.Database.SqlQueryRaw<string>(
            "SELECT Subject || ':' || GroupName || ':' || Semester || ':' || LegacyAudiences.Name AS Value FROM LegacyLessons JOIN LegacyAudiences ON LegacyLessons.AudienceId=LegacyAudiences.Id").ToListAsync();
        ClassicAssert.AreEqual("Алгоритмы:ПИН-311:2026:101", rows.Single());
        ClassicAssert.IsEmpty(await db.Database.SqlQueryRaw<ForeignKeyProblem>("PRAGMA foreign_key_check").ToListAsync());
        ClassicAssert.IsEmpty(await db.ScheduleEntries.ToListAsync());
    }

    [Test]
    public async Task Case_conflict_blocks_upgrade_without_data_loss_and_allows_retry()
    {
        using var database = new TestDatabase();
        await using var db = database.Open();
        await db.GetService<IMigrator>().MigrateAsync("20261108130929_MapRoomsByScheduleCode");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Users (Id, Login, PasswordHash) VALUES
                (1, 'Alice', 'first-hash'), (2, 'alice', 'second-hash');
            INSERT INTO Rooms (Id, Number, ScheduleDates) VALUES (1, '3101', '[]');
            INSERT INTO OccupancyMarks (Id, RoomId, UserId, CreatedAt)
                VALUES (1, 1, 2, 1);
            """);

        var error = Assert.ThrowsAsync<SqliteException>(async () => await db.Database.MigrateAsync());
        Assert.That(error!.SqliteErrorCode, Is.EqualTo(19));
        Assert.That(error.Message, Does.Contain("Duplicate_logins_differ_only_by_case"));
        Assert.That(await db.Users.AsNoTracking().OrderBy(user => user.Id)
            .Select(user => user.Login + ":" + user.PasswordHash).ToListAsync(),
            Is.EqualTo(new[] { "Alice:first-hash", "alice:second-hash" }));
        Assert.That((await db.OccupancyMarks.AsNoTracking().SingleAsync()).UserId, Is.EqualTo(2));
        Assert.That(await db.Database.GetPendingMigrationsAsync(),
            Is.EqualTo(new[] { "20261115221039_AddAuthenticationStorage" }));

        // Simulate an explicit operator decision, preserving IDs and ownership.
        await db.Database.ExecuteSqlRawAsync("UPDATE Users SET Login = 'bob' WHERE Id = 2");
        await db.Database.MigrateAsync();
        Assert.That(await db.Database.GetPendingMigrationsAsync(), Is.Empty);
        Assert.That(await db.Users.CountAsync(user => user.Login == "ALICE"), Is.EqualTo(1));
        var owner = await db.Users.AsNoTracking().SingleAsync(user => user.Id == 2);
        Assert.That(owner.Login, Is.EqualTo("bob"));
        Assert.That(owner.PasswordHash, Is.EqualTo("second-hash"));
        var mark = await db.OccupancyMarks.AsNoTracking().SingleAsync();
        Assert.That(mark.Id, Is.EqualTo(1));
        Assert.That(mark.RoomId, Is.EqualTo(1));
        Assert.That(mark.UserId, Is.EqualTo(2));
        Assert.That(mark.ClosedAt, Is.Null);
        Assert.That(await db.Database.SqlQueryRaw<ForeignKeyProblem>("PRAGMA foreign_key_check").ToListAsync(), Is.Empty);
    }

    private sealed class ForeignKeyProblem
    {
        public string Table { get; set; } = "";
        public long Rowid { get; set; }
        public string Parent { get; set; } = "";
        public long Fkid { get; set; }
    }
}
