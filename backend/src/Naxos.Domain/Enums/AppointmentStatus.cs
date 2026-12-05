namespace Naxos.Domain.Enums;

/// <summary>Lifecycle state of an appointment.</summary>
public enum AppointmentStatus
{
    /// <summary>The appointment is active and blocks the professional's calendar.</summary>
    Confirmed = 0,

    /// <summary>The appointment was cancelled and no longer blocks the calendar.</summary>
    Cancelled = 1,
}
