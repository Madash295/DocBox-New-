using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class AccessType
{
    public int AccessTypeId { get; set; }

    public string AccessName { get; set; } = null!;

    public bool? RequiresTimeRestriction { get; set; }

    public virtual ICollection<FileAccessControl> FileAccessControls { get; set; } = new List<FileAccessControl>();
}
