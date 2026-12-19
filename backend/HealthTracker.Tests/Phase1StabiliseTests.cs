using System.Security.Claims;
using System.Text.Json;
using HealthTracker.Api.Contracts;
using HealthTracker.Api.Controllers;
using HealthTracker.Api.Data;
using HealthTracker.Api.Domain;
using HealthTracker.Api.Models;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HealthTracker.Tests;

/// <summary>Regression tests for Phase 1 of the gaps report (BE-02, BE-03, BE-07).</summary>
public class Phase1StabiliseTests
{
    private sealed class NoPush : IPushNotificationService
    {
        public Task<bool> SendToUsersAsync(IEnumerable<Guid> userIds, string title, string body, string type, Guid? doseId = null, CancellationToken ct = default, string? medicineForm = null) => Task.FromResult(false);
        public Task<PushTestResult> SendTestAsync(Guid userId, CancellationToken ct = default) => Task.FromResult(new PushTestResult(true, 0, 0, 0, null, null));
    }

    /// <summary>Storage that fails any upload, like the real one when no image is given.</summary>
    private sealed class StrictStorage : INeonObjectStorage
    {
        public bool IsConfigured => true;
        public Task<string> PutDataUrlAsync(string bucket, string key, string dataUrl, CancellationToken ct = default) =>
            string.IsNullOrWhiteSpace(dataUrl) ? throw new ArgumentException("Image data is required.") : Task.FromResult(key);
        public Task<(string Key, string MimeType, long Size)> PutFileDataUrlAsync(string bucket, string key, string mimeType, string dataUrl, CancellationToken ct = default) => Task.FromResult((key, mimeType, 1L));
        public Task DeleteAsync(string bucket, string key, CancellationToken ct = default) => Task.CompletedTask;
        public string GetReadUrl(string bucket, string key) => key;
        public Task<(Stream Content, string ContentType, long Length)?> OpenReadAsync(string bucket, string key, CancellationToken ct = default) => Task.FromResult<(Stream, string, long)?>(null);
    }

