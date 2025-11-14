using System;
using System.Collections.Generic;

namespace AirCloud.Models;

public partial class CustomerSupportAuto
{
    public int AutoResponseId { get; set; }

    public string Keyword { get; set; } = null!;

    public string ResponseText { get; set; } = null!;

    public bool? IsActive { get; set; }

    public DateTime? CreatedAt { get; set; }
}
