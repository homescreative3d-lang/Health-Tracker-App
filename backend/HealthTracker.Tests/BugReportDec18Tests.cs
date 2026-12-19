using System.Security.Claims;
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

/// <summary>Regression tests for the December 18 bug report (resume, reschedule today, add in the evening, last filled).</summary>
public class BugReportDec18Tests
{
    private sealed class NoPush : IPushNotificationService
    {
        public Task<bool> SendToUsersAsync(IEnumerable<Guid> userIds, string title, string body, string type, Guid? doseId = null, CancellationToken ct = default, string? medicineForm = null) => Task.FromResult(false);
        public Task<PushTestResult> SendTestAsync(Guid userId, CancellationToken ct = default) => Task.FromResult(new PushTestResult(true, 0, 0, 0, null, null));
    }

    private static readonly TimeZoneInfo Zone = DoseSchedule.ResolveTimeZone("Asia/Kolkata");

    private sealed record World(AppDbContext Db, AppUser User, Patient Patient, DoseService Doses, MedicineActionsController Actions, MedicinesController Medicines);

    private static World Setup()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var user = new AppUser { Email = "carer@example.com", DisplayName = "Carer", TimeZoneId = "Asia/Kolkata" };
        var patient = new Patient { UserId = user.Id, Name = "Kamala" };
        db.AddRange(user, patient);
        db.SaveChanges();
        var access = new PatientAccessService(db);
        var audit = new AuditTrail(db);
        var notifier = new CareTeamNotifier(db, new NoPush());
        var http = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())], "test")) } };
        var actions = new MedicineActionsController(db, access, notifier, audit) { ControllerContext = http };
        var medicines = new MedicinesController(db, access, audit) { ControllerContext = http };
        return new World(db, user, patient, new DoseService(db, access, notifier, audit), actions, medicines);
    }

    private static Medicine AddMedicine(World w, DateOnly start, params string[] times)
    {
        var m = new Medicine
        {
            PatientId = w.Patient.Id,
            Name = "Metformin",
            Strength = "500 mg",
            TimesJson = System.Text.Json.JsonSerializer.Serialize(times),
            StartDate = start,
            DoseAmount = "1 tablet",
            StockQuantity = 20,
            SupplyCount = 20,
            LastRefillAt = new DateTimeOffset(2026, 12, 18, 6, 0, 0, TimeSpan.Zero)
        };
        w.Db.Add(m);
        w.Db.SaveChanges();
        return m;
    }

    private static DateTimeOffset Now => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone);
    private static DateOnly Today => DoseSchedule.LocalToday(Zone);
    private static string At(int minutesFromNow) => Now.AddMinutes(minutesFromNow).ToString("HH:mm");
    /// <summary>Time-relative tests need room on both sides of "now" within the same local day.</summary>
    private static bool RoomInDay(int before, int after) =>
        Now.TimeOfDay > TimeSpan.FromMinutes(before + 2) && Now.TimeOfDay < TimeSpan.FromHours(24) - TimeSpan.FromMinutes(after + 2);

    [Fact]
    public async Task ResumeEndsThePauseToday()
    {
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-5), "08:00");
        m.PauseStartDate = Today.AddDays(-2);
        w.Db.SaveChanges();
        Assert.IsType<OkObjectResult>(await w.Actions.Resume(m.Id));
        Assert.False(DoseSchedule.IsPaused(m, Today));
        Assert.True(DoseSchedule.IsPaused(m, Today.AddDays(-1)));
    }

    [Fact]
    public async Task ResumeOfAPauseStartingTodayClearsIt()
    {
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-5), "08:00");
        m.PauseStartDate = Today;
        m.PauseEndDate = Today.AddDays(3);
        w.Db.SaveChanges();
        Assert.IsType<OkObjectResult>(await w.Actions.Resume(m.Id));
        Assert.Null(m.PauseStartDate);
        Assert.False(DoseSchedule.IsPaused(m, Today));
    }

    [Fact]
    public async Task RescheduleTodayReplacesADueDose()
    {
        if (!RoomInDay(15, 30)) return;
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-3), At(-10));
        Assert.Single(await w.Doses.Get(w.User.Id, Today, w.Patient.Id)); // due now (materialized)
        var newTime = At(20);
        Assert.IsType<OkObjectResult>(await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.ToString("yyyy-MM-dd"), [newTime], "Later tonight")));
        var today = await w.Doses.Get(w.User.Id, Today, w.Patient.Id);
        Assert.Single(today);
        Assert.Equal(newTime, today[0].Time);
    }

    [Fact]
    public async Task RescheduleTodayReplacesADoseThatWasMovedIntoToday()
    {
        if (!RoomInDay(15, 30)) return;
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-3), "07:00");
        // Yesterday's 7:00 dose was moved to 10 minutes ago today, and is now due.
        var origin = new DoseEvent { PatientId = w.Patient.Id, MedicineId = m.Id, Date = Today.AddDays(-1), Time = "07:00", Status = "rescheduled", RescheduleTo = Today, RescheduleToTime = At(-10) };
        var moved = new DoseEvent { PatientId = w.Patient.Id, MedicineId = m.Id, Date = Today, Time = At(-10), RescheduledFromId = origin.Id };
        w.Db.AddRange(origin, moved);
        w.Db.SaveChanges();
        var newTime = At(20);
        Assert.IsType<OkObjectResult>(await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.ToString("yyyy-MM-dd"), [newTime], "Later tonight")));
        var today = await w.Doses.Get(w.User.Id, Today, w.Patient.Id);
        Assert.Equal([newTime], today.Select(d => d.Time).ToList());
    }

    [Fact]
    public async Task RescheduleTodayAfterTheDoseWasTakenStartsTomorrow()
    {
        if (!RoomInDay(15, 30)) return;
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-3), At(-10));
        var due = Assert.Single(await w.Doses.Get(w.User.Id, Today, w.Patient.Id));
        await w.Doses.Take(w.User.Id, due.Id);
        var newTime = At(20);
        var result = Assert.IsType<OkObjectResult>(await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.ToString("yyyy-MM-dd"), [newTime], "Later tonight")));
        Assert.Equal(Today.AddDays(1).ToString("yyyy-MM-dd"), ((MedicineResponse)result.Value!).ScheduleValidFrom);
        var today = await w.Doses.Get(w.User.Id, Today, w.Patient.Id);
        Assert.Single(today);
        Assert.Equal("taken", today[0].Status);
        var tomorrow = await w.Doses.Get(w.User.Id, Today.AddDays(1), w.Patient.Id);
        Assert.Single(tomorrow);
        Assert.Equal(newTime, tomorrow[0].Time);
    }

    [Fact]
    public async Task AddingInTheEveningSkipsOnlyTodaysPassedTimes()
    {
        if (!RoomInDay(70, 40)) return;
        var w = Setup();
        string early = At(-60), late = At(30);
        var request = new MedicineRequest("Metformin", "500 mg", "Pill", "Diabetes", "daily", [], 1, "days", [early, late], "Water", false,
            Today.ToString("yyyy-MM-dd"), "ongoing", 30, "days", 8, 2, true, "1 tablet", 8);
        Assert.IsType<OkObjectResult>(await w.Medicines.Post(request, w.Patient.Id));
        var today = await w.Doses.Get(w.User.Id, Today, w.Patient.Id);
        Assert.Equal([late], today.Select(d => d.Time).ToList());
        var tomorrow = await w.Doses.Get(w.User.Id, Today.AddDays(1), w.Patient.Id);
        Assert.Equal(2, tomorrow.Count);
    }

    [Fact]
    public async Task NegativeStockGetsASpecificMessage()
    {
        var w = Setup();
        var request = new MedicineRequest("Metformin", "500 mg", "Pill", "Diabetes", "daily", [], 1, "days", ["23:59"], "Water", false,
            Today.AddDays(1).ToString("yyyy-MM-dd"), "ongoing", 30, "days", 8, 2, true, "1 tablet", -3);
        var bad = Assert.IsType<BadRequestObjectResult>(await w.Medicines.Post(request, w.Patient.Id));
        Assert.Contains("can't be negative", (string?)bad.Value!.GetType().GetProperty("message")!.GetValue(bad.Value));
    }

    [Fact]
    public async Task LastFilledSurvivesAReschedule()
    {
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-3), "08:00");
        Assert.IsType<OkObjectResult>(await w.Actions.Reschedule(m.Id, new RescheduleMedicineRequest(Today.AddDays(1).ToString("yyyy-MM-dd"), ["09:00"], "Doctor's advice")));
        var list = Assert.IsType<OkObjectResult>(await w.Medicines.Get(w.Patient.Id));
        var current = ((IEnumerable<MedicineResponse>)list.Value!).Single(x => x.EndedOn is null);
        Assert.Equal(m.LastRefillAt, current.LastRefillAt);
    }

    [Fact]
    public async Task RefillAboveThresholdRemovesTheRefillReminder()
    {
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-3), "08:00");
        m.StockQuantity = 7;
        m.SupplyCount = 7;
        m.RefillThreshold = 7;
        w.Db.Add(new AppNotification { UserId = w.User.Id, Type = "refill_low", Title = "Refill reminder", DataJson = $"{{\"medicineId\":\"{m.Id}\"}}" });
        w.Db.SaveChanges();
        Assert.IsType<OkObjectResult>(await w.Actions.Refill(m.Id, new RefillRequest(10)));
        var resolved = Assert.Single(w.Db.Notifications.Where(n => n.Type == "refill_low").ToList()); Assert.NotNull(resolved.ResolvedAt); Assert.True(resolved.IsRead);
    }

    [Fact]
    public async Task UndoAboveThresholdRemovesTheRefillReminder()
    {
        if (!RoomInDay(15, 5)) return;
        var w = Setup();
        var m = AddMedicine(w, Today.AddDays(-3), At(-10));
        m.StockQuantity = 8;
        m.SupplyCount = 8;
        m.RefillThreshold = 7;
        w.Db.SaveChanges();
        var due = Assert.Single(await w.Doses.Get(w.User.Id, Today, w.Patient.Id));
        await w.Doses.Take(w.User.Id, due.Id); // 7 left: at the threshold
        w.Db.Add(new AppNotification { UserId = w.User.Id, Type = "refill_low", Title = "Refill reminder", DataJson = $"{{\"medicineId\":\"{m.Id}\"}}" });
        w.Db.SaveChanges();
        await w.Doses.Undo(w.User.Id, due.Id); // back to 8
        var resolved = Assert.Single(w.Db.Notifications.Where(n => n.Type == "refill_low").ToList()); Assert.NotNull(resolved.ResolvedAt); Assert.True(resolved.IsRead);
    }
}

