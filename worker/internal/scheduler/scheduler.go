package scheduler

import (
	"context"
	"database/sql"
	"encoding/json"
	"errors"
	"fmt"
	"log/slog"
	"strings"
	"time"

	"github.com/homescreative3d-lang/Health-Tracker-App-Worker/internal/notifier"
)

type Scheduler struct {
	db       *sql.DB
	push     notifier.Sender
	fallback string
	log      *slog.Logger
}

func New(db *sql.DB, push notifier.Sender, fallback string, logger *slog.Logger) *Scheduler {
	return &Scheduler{db: db, push: push, fallback: fallback, log: logger}
}

func (s *Scheduler) Run(ctx context.Context, interval time.Duration) error {
	if err := s.Tick(ctx); err != nil {
		s.log.Error("initial scheduler tick failed", "error", err)
	}
	ticker := time.NewTicker(interval)
	defer ticker.Stop()
	for {
		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-ticker.C:
			start := time.Now()
			if err := s.Tick(ctx); err != nil {
				s.log.Error("scheduler tick failed", "error", err)
			} else {
				s.log.Info("scheduler tick completed", "duration_ms", time.Since(start).Milliseconds())
			}
		}
	}
}

type user struct {
	ID                 string
	TimeZone            string
	LeadMinutes         int
	RepeatMinutes       int
	FinalEnabled        bool
}
type medicine struct {
	ID, PatientID, Name, PatientName string
	Frequency, SpecificDays, Times   string
	CycleEvery                       int
	CycleUnit, DurationType, DurationUnit string
	DurationValue, Supply, RefillThreshold int
	StartDate                        time.Time
	IsRecurring                      bool
	PauseStart, PauseEnd             sql.NullTime
	// Versioned schedules (see Domain/ScheduleVersion.cs in the API): the current version starts
	// on ScheduleValidFrom (or StartDate); earlier versions are in ScheduleHistory (JSON).
	EndedOn, ScheduleValidFrom sql.NullTime
	ScheduleHistory            string
	FirstDoseTime              sql.NullString
}

func (s *Scheduler) Tick(ctx context.Context) error {
	users, err := s.loadUsers(ctx)
	if err != nil {
		return err
	}
	var failures []error
	for _, u := range users {
		if err := s.processUser(ctx, u); err != nil {
			s.log.Error("user scheduling failed", "user_id", u.ID, "error", err)
			failures = append(failures, err)
		}
	}
	return errors.Join(failures...)
}

func (s *Scheduler) loadUsers(ctx context.Context) ([]user, error) {
	rows, err := s.db.QueryContext(ctx, `SELECT "Id", "TimeZoneId", "NotificationLeadMinutes", "NotificationRepeatMinutes", "FinalNotificationEnabled" FROM "Users"`)
	if err != nil { return nil, fmt.Errorf("query users: %w", err) }
	defer rows.Close()
	var result []user
	for rows.Next() {
		var u user
		if err := rows.Scan(&u.ID, &u.TimeZone, &u.LeadMinutes, &u.RepeatMinutes, &u.FinalEnabled); err != nil { return nil, err }
		result = append(result, u)
	}
	return result, rows.Err()
}

func (s *Scheduler) processUser(ctx context.Context, u user) error {
	loc, err := time.LoadLocation(u.TimeZone)
	if err != nil { loc, _ = time.LoadLocation(s.fallback) }
	now := time.Now().In(loc)
	today := dateOnly(now)
	meds, err := s.loadMedicines(ctx, u.ID)
	if err != nil { return err }
	for _, m := range meds {
		if err := s.processMedicine(ctx, u, m, today, now, loc); err != nil {
			s.log.Error("medicine scheduling failed", "user_id", u.ID, "medicine_id", m.ID, "error", err)
		}
	}
	return nil
}

