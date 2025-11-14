using System;
using System.Collections.Generic;

namespace AirCloud.Models;

public partial class Review
{
    public int ReviewId { get; set; }

    public int AccountId { get; set; }

    public string TargetType { get; set; } = null!;

    public int? TargetId { get; set; }

    public byte Rating { get; set; }

    public string? Title { get; set; }

    public string? Content { get; set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public int? ApprovedBy { get; set; }

    public virtual Account Account { get; set; } = null!;

    public virtual Account? ApprovedByNavigation { get; set; }
}
