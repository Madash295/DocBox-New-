using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class OtpRecord
{
    public int Id { get; set; }

    public string Email { get; set; } = null!;

    public string Otp { get; set; } = null!;

    public DateTime ExpiryTime { get; set; }
}
