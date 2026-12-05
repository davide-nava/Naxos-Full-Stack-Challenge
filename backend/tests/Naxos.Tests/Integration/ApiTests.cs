using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Naxos.Tests.Integration;

/// <summary>Boots the real API (cookie auth, ProblemDetails, seed data) against a temp SQLite file.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbFile = Path.Combine(Path.GetTempPath(), $"naxos-it-{Guid.NewGuid():N}.db");

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = $"Data Source={_dbFile}",
            ["RateLimiting:AuthPermitPerMinute"] = "100000",
        }));
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try { File.Delete(_dbFile + suffix); } catch (IOException) { /* best effort */ }
        }
    }
}

/// <summary>End-to-end HTTP tests: authentication, authorization, ProblemDetails contracts and the booking flow.</summary>
public class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "Demo#1234";

    private HttpClient NewClient() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    private static async Task<HttpClient> LoginAsync(HttpClient client, string email, string password = Password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        return client;
    }

    private async Task<HttpClient> LoginAsAsync(string email) => await LoginAsync(NewClient(), email);

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static async Task<(Guid ServiceId, DateTime Day)> FindAliceServiceAsync(HttpClient client, string name)
    {
        var services = await Json(await client.GetAsync("/api/v1/services"));
        var id = services.EnumerateArray().First(s => s.GetProperty("name").GetString() == name
                                                       && s.GetProperty("professionalName").GetString() == "Alice Moreau")
            .GetProperty("id").GetGuid();
        var day = DateTime.UtcNow.Date.AddDays(14);
        while (day.DayOfWeek != DayOfWeek.Monday)
        {
            day = day.AddDays(1);
        }

        return (id, day);
    }

    [Fact]
    public async Task Health_IsOk()
    {
        var response = await NewClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unauthenticated_Requests_Get401ProblemDetails()
    {
        var response = await NewClient().GetAsync("/api/v1/appointments/mine");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_Unauthenticated_Is401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Login_WithSeededCredentials_SetsHttpOnlyCookie_AndMeReturnsTheUser()
    {
        var client = NewClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "chiara.client@naxos.test", password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("naxos.auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var me = await Json(await client.GetAsync("/api/v1/auth/me"));
        Assert.Equal("Chiara Rossi", me.GetProperty("fullName").GetString());
        Assert.Equal("Client", me.GetProperty("role").GetString());
    }

    [Theory]
    [InlineData("chiara.client@naxos.test", "Wrong#1234")]
    [InlineData("nobody@naxos.test", Password)]
    public async Task Login_WithBadCredentials_Is401(string email, string password)
    {
        var response = await NewClient().PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Login_MissingFields_Is400WithFieldErrors()
    {
        var response = await NewClient().PostAsJsonAsync("/api/v1/auth/login", new { email = "", password = "" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await Json(response);
        Assert.True(body.GetProperty("errors").TryGetProperty("Email", out _));
    }

    [Fact]
    public async Task Logout_InvalidatesTheSession()
    {
        var client = await LoginAsAsync("john.client@naxos.test");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Register_CreatesAccount_SignsIn_AndRejectsDuplicates()
    {
        var email = $"new-{Guid.NewGuid():N}@naxos.test";
        var client = NewClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Str0ngPass", fullName = "New Person", role = "Professional" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Professional", (await Json(await client.GetAsync("/api/v1/auth/me"))).GetProperty("role").GetString());

        var duplicate = await NewClient().PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Str0ngPass", fullName = "Again", role = "Client" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", "Str0ngPass", "Name")]
    [InlineData("a@b.test", "short1A", "Name")]
    [InlineData("a@b.test", "alllowercase1", "Name")]
    [InlineData("a@b.test", "ALLUPPERCASE1", "Name")]
    [InlineData("a@b.test", "NoDigitsHere", "Name")]
    [InlineData("a@b.test", "Str0ngPass", "")]
    public async Task Register_InvalidInput_Is400(string email, string password, string fullName)
    {
        var response = await NewClient().PostAsJsonAsync("/api/v1/auth/register", new { email, password, fullName, role = "Client" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Professionals_AndServices_AreVisibleToClients()
    {
        var client = await LoginAsAsync("chiara.client@naxos.test");

        var pros = await Json(await client.GetAsync("/api/v1/professionals"));
        Assert.Equal(2, pros.GetArrayLength());

        var services = await Json(await client.GetAsync("/api/v1/services"));
        Assert.True(services.GetArrayLength() >= 8);
    }

    [Fact]
    public async Task Client_CannotCreateService_Is403()
    {
        var client = await LoginAsAsync("chiara.client@naxos.test");
        var response = await client.PostAsJsonAsync("/api/v1/services", new { name = "Hack", description = "", durationMinutes = 30, price = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ProfessionalB_CannotEditProfessionalAsService_Is403()
    {
        var alice = await LoginAsAsync("alice.pro@naxos.test");
        var mine = await Json(await alice.GetAsync("/api/v1/services?mine=true"));
        var id = mine[0].GetProperty("id").GetGuid();

        var marco = await LoginAsAsync("marco.pro@naxos.test");
        var response = await marco.PutAsJsonAsync($"/api/v1/services/{id}",
            new { name = "Hacked", description = "", durationMinutes = 30, price = 1, isActive = true });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Professional_CanCreateAndUpdateService_AndManageAvailability()
    {
        var pro = await LoginAsAsync("marco.pro@naxos.test");

        var created = await pro.PostAsJsonAsync("/api/v1/services", new { name = "Quick Chat", description = "d", durationMinutes = 15, price = 10 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await Json(created)).GetProperty("id").GetGuid();

        var updated = await pro.PutAsJsonAsync($"/api/v1/services/{id}",
            new { name = "Quick Chat+", description = "d", durationMinutes = 20, price = 12, isActive = true });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var window = await pro.PostAsJsonAsync("/api/v1/availability", new { dayOfWeek = "Saturday", startTime = "09:00:00", endTime = "12:00:00" });
        Assert.Equal(HttpStatusCode.Created, window.StatusCode);
        var windowId = (await Json(window)).GetProperty("id").GetGuid();

        var invalid = await pro.PostAsJsonAsync("/api/v1/availability", new { dayOfWeek = "Saturday", startTime = "12:00:00", endTime = "09:00:00" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await pro.DeleteAsync($"/api/v1/availability/{windowId}")).StatusCode);
    }

    [Fact]
    public async Task Booking_Flow_ConflictBoundaryAndCancellation()
    {
        var chiara = await LoginAsAsync("chiara.client@naxos.test");
        var (serviceId, day) = await FindAliceServiceAsync(chiara, "Initial Assessment"); // 60 minutes

        Task<HttpResponseMessage> Book(HttpClient c, int hour, int minute = 0) =>
            c.PostAsJsonAsync("/api/v1/appointments", new { serviceId, startAt = day.AddHours(hour).AddMinutes(minute), notes = "hi" });

        // Free slot appears in the explorer, then gets booked.
        var slots = await Json(await chiara.GetAsync($"/api/v1/services/{serviceId}/slots?date={day:yyyy-MM-dd}"));
        Assert.Contains(slots.EnumerateArray(), s => s.GetProperty("startAtUtc").GetDateTime() == day.AddHours(10));

        var booked = await Book(chiara, 10);
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var appointmentId = (await Json(booked)).GetProperty("id").GetGuid();

        // Slot disappears.
        slots = await Json(await chiara.GetAsync($"/api/v1/services/{serviceId}/slots?date={day:yyyy-MM-dd}"));
        Assert.DoesNotContain(slots.EnumerateArray(), s => s.GetProperty("startAtUtc").GetDateTime() == day.AddHours(10));

        // Same slot and partial overlap => 409 ProblemDetails; boundary touch => 201.
        var john = await LoginAsAsync("john.client@naxos.test");
        var conflict = await Book(john, 10);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("application/problem+json", conflict.Content.Headers.ContentType?.MediaType);
        Assert.Equal(409, (await Json(conflict)).GetProperty("status").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await Book(john, 10, 30)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Book(john, 11)).StatusCode);

        // Other client cannot cancel Chiara's appointment; Chiara can; the slot is then free again.
        Assert.Equal(HttpStatusCode.Forbidden, (await john.PostAsync($"/api/v1/appointments/{appointmentId}/cancel", null)).StatusCode);
        var cancel = await chiara.PostAsync($"/api/v1/appointments/{appointmentId}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal("Cancelled", (await Json(cancel)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Created, (await Book(john, 9, 0)).StatusCode); // 09:00-10:00 touches nothing now
        Assert.Equal(HttpStatusCode.Created, (await Book(chiara, 10, 0)).StatusCode); // cancelled slot re-bookable? 10:00 touches 11:00 booking
    }

    [Fact]
    public async Task Booking_InThePast_Is400_OutsideAvailability_Is422()
    {
        var client = await LoginAsAsync("chiara.client@naxos.test");
        var (serviceId, day) = await FindAliceServiceAsync(client, "Follow-up Session");

        var past = await client.PostAsJsonAsync("/api/v1/appointments", new { serviceId, startAt = DateTime.UtcNow.AddDays(-1) });
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);

        var night = await client.PostAsJsonAsync("/api/v1/appointments", new { serviceId, startAt = day.AddHours(3) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, night.StatusCode);
    }

    [Fact]
    public async Task Professional_Cannot_Book()
    {
        var pro = await LoginAsAsync("alice.pro@naxos.test");
        var services = await Json(await pro.GetAsync("/api/v1/services?mine=true"));
        var id = services[0].GetProperty("id").GetGuid();

        var response = await pro.PostAsJsonAsync("/api/v1/appointments", new { serviceId = id, startAt = DateTime.UtcNow.AddDays(30) });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task MyAppointments_AreScopedToTheCaller()
    {
        var chiara = await LoginAsAsync("chiara.client@naxos.test");
        var chiaraList = await Json(await chiara.GetAsync("/api/v1/appointments/mine"));
        Assert.All(chiaraList.EnumerateArray(), a => Assert.Equal("Chiara Rossi", a.GetProperty("clientName").GetString()));

        var marco = await LoginAsAsync("marco.pro@naxos.test");
        var marcoList = await Json(await marco.GetAsync("/api/v1/appointments/mine"));
        Assert.All(marcoList.EnumerateArray(), a => Assert.Equal("Marco Bianchi", a.GetProperty("professionalName").GetString()));
    }

    [Fact]
    public async Task OpenApiDocument_IsServed()
    {
        var response = await NewClient().GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
