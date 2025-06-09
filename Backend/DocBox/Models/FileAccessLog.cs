using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class FileAccessLog
{
    public int FileAccessLogId { get; set; }

    public int FileVersionId { get; set; }

    public int UserId { get; set; }

    public string AccessType { get; set; } = null!;

    public DateTime AccessTime { get; set; }

    public virtual FileVersion FileVersion { get; set; } = null!;

    public virtual User User { get; set; } = null!;
}
