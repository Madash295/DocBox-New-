using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class FileVersion
{
    public int Id { get; set; }

    public string FilePath { get; set; } = null!;

    public int Version { get; set; }

    public DateTime Created { get; set; }

    public byte[] Content { get; set; } = null!;

    public int UserId { get; set; }

    public virtual ICollection<FileAccessLog> FileAccessLogs { get; set; } = new List<FileAccessLog>();

    public virtual ICollection<FileShareLog> FileShareLogs { get; set; } = new List<FileShareLog>();

    public virtual User User { get; set; } = null!;
}
