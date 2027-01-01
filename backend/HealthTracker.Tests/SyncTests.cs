using System.Security.Claims;
using System.Text;
using HealthTracker.Api.Data;
using HealthTracker.Api.Infrastructure;
using HealthTracker.Api.Models;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HealthTracker.Tests;

/// <summary>Changes sent by a phone that was offline, and who may keep data on the phone only.</summary>
public sealed class SyncTests
{
    static AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    static async Task<AppUser> Account(AppDbContext db, bool sync = true)
    {
        var u = new AppUser { Email = $"{Guid.NewGuid():N}@example.com", DisplayName = "Asha", CloudSync = sync };
        db.Users.Add(u);
        db.Patients.Add(new Patient { UserId = u.Id, Name = "Asha" });
        await db.SaveChangesAsync();
        return u;
    }

    static async Task<(int Status, string Body, bool Conflict)> Send(AppDbContext db, Guid user, Guid op, RequestDelegate handler, DateTimeOffset? at = null)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString())], "test")) };
        http.Request.Method = "POST";
        http.Request.Headers["X-Tended-Op"] = op.ToString();
        http.Request.Headers["X-Tended-At"] = (at ?? DateTimeOffset.UtcNow).ToString("O");
        var body = new MemoryStream();
        http.Response.Body = body;
        await new SyncedRequests(handler).InvokeAsync(http, db);
        return (http.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()), http.Response.Headers.ContainsKey(SyncedRequests.ConflictHeader));
    }

    [Fact]
    public async Task AChangeSentTwiceCountsOnce()
    {
        var db = NewDb();
        var (user, op, runs) = (Guid.NewGuid(), Guid.NewGuid(), 0);
        Task Handler(HttpContext http)
        {
            Clock.Synced!.Conflict = true;
            return http.Response.WriteAsync($"answer {++runs}");
        }

        var first = await Send(db, user, op, Handler);
        Assert.Equal(first, await Send(db, user, op, Handler));
        Assert.Equal((200, "answer 1", true), first);
        Assert.Equal(1, runs);

        // The id belongs to one person: nobody else can read that answer with it.
        Assert.Equal("answer 2", (await Send(db, Guid.NewGuid(), op, Handler)).Body);
    }

    [Fact]
    public async Task ARefusedChangeCanBeSentAgain()
    {
        var db = NewDb();
        var (user, op) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(409, (await Send(db, user, op, http => { http.Response.StatusCode = 409; return Task.CompletedTask; })).Status);
        Assert.Equal((200, "done", false), await Send(db, user, op, http => http.Response.WriteAsync("done")));
    }

    [Fact]
    public async Task TheTimeIsWhenThePersonTappedButNeverTheFuture()
    {
        var db = NewDb();
        var now = DateTimeOffset.UtcNow;
        var seen = now;
        Task Handler(HttpContext http)
        {
            seen = Clock.UtcNow;
            return Task.CompletedTask;
        }

        await Send(db, Guid.NewGuid(), Guid.NewGuid(), Handler, now.AddHours(-5));
        Assert.Equal(now.AddHours(-5), seen);
        await Send(db, Guid.NewGuid(), Guid.NewGuid(), Handler, now.AddHours(5));
        Assert.True(seen <= DateTimeOffset.UtcNow);
        Assert.Equal(400, (await Send(db, Guid.NewGuid(), Guid.NewGuid(), Handler, now.AddDays(-500))).Status);
    }

    [Fact]
    public async Task SomeoneAloneMayTurnSyncOff()
    {
        var db = NewDb();
        Assert.Equal(new CloudSyncState(true, true, null), await CloudSync.GetAsync(db, await Account(db)));
        Assert.Equal(new CloudSyncState(false, true, null), await CloudSync.GetAsync(db, await Account(db, sync: false)));
    }

    [Fact]
    public async Task AFamilyTurnsSyncOnForGood()
    {
        var db = NewDb();
        var u = await Account(db, sync: false);
        db.FamilyMembers.Add(new FamilyMember { FamilyId = Guid.NewGuid(), UserId = u.Id });
        // The server switch doesn't reach families either.
        db.ServerSettings.Add(new ServerSetting { Key = CloudSync.SettingKey, Value = "false" });
        await db.SaveChangesAsync();
        Assert.Equal(new CloudSyncState(true, false, "family"), await CloudSync.GetAsync(db, u));
        Assert.True(u.CloudSync);
    }

    [Fact]
    public async Task TheServerSwitchTurnsSyncOffForPeopleAlone()
    {
        var db = NewDb();
        db.ServerSettings.Add(new ServerSetting { Key = CloudSync.SettingKey, Value = "false" });
        var u = await Account(db);
        Assert.Equal(new CloudSyncState(false, false, "server"), await CloudSync.GetAsync(db, u));
    }
}
