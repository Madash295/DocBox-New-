using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class TrashedFile
{
    public int Id { get; set; }

    public string FilePath { get; set; } = null!;

    public DateTime DeletedAt { get; set; }

    public string UserId { get; set; } = null!;
}
