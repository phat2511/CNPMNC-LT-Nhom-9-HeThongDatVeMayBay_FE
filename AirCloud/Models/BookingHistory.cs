using System;
using System.Collections.Generic;

namespace AirCloud.Models;

public partial class BookingHistory
{
    public int BookingHistoryId { get; set; }

    public int BookingId { get; set; }

    public string? OldStatus { get; set; }

    public string NewStatus { get; set; } = null!;

    public DateTime? ChangedAt { get; set; }

    public int? ChangedBy { get; set; }

    public string? Note { get; set; }

    public virtual Booking Booking { get; set; } = null!;

    public virtual Account? ChangedByNavigation { get; set; }
}
