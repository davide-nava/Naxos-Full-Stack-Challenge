namespace Naxos.Domain.Entities;

/// <summary>A bookable service offered by a professional.</summary>
public class Service
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Owner (professional) of the service.</summary>
    public Guid ProfessionalId { get; set; }

    /// <summary>Owner navigation.</summary>
    public User? Professional { get; set; }

    /// <summary>Service name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Service description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Duration in minutes (drives the appointment end time).</summary>
    public int DurationMinutes { get; set; }

    /// <summary>Price.</summary>
    public decimal Price { get; set; }

    /// <summary>Inactive services cannot be booked.</summary>
    public bool IsActive { get; set; } = true;
}
