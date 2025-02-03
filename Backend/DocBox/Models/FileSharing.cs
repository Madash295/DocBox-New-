using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class FileSharing
{
    public int FileSharingId { get; set; }

    public string FilePath { get; set; } = null!;

    public int OwnerUserId { get; set; }

    public int SharedWithUserId { get; set; }

    public DateTime? ExpirationTime { get; set; }

    public DateTime? CreatedAt { get; set; }

    public virtual ICollection<FileAccessControl> FileAccessControls { get; set; } = new List<FileAccessControl>();

    public virtual User OwnerUser { get; set; } = null!;

    public virtual User SharedWithUser { get; set; } = null!;
}