func (s *Scheduler) loadMedicines(ctx context.Context, userID string) ([]medicine, error) {
	rows, err := s.db.QueryContext(ctx, `
SELECT m."Id", m."PatientId", m."Name", p."Name",
       m."FrequencyPattern", m."SpecificDaysJson", m."TimesJson",
       m."CycleEvery", m."CycleUnit", m."DurationType", m."DurationValue",
       m."DurationUnit", m."StartDate", m."SupplyCount", m."RefillThreshold",
       m."IsRecurring", m."PauseStartDate", m."PauseEndDate",
       m."EndedOn", m."ScheduleValidFrom", COALESCE(m."ScheduleHistoryJson", '[]'), m."FirstDoseTime"
FROM "Medicines" m
JOIN "Patients" p ON p."Id" = m."PatientId"
WHERE NOT COALESCE(p."IsArchived", false) AND (
      -- Individual patients: the owner and their approved family.
      (p."OrganizationId" IS NULL AND (p."UserId" = $1
       OR p."UserId" IN (
          SELECT fm2."UserId" FROM "FamilyMembers" fm1
          JOIN "FamilyMembers" fm2 ON fm1."FamilyId" = fm2."FamilyId"
          WHERE fm1."UserId" = $1 AND fm1."Status" = 'approved' AND fm2."Status" = 'approved'
       )))
      -- The patient's own login.
      OR p."LinkedUserId" = $1
      -- Organisation patients assigned to this staff member.
      OR p."Id" IN (
          SELECT pa."PatientId" FROM "PatientAssignments" pa
          JOIN "OrgMembers" om ON om."OrganizationId" = pa."OrganizationId" AND om."UserId" = pa."UserId" AND om."Status" = 'active'
          WHERE pa."UserId" = $1 AND pa."RemovedAt" IS NULL)
   )`, userID)
	if err != nil { return nil, fmt.Errorf("query medicines: %w", err) }
	defer rows.Close()
	var result []medicine
	for rows.Next() {
		var m medicine
		if err := rows.Scan(&m.ID, &m.PatientID, &m.Name, &m.PatientName, &m.Frequency, &m.SpecificDays, &m.Times, &m.CycleEvery, &m.CycleUnit, &m.DurationType, &m.DurationValue, &m.DurationUnit, &m.StartDate, &m.Supply, &m.RefillThreshold, &m.IsRecurring, &m.PauseStart, &m.PauseEnd, &m.EndedOn, &m.ScheduleValidFrom, &m.ScheduleHistory, &m.FirstDoseTime); err != nil { return nil, err }
		result = append(result, m)
	}
	return result, rows.Err()
}

func (s *Scheduler) processMedicine(ctx context.Context, u user, m medicine, today, now time.Time, loc *time.Location) error {
	if m.IsRecurring && m.Supply <= m.RefillThreshold {
		if err := s.notifyOnce(ctx, u.ID, "", "refill_low", now.Truncate(24*time.Hour), "Refill reminder", fmt.Sprintf("%s for %s has %d doses remaining.", m.Name, m.PatientName, m.Supply), map[string]string{"medicineId": m.ID, "patientId": m.PatientID}); err != nil {
			s.log.Warn("refill notification failed", "medicine_id", m.ID, "error", err)
		}
	}
	if !occurs(m, today) { return nil }
	for _, raw := range timesOn(m, today) {
		parsed, err := time.Parse("15:04", raw)
		if err != nil { continue }
		scheduled := time.Date(today.Year(), today.Month(), today.Day(), parsed.Hour(), parsed.Minute(), 0, 0, loc)
		doseID, err := s.ensureDose(ctx, m, today, raw)
		if err != nil { return err }
		if err := s.processDose(ctx, u, m, doseID, raw, scheduled, now); err != nil {
			s.log.Warn("dose notification failed", "dose_id", doseID, "error", err)
		}
	}
	return nil
}

