using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MoriiCoffee.Domain.Aggregates.StoreAggregate.Entities;
using MoriiCoffee.Domain.SeedWork.AggregateRoot;

namespace MoriiCoffee.Domain.Aggregates.StoreAggregate;

/// <summary>
/// Represents a physical Morii Coffee branch location.
/// Acts as the aggregate root for the Store bounded context.
/// Each store has exactly 7 <see cref="StoreOpeningHours"/> child records (one per day of week).
/// </summary>
[Table("Stores")]
public class Store : AggregateRoot
{
    /// <summary>Unique identifier for the store.</summary>
    [Key]
    public Guid Id { get; set; }

    /// <summary>Display name of the store location (e.g., "Morii Coffee - District 1"). Must be unique.</summary>
    [Required]
    [MaxLength(200)]
    public string Name { get; set; } = null!;

    /// <summary>URL-safe slug derived from the store name. Auto-generated if not provided. Must be unique.</summary>
    [Required]
    [MaxLength(200)]
    public string Slug { get; set; } = null!;

    /// <summary>Street address of the store.</summary>
    [Required]
    [MaxLength(500)]
    public string Address { get; set; } = null!;

    /// <summary>Optional district or ward within the city.</summary>
    [MaxLength(100)]
    public string? District { get; set; }

    /// <summary>City where the store is located. Used for city-based filtering.</summary>
    [Required]
    [MaxLength(100)]
    public string City { get; set; } = null!;

    /// <summary>Optional province or region (for stores outside major cities).</summary>
    [MaxLength(100)]
    public string? Province { get; set; }

    /// <summary>Geographic latitude coordinate. Required for map rendering and geolocation sort.</summary>
    public double Latitude { get; set; }

    /// <summary>Geographic longitude coordinate. Required for map rendering and geolocation sort.</summary>
    public double Longitude { get; set; }

    /// <summary>Customer-facing phone number for the store.</summary>
    [Required]
    [MaxLength(20)]
    public string Phone { get; set; } = null!;

    /// <summary>Optional email address for the store.</summary>
    [MaxLength(100)]
    public string? Email { get; set; }

    /// <summary>Optional URL of the store's cover image (full URL, stored verbatim).</summary>
    [MaxLength(500)]
    public string? CoverImageUrl { get; set; }

    /// <summary>
    /// Indicates whether the store is visible on the public store locator page.
    /// Inactive stores remain visible in admin views.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Controls the sort order of this store on the public page. Lower values appear first.</summary>
    public int DisplayOrder { get; set; }

    /// <summary>
    /// The 7 opening hours records for this store — one per day of week (0=Sunday … 6=Saturday).
    /// Always contains exactly 7 entries.
    /// </summary>
    public ICollection<StoreOpeningHours> OpeningHours { get; set; } = new List<StoreOpeningHours>();

    /// <summary>Private parameterless constructor for EF Core deserialization.</summary>
    private Store() { }

    /// <summary>
    /// Creates a new Store aggregate from the provided DTO and pre-computed slug.
    /// </summary>
    public static Store Create(CreateStoreData data, string slug)
    {
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = data.Name,
            Slug = slug,
            Address = data.Address,
            District = data.District,
            City = data.City,
            Province = data.Province,
            Latitude = data.Latitude,
            Longitude = data.Longitude,
            Phone = data.Phone,
            Email = data.Email,
            CoverImageUrl = data.CoverImageUrl,
            IsActive = data.IsActive,
            DisplayOrder = data.DisplayOrder,
        };

        return store;
    }

    /// <summary>Updates all mutable fields of the store. Opening hours are managed separately.</summary>
    public Store Update(CreateStoreData data, string slug)
    {
        Name = data.Name;
        Slug = slug;
        Address = data.Address;
        District = data.District;
        City = data.City;
        Province = data.Province;
        Latitude = data.Latitude;
        Longitude = data.Longitude;
        Phone = data.Phone;
        Email = data.Email;
        CoverImageUrl = data.CoverImageUrl;
        IsActive = data.IsActive;
        DisplayOrder = data.DisplayOrder;
        return this;
    }

    /// <summary>Sets the store's active/inactive status without a full update.</summary>
    public Store SetStatus(bool isActive)
    {
        IsActive = isActive;
        return this;
    }

    /// <summary>Sets the display order for sorting on the public page.</summary>
    public Store SetDisplayOrder(int order)
    {
        DisplayOrder = order;
        return this;
    }

    /// <summary>
    /// Synchronizes opening hours by day, preserving existing child rows when possible.
    /// This avoids transient duplicate (StoreId, DayOfWeek) records during full updates.
    /// </summary>
    public Store ReplaceOpeningHours(IEnumerable<StoreOpeningHoursData> openingHours)
    {
        var requestedHours = openingHours.ToList();
        var requestedDays = requestedHours.Select(hours => hours.DayOfWeek).ToHashSet();

        foreach (var staleHours in OpeningHours.Where(hours => !requestedDays.Contains(hours.DayOfWeek)).ToList())
        {
            OpeningHours.Remove(staleHours);
        }

        foreach (var hours in requestedHours)
        {
            var existingHours = OpeningHours.FirstOrDefault(existing => existing.DayOfWeek == hours.DayOfWeek);
            if (existingHours is null)
            {
                OpeningHours.Add(StoreOpeningHours.Create(
                    Id,
                    hours.DayOfWeek,
                    hours.OpenTime,
                    hours.CloseTime,
                    hours.IsClosed));
                continue;
            }

            existingHours.Update(hours.OpenTime, hours.CloseTime, hours.IsClosed);
        }

        return this;
    }
}

/// <summary>
/// Flat data container used by both Create and Update operations to carry store field values.
/// Avoids duplicating a separate UpdateStoreData type since the fields are identical.
/// </summary>
public record CreateStoreData(
    string Name,
    string? Slug,
    string Address,
    string? District,
    string City,
    string? Province,
    double Latitude,
    double Longitude,
    string Phone,
    string? Email,
    string? CoverImageUrl,
    bool IsActive,
    int DisplayOrder
);

/// <summary>Opening-hours data used to synchronize a store's weekly schedule.</summary>
public record StoreOpeningHoursData(
    int DayOfWeek,
    string OpenTime,
    string CloseTime,
    bool IsClosed
);
