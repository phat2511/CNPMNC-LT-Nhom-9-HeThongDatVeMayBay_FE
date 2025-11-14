using System;
using System.Collections.Generic;

namespace AirCloud.Models;

public partial class TransactionHistory
{
    public int TransactionHistoryId { get; set; }

    public int PaymentId { get; set; }

    public string ActionType { get; set; } = null!;

    public decimal Amount { get; set; }

    public DateTime? CreatedAt { get; set; }

    public int? PerformedBy { get; set; }

    public string? Note { get; set; }

    public virtual Payment Payment { get; set; } = null!;

    public virtual Account? PerformedByNavigation { get; set; }
}