func (s *Scheduler) ensureDose(ctx context.Context, m medicine, day time.Time, doseTime string) (string, error) {
	var id string
	err := s.db.QueryRowContext(ctx, `
INSERT INTO "DoseEvents" ("Id","PatientId","MedicineId","Date","Time","Status")
VALUES (gen_random_uuid(),$1,$2,$3::date,$4,'pending')
ON CONFLICT ("PatientId","MedicineId","Date","Time") DO UPDATE SET "Time"=EXCLUDED."Time"
RETURNING "Id"`, m.PatientID, m.ID, dateOnly(day), doseTime).Scan(&id)
	if err != nil { return "", fmt.Errorf("upsert dose event: %w", err) }
	return id, nil
}

func (s *Scheduler) processDose(ctx context.Context, u user, m medicine, doseID, doseTime string, scheduled, now time.Time) error {
	var status string
	if err := s.db.QueryRowContext(ctx, `SELECT "Status" FROM "DoseEvents" WHERE "Id"=$1`, doseID).Scan(&status); err != nil { return err }
	if status == "taken" || status == "skipped" || status == "rescheduled" { return nil }
	minutesUntil := scheduled.Sub(now).Minutes()
	if minutesUntil > 0 && minutesUntil <= float64(max(0, u.LeadMinutes)) {
		occurrence := now.Truncate(time.Minute)
		if err := s.deliverOnce(ctx, u.ID, doseID, "dose_reminder", occurrence, "Medicine reminder", fmt.Sprintf("%s for %s is due at %s.", m.Name, m.PatientName, doseTime), "dose_reminder"); err != nil { return err }
	}
	if u.FinalEnabled && minutesUntil <= 0 && minutesUntil > -1 {
		if err := s.deliverOnce(ctx, u.ID, doseID, "dose_final", scheduled, "Medicine due now", fmt.Sprintf("%s for %s is due now.", m.Name, m.PatientName), "dose_final"); err != nil { return err }
	}
	if minutesUntil <= 0 && status == "pending" {
		_, err := s.db.ExecContext(ctx, `UPDATE "DoseEvents" SET "Status"='missed',"MissedAt"=now() WHERE "Id"=$1 AND "Status"='pending'`, doseID)
		if err != nil { return err }
		status = "missed"
	}
	if minutesUntil <= 0 && status == "missed" {
		if err := s.deliverOnce(ctx, u.ID, doseID, "dose_missed", scheduled, "Dose missed", fmt.Sprintf("%s for %s was not marked taken at %s.", m.Name, m.PatientName, doseTime), "dose_missed"); err != nil { return err }
	}
	return nil
}

func (s *Scheduler) deliverOnce(ctx context.Context, userID, doseID, kind string, scheduled time.Time, title, body, notificationType string) error {
	var deliveryID string
	err := s.db.QueryRowContext(ctx, `
INSERT INTO "NotificationDeliveries" ("Id","UserId","DoseEventId","Type","ScheduledFor","Status")
VALUES (gen_random_uuid(),$1,$2,$3,$4,'pending')
ON CONFLICT ("DoseEventId","UserId","Type","ScheduledFor") DO NOTHING
RETURNING "Id"`, userID, doseID, kind, scheduled).Scan(&deliveryID)
	if errors.Is(err, sql.ErrNoRows) { return nil }
	if err != nil { return fmt.Errorf("reserve delivery: %w", err) }
	err = s.sendToUser(ctx, userID, title, body, notificationType, doseID)
	status := "sent"
	var errorText any
	var sentAt any = time.Now().UTC()
	if err != nil { status = "failed"; errorText = err.Error(); sentAt = nil }
	_, updateErr := s.db.ExecContext(ctx, `UPDATE "NotificationDeliveries" SET "Status"=$2,"SentAt"=$3,"Error"=$4 WHERE "Id"=$1`, deliveryID, status, sentAt, errorText)
	if updateErr != nil { return updateErr }
	if err != nil {
		return s.addNotification(ctx, userID, "notification_failed", "Notification not delivered", title+": "+body, map[string]string{"doseId": doseID, "type": notificationType})
	}
	return nil
}

