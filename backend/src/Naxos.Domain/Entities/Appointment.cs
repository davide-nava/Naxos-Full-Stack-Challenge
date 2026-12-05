using Naxos.Domain.Enums;

namespace Naxos.Domain.Entities;

/// <summary>A booking of a service by a client with a professional.</summary>
public class Appointment
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>The booking client.</summary>
    public Guid ClientId { get; set; }

    /// <summary>Client navigation.</summary>
    public User? Client { get; set; }

    /// <summary>The professional being booked.</summary>
    public Guid ProfessionalId { get; set; }

    /// <summary>Professional navigation.</summary>
    public User? Professional { get; set; }

    /// <summary>The booked service.</summary>
    public Guid ServiceId { get; set; }

    /// <summary>Service navigation.</summary>
    public Service? Service { get; set; }

    /// <summary>Start (inclusive, UTC).</summary>
    public DateTime StartAtUtc { get; set; }

    /// <summary>End (exclusive, UTC) = start + service duration.</summary>
    public DateTime EndAtUtc { get; set; }

    /// <summary>Current status.</summary>
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Confirmed;

    /// <summary>Optional client notes.</summary>
    public string? Notes { get; set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; set; }
}
