using System;
using System.Collections.Generic;

namespace AirCloud.Models;

public partial class Airline
{
    public string AirlineCode { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string? Website { get; set; }

    public string? LogoUrl { get; set; }

    public string? Country { get; set; }

    public virtual ICollection<Flight> Flights { get; set; } = new List<Flight>();
}