func (s *Scheduler) notifyOnce(ctx context.Context, userID, doseID, kind string, scheduled time.Time, title, body string, data map[string]string) error {
	// A daily unique delivery reservation prevents duplicate low-supply alerts.
	var id string
	err := s.db.QueryRowContext(ctx, `
INSERT INTO "NotificationDeliveries" ("Id","UserId","DoseEventId","Type","ScheduledFor","Status")
VALUES (gen_random_uuid(),$1,NULL,$2,$3,'pending')
ON CONFLICT ("DoseEventId","UserId","Type","ScheduledFor") DO NOTHING
RETURNING "Id"`, userID, kind, scheduled).Scan(&id)
	if errors.Is(err, sql.ErrNoRows) { return nil }
	if err != nil { return err }
	err = s.sendToUser(ctx, userID, title, body, kind, doseID)
	status := "sent"
	var sentAt any = time.Now().UTC()
	var errorText any
	if err != nil { status = "failed"; sentAt = nil; errorText = err.Error() }
	_, updateErr := s.db.ExecContext(ctx, `UPDATE "NotificationDeliveries" SET "Status"=$2,"SentAt"=$3,"Error"=$4 WHERE "Id"=$1`, id, status, sentAt, errorText)
	if updateErr != nil { return updateErr }
	return s.addNotification(ctx, userID, kind, title, body, data)
}

func (s *Scheduler) sendToUser(ctx context.Context, userID, title, body, kind, doseID string) error {
	var alertMode string
	if err := s.db.QueryRowContext(ctx, `SELECT COALESCE("AlertMode", 'notification') FROM "Users" WHERE "Id"=$1`, userID).Scan(&alertMode); err != nil {
		return fmt.Errorf("read user alert mode: %w", err)
	}
	if alertMode == "alarm" {
		return nil
	}
	rows, err := s.db.QueryContext(ctx, `SELECT "Id","Endpoint","P256dh","Auth" FROM "PushSubscriptions" WHERE "UserId"=$1`, userID)
	if err != nil { return err }
	defer rows.Close()
	sent := false
	var subscriptions []notifier.Subscription
	for rows.Next() {
		var sub notifier.Subscription
		if err := rows.Scan(&sub.ID, &sub.Endpoint, &sub.P256dh, &sub.Auth); err != nil { return err }
		subscriptions = append(subscriptions, sub)
	}
	if err := rows.Err(); err != nil { return err }
	for _, sub := range subscriptions {
		if err := s.push.Send(ctx, sub, notifier.Message{Title:title, Body:body, Type:kind, DoseID:doseID, URL:"/"}); err != nil {
			s.log.Warn("push subscription delivery failed", "subscription_id", sub.ID, "error", err)
			continue
		}
		sent = true
		_, _ = s.db.ExecContext(ctx, `UPDATE "PushSubscriptions" SET "UpdatedAt"=now() WHERE "Id"=$1`, sub.ID)
	}
	if !sent { return fmt.Errorf("no successful browser push delivery") }
	return nil
}

func (s *Scheduler) addNotification(ctx context.Context, userID, kind, title, body string, data map[string]string) error {
	encoded, _ := json.Marshal(data)
	_, err := s.db.ExecContext(ctx, `
INSERT INTO "Notifications" ("Id","UserId","Type","Title","Message","DataJson","IsRead","CreatedAt")
VALUES (gen_random_uuid(),$1,$2,$3,$4,$5,false,now())`, userID, kind, title, body, string(encoded))
	return err
}

// scheduleVersion is one version of a medicine's schedule, valid from ValidFrom until (not
// including) ValidTo. JSON names match the API's ScheduleHistoryJson.
type scheduleVersion struct {
	ValidFrom        string   `json:"validFrom"`
	ValidTo          *string  `json:"validTo"`
	Times            []string `json:"times"`
	FrequencyPattern string   `json:"frequencyPattern"`
	SpecificDays     []string `json:"specificDays"`
	CycleEvery       int      `json:"cycleEvery"`
	CycleUnit        string   `json:"cycleUnit"`
	FirstDoseTime    *string  `json:"firstDoseTime"`
}

