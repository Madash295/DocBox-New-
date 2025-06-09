using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class UserActivity
{
    public int UserActivityId { get; set; }

    public int UserId { get; set; }

    public DateTime LoginTime { get; set; }

    public virtual User User { get; set; } = null!;
}
