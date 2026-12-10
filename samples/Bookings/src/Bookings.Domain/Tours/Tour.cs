using Bookings.Domain.Common;

namespace Bookings.Domain.Tours;

public readonly record struct TourId(Guid Value)
{
    public static TourId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

/// <summary>Something we run on a schedule: a walking tour, a kayak trip, a cooking class.</summary>
public sealed class Tour(TourId id, string name, Money pricePerPerson, TimeSpan duration)
{
    public TourId Id { get; } = id;

    public string Name { get; private set; } = name;

    public Money PricePerPerson { get; private set; } = pricePerPerson;

    public TimeSpan Duration { get; } = duration;

    public string Description { get; private set; } = string.Empty;

    public string MeetingPoint { get; private set; } = string.Empty;

    public bool IsRetired { get; private set; }

    public void Reprice(Money price)
    {
        ArgumentNullException.ThrowIfNull(price);
        PricePerPerson = price;
    }

    public void Describe(string description, string meetingPoint)
    {
        Description = description.Trim();
        MeetingPoint = meetingPoint.Trim();
    }

    public void Retire() => IsRetired = true;
}