// currentVersion is the open-ended version stored in the medicine's own columns.
func currentVersion(m medicine) scheduleVersion {
	from := dateOnly(m.StartDate)
	if m.ScheduleValidFrom.Valid {
		from = dateOnly(m.ScheduleValidFrom.Time)
	}
	v := scheduleVersion{ValidFrom: from.Format("2006-01-02"), FrequencyPattern: m.Frequency, CycleEvery: m.CycleEvery, CycleUnit: m.CycleUnit}
	_ = json.Unmarshal([]byte(m.Times), &v.Times)
	_ = json.Unmarshal([]byte(m.SpecificDays), &v.SpecificDays)
	if m.FirstDoseTime.Valid && m.FirstDoseTime.String != "" {
		ft := m.FirstDoseTime.String
		v.FirstDoseTime = &ft
	}
	return v
}

// scheduleOn returns the schedule version in force on a day, or nil when none covers it.
func scheduleOn(m medicine, day time.Time) *scheduleVersion {
	current := currentVersion(m)
	key := dateOnly(day).Format("2006-01-02")
	if key >= current.ValidFrom {
		return &current
	}
	var past []scheduleVersion
	if m.ScheduleHistory != "" {
		_ = json.Unmarshal([]byte(m.ScheduleHistory), &past)
	}
	if len(past) == 0 {
		return &current
	}
	for i := range past {
		v := past[i]
		if key >= v.ValidFrom && (v.ValidTo == nil || key < *v.ValidTo) {
			return &v
		}
	}
	return nil
}

func occurs(m medicine, day time.Time) bool {
	start := dateOnly(m.StartDate)
	current := dateOnly(day)
	if current.Before(start) { return false }
	if m.PauseStart.Valid {
		pauseStart := dateOnly(m.PauseStart.Time)
		if !current.Before(pauseStart) && (!m.PauseEnd.Valid || !current.After(dateOnly(m.PauseEnd.Time))) { return false }
	}
	// A stopped medicine (or a legacy rescheduled copy) has no doses from EndedOn onwards.
	if m.EndedOn.Valid && !current.Before(dateOnly(m.EndedOn.Time)) { return false }
	v := scheduleOn(m, day)
	if v == nil { return false }
	diff := int(current.Sub(start).Hours() / 24)
	if !m.IsRecurring && diff != 0 { return false }
	if m.DurationType != "ongoing" {
		duration := m.DurationValue
		switch strings.ToLower(m.DurationUnit) { case "weeks": duration *= 7; case "months": duration *= 30 }
		if diff >= duration { return false }
	}
	// The frequency pattern counts from the start of the schedule version.
	anchor := start
	if a, err := time.Parse("2006-01-02", v.ValidFrom); err == nil && a.After(start) {
		anchor = a
	}
	since := int(current.Sub(anchor).Hours() / 24)
	switch v.FrequencyPattern {
	case "daily": return true
	case "everyOtherDay": return since%2 == 0
	case "specificDays":
		for _, d := range v.SpecificDays { if strings.EqualFold(d, current.Weekday().String()[:3]) { return true } }
		return false
	case "recurringCycle":
		cycle := max(1, v.CycleEvery)
		switch v.CycleUnit {
		case "weeks": return since%(cycle*7) == 0
		case "months": return current.Day() == anchor.Day()
		default: return since%cycle == 0
		}
	default: return false
	}
}

// timesOn returns the dose times on a day from the version in force; on the first day of a
// version that started part-way through the day, times that had already passed are left out.
func timesOn(m medicine, day time.Time) []string {
	v := scheduleOn(m, day)
	if v == nil { return nil }
	if v.FirstDoseTime == nil || dateOnly(day).Format("2006-01-02") != v.ValidFrom { return v.Times }
	var out []string
	for _, t := range v.Times { if t > *v.FirstDoseTime { out = append(out, t) } }
	return out
}

func dateOnly(t time.Time) time.Time {
	return time.Date(t.Year(), t.Month(), t.Day(), 0, 0, 0, 0, time.UTC)
}

