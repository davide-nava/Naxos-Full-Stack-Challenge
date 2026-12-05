# Naxos Full Stack Challenge — Studio Booking Platform

A multi-professional appointment booking platform. **Professionals** publish services and availability windows;
**Clients** browse, pick a free slot and book. The hard part — and the focus of this submission — is
**temporal conflict integrity**, **ownership-based authorization** and a clean, consistent API contract.

Stack: .NET 11 (ASP.NET Core Web API, Clean Architecture + CQRS) · EF Core (SQLite by default, PostgreSQL-ready) ·
Angular 22 (standalone, signals, zoneless) + NG-ZORRO.

## 1. Before Starting

1. **Where I started:** the data model and its invariants (`Appointment` half-open interval `[StartAtUtc, EndAtUtc)`, availability windows, ownership), then the CQRS handlers on top, then HTTP, then UI.
2. **Prioritised:** (a) overlap/availability/past-booking rules incl. race protection, (b) role + resource-ownership authorization, (c) predictable contracts (`ProblemDetails`, validation errors keyed by field).
3. **Ambiguities resolved:** multi-professional model (a service belongs to one professional); availability is either *weekly recurring* (`DayOfWeek`) or *one-off* (`SpecificDate`); **everything is UTC** (times are stored, computed and shown in UTC — the UI labels it); SQLite for zero-config evaluation; no DDD tactical patterns.

## 2. Setup & Run

Prerequisites: .NET SDK 11, Node 22+ and `pnpm`.

```powershell
# Backend  (http://localhost:5178, Scalar API docs at /docs, health at /health)
cd backend/src/Naxos.WebApi
dotnet run --launch-profile http

# Frontend (http://localhost:4200, proxies /api to the backend)
cd frontend
pnpm install
pnpm start
```

The database (`naxos.db`, SQLite) is created, migrated and seeded automatically on first start. Delete the file to reset.

### Demo credentials (password for all: `Demo#1234`)

| Role | Email | Notes |
|---|---|---|
| Professional | `alice.pro@naxos.test` | Physiotherapist, Mon–Fri 09–13 & 14–18 UTC, 4 services |
| Professional | `marco.pro@naxos.test` | Nutritionist, Mon–Thu 10–18 UTC, 4 services |
| Client | `chiara.client@naxos.test` | has upcoming appointments |
| Client | `john.client@naxos.test` | has upcoming appointments |

Seeded appointments (next Tuesday/Wednesday) include two **back-to-back** bookings for Alice (10:00–11:00 and 11:00–11:30, proving boundary touch is allowed) and a **cancelled** one (09:00 Wednesday, which does not block that slot). Log in as the other client and try to book 10:30 on that Tuesday to see the `409`.

### Tests

```powershell
cd backend
dotnet test
```

Tests run against a real SQLite database created by the real migrations (no repository mocks). Last local run: 113 passed, 0 failed.

## 3. Key Architectural Decisions & Trade-offs

* **Clean Architecture** (`Domain` ← `Application` ← `Infrastructure` ← `WebApi`): dependencies point inward; the Application layer defines the repository/unit-of-work/auth *interfaces*, Infrastructure implements them. Handlers are testable without HTTP.
* **CQRS with MediatR**: one request type + one handler per use case (`BookAppointmentCommand`, `GetAvailableSlotsQuery`, …). A `ValidationBehavior` pipeline runs **FluentValidation** before every handler, so validation can't be forgotten.
* **No DDD tactics**: entities are plain relational classes; business rules live in small, pure, unit-testable pieces (`TimeRange.Overlaps`, `Availability.Covers`, `SlotCalculator`) and in handlers. Less ceremony, same safety.
* **Repository + Unit of Work** over EF Core: thin, intention-revealing repositories (`HasOverlapAsync`, `ListConfirmedAsync`) keep EF out of handlers.
* **Explicit mapping** instead of AutoMapper: 3 DTOs, mapping is one line each; avoids hidden configuration.
* **Cookie authentication (ASP.NET Core Identity)**: `HttpOnly`, `SameSite=Lax`, `Secure` outside Development, sliding 8h expiry. The SPA never touches a token (nothing in `localStorage`), eliminating token-theft-by-XSS. API-style behaviour: `401/403` instead of redirects. Login/register are rate-limited and lockout is enabled. CSRF: `SameSite=Lax` + all mutating endpoints are JSON-only (`[Consumes("application/json")]`, which a cross-site HTML form cannot send); a double-submit antiforgery token would be the next hardening step.
* **Identity user = domain user** (`User : IdentityUser<Guid>`): one `Users` table, no sync problem. Cost: `Domain` references the tiny `Microsoft.Extensions.Identity.Stores` package.
* **SQLite by default**: `dotnet run` just works, with migrations + seed. Provider is a config switch (`Database:Provider = Postgres`, connection string `ConnectionStrings:Default`). Migrations are generated for SQLite; for Postgres the schema is created with `EnsureCreated` (a production setup would keep a provider-specific migration set).
* **Errors**: one `IExceptionHandler` maps typed application exceptions to RFC 9457 `ProblemDetails` (`ValidationProblemDetails` for field errors). Status map: validation/past `400`, unauthenticated `401`, not owner/wrong role `403`, not found `404`, overlap/duplicate `409`, outside availability `422`.
* **Observability/ops**: Serilog request logging, `/health` (checks the database), OpenAPI document + Scalar UI, API versioning (`/api/v1`), `TreatWarningsAsErrors` + XML docs on all projects.

