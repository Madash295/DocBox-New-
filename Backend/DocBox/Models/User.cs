using System;
using System.Collections.Generic;

namespace DocBox.Models;

public partial class User
{
    public int UserId { get; set; }

    public string Username { get; set; } = null!;

    public string PasswordHash { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string Role { get; set; } = null!;

    public int? CompanyId { get; set; }

    public DateTime? CreatedAt { get; set; }

    public virtual Company? Company { get; set; }

    public virtual ICollection<FileSharing> FileSharingOwnerUsers { get; set; } = new List<FileSharing>();

    public virtual ICollection<FileSharing> FileSharingSharedWithUsers { get; set; } = new List<FileSharing>();

    public virtual ICollection<FileVersion> FileVersions { get; set; } = new List<FileVersion>();
}
