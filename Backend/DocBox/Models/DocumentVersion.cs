using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class DocumentVersion
{
    public int VersionId { get; set; }

    public string FilePath { get; set; } = null!;

    public string DocKey { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public int UserId { get; set; }

    public int? OwnerUserId { get; set; }

    public string? ChangesUrl { get; set; }

    public string? PreviousVersionUrl { get; set; }

    public virtual User? OwnerUser { get; set; }

    public virtual User User { get; set; } = null!;
}
