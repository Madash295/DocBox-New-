using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class FileShareLog
{
    public int FileShareLogId { get; set; }

    public int FileVersionId { get; set; }

    public int OwnerUserId { get; set; }

    public int SharedWithUserId { get; set; }

    public DateTime ShareTime { get; set; }

    public virtual FileVersion FileVersion { get; set; } = null!;

    public virtual User OwnerUser { get; set; } = null!;

    public virtual User SharedWithUser { get; set; } = null!;
}
