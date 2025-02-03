using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class FileAccessControl
{
    public int AccessControlId { get; set; }

    public int FileSharingId { get; set; }

    public int AccessTypeId { get; set; }

    public bool IsAllowed { get; set; }

    public DateTime? StartTime { get; set; }

    public DateTime? EndTime { get; set; }

    public virtual AccessType AccessType { get; set; } = null!;

    public virtual FileSharing FileSharing { get; set; } = null!;
}