    private static readonly TimeZoneInfo Zone = DoseSchedule.ResolveTimeZone("Asia/Kolkata");
    private static DateOnly Today => DoseSchedule.LocalToday(Zone);
    private static DateTimeOffset Now => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone);
    private static string At(int minutesFromNow) => Now.AddMinutes(minutesFromNow).ToString("HH:mm");
    private static bool RoomInDay(int before, int after) =>
        Now.TimeOfDay > TimeSpan.FromMinutes(before + 2) && Now.TimeOfDay < TimeSpan.FromHours(24) - TimeSpan.FromMinutes(after + 2);

    private sealed record World(AppDbContext Db, AppUser User, Patient Patient, DoseService Doses, MedicineActionsController Actions, MedicinesController Medicines, ControllerContext Http);

    private static World Setup()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var user = new AppUser { Email = "carer@example.com", DisplayName = "Carer", TimeZoneId = "Asia/Kolkata" };
        var patient = new Patient { UserId = user.Id, Name = "Appa" };
        db.AddRange(user, patient);
        db.SaveChanges();
        var access = new PatientAccessService(db);
        var audit = new AuditTrail(db);
        var notifier = new CareTeamNotifier(db, new NoPush());
        var http = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())], "test")) } };
        return new World(db, user, patient, new DoseService(db, access, notifier, audit),
            new MedicineActionsController(db, access, notifier, audit) { ControllerContext = http },
            new MedicinesController(db, access, audit) { ControllerContext = http }, http);
    }

    private static Medicine AddMedicine(World w, DateOnly start, string pattern = "daily", params string[] times)
    {
        var m = new Medicine
        {
            PatientId = w.Patient.Id,
            Name = "Metformin",
            Strength = "500 mg",
            FrequencyPattern = pattern,
            TimesJson = JsonSerializer.Serialize(times),
            StartDate = start,
            DoseAmount = "1 tablet",
            StockQuantity = 20,
            SupplyCount = 20,
            RefillThreshold = 5
        };
        w.Db.Add(m);
        w.Db.SaveChanges();
        return m;
    }

    private static async Task<List<MedicineResponse>> List(World w) =>
        ((IEnumerable<MedicineResponse>)Assert.IsType<OkObjectResult>(await w.Medicines.Get(w.Patient.Id)).Value!).ToList();

    [Fact]
    public async Task NewPatientSavesWithoutAPhoto()
    {
        var w = Setup();
        var patients = new PatientController(w.Db, new StrictStorage(), new PatientAccessService(w.Db), new PatientLinker(w.Db, new NoPush()), new AuditTrail(w.Db)) { ControllerContext = w.Http };
        var result = await patients.Create(new PatientRequest("Amma", null, [], "", "Mother"));
        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(2, w.Db.Patients.Count());
    }

    [Fact]
    public async Task RescheduleFromTomorrowKeepsOneMedicineAndOneStock()
    {
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-10), "daily", "08:00");
        var r = Assert.IsType<OkObjectResult>(await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.AddDays(1).ToString("yyyy-MM-dd"), ["21:00"], "Doctor moved it to night")));
        var after = (MedicineResponse)r.Value!;
        Assert.Equal(m.Id, after.Id);
        Assert.Equal(Today.AddDays(1).ToString("yyyy-MM-dd"), after.ScheduleValidFrom);
        var list = await List(w);
        Assert.Single(list);
        Assert.Equal(20m, list[0].StockQuantity);
        Assert.Equal(2, list[0].ScheduleHistory!.Count);
        Assert.Equal(["08:00"], list[0].ScheduleHistory![0].Times);
        Assert.Equal(Today.AddDays(1).ToString("yyyy-MM-dd"), list[0].ScheduleHistory![0].ValidTo);
        Assert.Equal("Doctor moved it to night", list[0].ScheduleHistory![0].ChangeReason);
        // Old times until tonight, new times from tomorrow; past days keep their old time.
        Assert.Equal(["08:00"], DoseSchedule.TimesOn(m, Today).ToList());
        Assert.Equal(["08:00"], DoseSchedule.TimesOn(m, Today.AddDays(-5)).ToList());
        Assert.Equal(["21:00"], DoseSchedule.TimesOn(m, Today.AddDays(1)).ToList());
    }

    [Fact]
    public async Task ASecondChangeBeforeTheFirstStartsReplacesIt()
    {
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-10), "daily", "08:00");
        await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.AddDays(5).ToString("yyyy-MM-dd"), ["21:00"], "First change"));
        await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.AddDays(2).ToString("yyyy-MM-dd"), ["20:00"], "Second change"));
        var versions = ScheduleVersions.All(m);
        Assert.Equal(2, versions.Count);
        Assert.Equal(["08:00"], DoseSchedule.TimesOn(m, Today.AddDays(1)).ToList());
        Assert.Equal(["20:00"], DoseSchedule.TimesOn(m, Today.AddDays(2)).ToList());
        Assert.Equal(["20:00"], DoseSchedule.TimesOn(m, Today.AddDays(6)).ToList());
    }

    [Fact]
    public async Task EveryOtherDayPatternFollowsTheNewVersion()
    {
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-10), "everyOtherDay", "08:00"); // runs on even offsets: today
        var r = Assert.IsType<OkObjectResult>(await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.AddDays(1).ToString("yyyy-MM-dd"), ["09:00"], "Later in the morning")));
        // Tomorrow is not a dose day, so the new version starts the day after.
        Assert.Equal(Today.AddDays(2).ToString("yyyy-MM-dd"), ((MedicineResponse)r.Value!).ScheduleValidFrom);
        Assert.True(DoseSchedule.Occurs(m, Today));
        Assert.False(DoseSchedule.Occurs(m, Today.AddDays(1)));
        Assert.True(DoseSchedule.Occurs(m, Today.AddDays(2)));
        Assert.Equal(["09:00"], DoseSchedule.TimesOn(m, Today.AddDays(4)).ToList());
    }

    [Fact]
    public async Task LegacyRescheduleCopiesAreMergedIntoOneMedicine()
    {
        var w = Setup();
        var old = AddMedicine(w, Today.AddDays(-10), "daily", "08:00");
        old.EndedOn = Today.AddDays(1);
        var copy = new Medicine
        {
            PatientId = w.Patient.Id, Name = "Metformin", Strength = "500 mg", TimesJson = "[\"21:00\"]",
            StartDate = Today.AddDays(1), DoseAmount = "1 tablet", StockQuantity = 20, SupplyCount = 20, RescheduledFromId = old.Id
        };
        w.Db.Add(copy);
        // Copy made 2 hours ago; one old dose taken after that (today), one before it (yesterday).
        w.Db.Add(new AuditLog { EntityType = "medicine", EntityId = copy.Id, MedicineId = copy.Id, PatientId = w.Patient.Id, Action = "schedule_changed", At = DateTimeOffset.UtcNow.AddHours(-2) });
        w.Db.Add(new DoseEvent { PatientId = w.Patient.Id, MedicineId = old.Id, Date = Today.AddDays(-1), Time = "08:00", Status = "taken", TakenAt = DateTimeOffset.UtcNow.AddDays(-1) });
        w.Db.Add(new DoseEvent { PatientId = w.Patient.Id, MedicineId = old.Id, Date = Today, Time = "08:00", Status = "taken", TakenAt = DateTimeOffset.UtcNow.AddHours(-1) });
        w.Db.Add(new RefillLog { PatientId = w.Patient.Id, MedicineId = old.Id, Kind = "initial", Quantity = 20 });
        w.Db.SaveChanges();

        Assert.Equal(1, await ScheduleVersionMigration.RunAsync(w.Db));
        var meds = w.Db.Medicines.ToList();
        var merged = Assert.Single(meds);
        Assert.Equal(copy.Id, merged.Id);
        Assert.Equal(Today.AddDays(-10), merged.StartDate);
        Assert.Equal(Today.AddDays(1), merged.ScheduleValidFrom);
        Assert.Null(merged.RescheduledFromId);
        Assert.Null(merged.EndedOn);
        Assert.Equal(19m, merged.StockQuantity); // the dose taken after the copy is counted once
        Assert.Equal(2, w.Db.DoseEvents.Count(e => e.MedicineId == merged.Id));
        Assert.Equal(1, w.Db.RefillLogs.Count(r => r.MedicineId == merged.Id));
        Assert.Equal(["08:00"], DoseSchedule.TimesOn(merged, Today).ToList());
        Assert.Equal(["21:00"], DoseSchedule.TimesOn(merged, Today.AddDays(1)).ToList());
        Assert.Equal(0, await ScheduleVersionMigration.RunAsync(w.Db)); // idempotent
    }

    [Fact]
    public async Task AMissedDoseDoesNotPullTheRunOutDateEarlier()
    {
        if (!RoomInDay(130, 5)) return;
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-3), "daily", At(-120));
        m.StockQuantity = 3;
        m.SupplyCount = 3;
        w.Db.SaveChanges();
        await w.Doses.Get(w.User.Id, Today, w.Patient.Id); // marks today's dose missed
        var list = await List(w);
        // Today's dose was missed: 3 tablets cover tomorrow and the two days after.
        Assert.Equal(Today.AddDays(4).ToString("yyyy-MM-dd"), list[0].RunOutDate);
    }

    [Fact]
    public async Task NoDosesAreCreatedOrMissedInsideAPause()
    {
        if (!RoomInDay(20, 5)) return;
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-5), "daily", At(-10));
        m.PauseStartDate = Today.AddDays(-2);
        m.PauseEndDate = Today;
        w.Db.SaveChanges();
        Assert.Empty(await w.Doses.Get(w.User.Id, Today, w.Patient.Id));
        Assert.Empty(await w.Doses.Get(w.User.Id, Today.AddDays(-1), w.Patient.Id));
        Assert.Empty(w.Db.DoseEvents.Where(e => e.Status == "missed").ToList());
        Assert.Single(await w.Doses.Get(w.User.Id, Today.AddDays(1), w.Patient.Id));
    }
}