## 4. Database Design & Security

```
Users (Id, Email, PasswordHash, FullName, Role, CreatedAt, …Identity columns)
  │1                         │1
  ├──* Services (Id, ProfessionalId→Users, Name, Description, DurationMinutes, Price, IsActive)
  ├──* Availabilities (Id, ProfessionalId→Users, DayOfWeek | SpecificDate, StartTime, EndTime)
  └──* Appointments (Id, ClientId→Users, ProfessionalId→Users, ServiceId→Services,
                     StartAtUtc, EndAtUtc, Status, Notes, CreatedAt)
```

Constraints enforced **in the database** (not only in code):

* `Availabilities`: `CHECK (StartTime < EndTime)` and `CHECK` that exactly one of `DayOfWeek` / `SpecificDate` is set.
* `Appointments`: `CHECK (StartAtUtc < EndAtUtc)`; FKs are `RESTRICT` (history is never silently deleted); **partial unique index** `(ProfessionalId, StartAtUtc) WHERE Status = 'Confirmed'` — last line of defence against identical-slot races.
* `Services`: `CHECK (DurationMinutes > 0)`. Indexes on `(ProfessionalId, StartAtUtc, EndAtUtc)` for the overlap query.

Authorization:

* **Role checks** in handlers (`RequireRole`): only `Professional` can create/modify services and availability; only `Client` can book.
* **Ownership checks**: a service/availability can only be changed by its owner (`403` otherwise); an appointment can only be cancelled by its client or its professional; `appointments/mine` is filtered by the caller's id at query level, so one user can never read another's appointments. Identity is always taken from the auth cookie, never from the request body.
* Passwords are hashed by Identity (PBKDF2); password policy is mirrored in the frontend form.

## 5. Temporal Conflict Logic & Edge Cases

Appointments are half-open intervals `[StartAtUtc, EndAtUtc)` where `EndAtUtc = StartAtUtc + Service.DurationMinutes` (computed server-side — the client only sends the start).

A booking is accepted only if:

1. **Rule 0 – future:** `Start > now`, else `400 Bad Request`.
2. **Rule 1 – availability:** some window of that professional covers `[Start, End)` entirely (same UTC day, `window.Start ≤ Start` and `End ≤ window.End`), else `422`.
3. **Rule 2 – no conflict:** no **Confirmed** appointment of the same professional satisfies

   `existing.StartAtUtc < requested.EndAtUtc  AND  existing.EndAtUtc > requested.StartAtUtc`

   else `409 Conflict`.

| Case | Result |
|---|---|
| Existing 10:00–11:00, new 11:00–12:00 (touch) | **Allowed** (strict `<` / `>`) |
| Existing 10:00–11:00, new 09:00–10:00 (touch) | **Allowed** |
| Partial overlap (either side), full containment (either direction), identical slot | **409** |
| Existing appointment is `Cancelled` | Does not block |
| Same time, different professional | Allowed |
| Start in the past / exactly now | 400 |
| Outside window, straddling window edge, other weekday, crossing midnight | 422 |

**Concurrency.** Check-then-insert is a classic race. The booking handler runs inside `ExecuteExclusiveAsync`: an in-process per-professional lock plus a `Serializable` transaction, so the overlap query and the insert are atomic for that professional. The partial unique index is a second safety net (identical start ⇒ `DbUpdateException` ⇒ translated into `409`). Slots offered by the explorer are computed with the same `TimeRange.Overlaps` function, and the UI refreshes slots after a `409`. *Limit:* the in-process lock is correct for a single instance; for multi-instance deployments use a PostgreSQL `EXCLUDE USING gist (professional_id WITH =, tstzrange(start, end) WITH &&) WHERE (status = 'Confirmed')` constraint (or an advisory lock) — see §6.

Slot grid: free slots start on a 15-minute grid inside windows, exclude confirmed appointments and the past.

## 6. Intentionally Left Out & Future Improvements

* Time zones: availability and display are UTC for unambiguous semantics; per-professional time zone (IANA) with DST-aware expansion of weekly rules is the obvious next step.
* Holidays/exceptions to weekly rules, overlap/merge validation between a professional's own windows (the slot calculator de-duplicates instead).
* Email/SMS notifications, reminders, rescheduling, cancellation policies/cut-off windows, payments (price is informational).
* PostgreSQL `EXCLUDE` constraint / distributed lock (multi-instance), provider-specific migrations, optimistic concurrency tokens on mutable rows.
* CSRF double-submit token, refresh/lockout UX, email confirmation and password reset, backend-driven i18n.
* Frontend automated tests (the backend carries the critical logic and the test effort), pagination of lists.

## 7. AI Tooling Transparency

Claude (Claude Code) was used under my architectural direction to scaffold the solution and boilerplate (project wiring, DTOs, controllers, forms), to draft the xUnit test matrix (boundary-touch, partial/enclosing overlap, cancelled, past, availability, ownership, concurrency) and to cross-check edge cases. Design choices (Clean Architecture + CQRS without DDD, UTC-only, cookie auth, rule/status mapping, the unique-index + lock concurrency strategy) are mine and are recorded above. All 113 backend tests pass, and the main UI flows (login, catalog, slot picker, booking, cancel, professional dashboard) were exercised in a browser against the running app.
