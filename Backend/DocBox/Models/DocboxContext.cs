using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;

namespace DocBox.Models;

public partial class DocboxContext : DbContext
{
    public DocboxContext()
    {
    }

    public DocboxContext(DbContextOptions<DocboxContext> options)
        : base(options)
    {
    }

    public virtual DbSet<AccessType> AccessTypes { get; set; }

    public virtual DbSet<Company> Companies { get; set; }

    public virtual DbSet<FileAccessControl> FileAccessControls { get; set; }

    public virtual DbSet<FileAccessLog> FileAccessLogs { get; set; }

    public virtual DbSet<FileShareLog> FileShareLogs { get; set; }

    public virtual DbSet<FileSharing> FileSharings { get; set; }

    public virtual DbSet<FileVersion> FileVersions { get; set; }

    public virtual DbSet<OtpRecord> OtpRecords { get; set; }

    public virtual DbSet<TrashedFile> TrashedFiles { get; set; }

    public virtual DbSet<User> Users { get; set; }

    public virtual DbSet<UserActivity> UserActivities { get; set; }

   
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AccessType>(entity =>
        {
            entity.HasKey(e => e.AccessTypeId).HasName("PK__AccessTy__50AA73FACA192FE6");

            entity.ToTable("AccessType");

            entity.HasIndex(e => e.AccessName, "UQ__AccessTy__9D854BC5F61187C2").IsUnique();

            entity.Property(e => e.AccessTypeId).HasColumnName("AccessTypeID");
            entity.Property(e => e.AccessName).HasMaxLength(50);
            entity.Property(e => e.RequiresTimeRestriction).HasDefaultValue(false);
        });

        modelBuilder.Entity<Company>(entity =>
        {
            entity.HasKey(e => e.CompanyId).HasName("PK__Companie__2D971C4C7EEA2FFA");

            entity.Property(e => e.CompanyId).HasColumnName("CompanyID");
            entity.Property(e => e.CompanyName)
                .HasMaxLength(100)
                .IsUnicode(false);
            entity.Property(e => e.CompanyRepository)
                .HasMaxLength(255)
                .IsUnicode(false);
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnType("datetime");
        });

        modelBuilder.Entity<FileAccessControl>(entity =>
        {
            entity.HasKey(e => e.AccessControlId).HasName("PK__FileAcce__EDBD58B2D2A9D83E");

            entity.ToTable("FileAccessControl");

            entity.Property(e => e.AccessControlId).HasColumnName("AccessControlID");
            entity.Property(e => e.AccessTypeId).HasColumnName("AccessTypeID");
            entity.Property(e => e.EndTime).HasColumnType("datetime");
            entity.Property(e => e.FileSharingId).HasColumnName("FileSharingID");
            entity.Property(e => e.StartTime).HasColumnType("datetime");

            entity.HasOne(d => d.AccessType).WithMany(p => p.FileAccessControls)
                .HasForeignKey(d => d.AccessTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__FileAcces__Acces__2DE6D218");

            entity.HasOne(d => d.FileSharing).WithMany(p => p.FileAccessControls)
                .HasForeignKey(d => d.FileSharingId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__FileAcces__FileS__2CF2ADDF");
        });

        modelBuilder.Entity<FileAccessLog>(entity =>
        {
            entity.HasKey(e => e.FileAccessLogId).HasName("PK__FileAcce__C7EA9BF39F7CE210");

            entity.ToTable("FileAccessLog");

            entity.HasIndex(e => e.AccessTime, "IX_FileAccessLog_AccessTime");

            entity.HasIndex(e => e.FileVersionId, "IX_FileAccessLog_FileVersionId");

            entity.HasIndex(e => e.UserId, "IX_FileAccessLog_UserId");

            entity.Property(e => e.AccessTime)
                .HasDefaultValueSql("(getdate())")
                .HasColumnType("datetime");
            entity.Property(e => e.AccessType).HasMaxLength(50);

            entity.HasOne(d => d.FileVersion).WithMany(p => p.FileAccessLogs)
                .HasForeignKey(d => d.FileVersionId)
                .HasConstraintName("FK_FileAccessLog_FileVersion");

            entity.HasOne(d => d.User).WithMany(p => p.FileAccessLogs)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("FK_FileAccessLog_User");
        });

        modelBuilder.Entity<FileShareLog>(entity =>
        {
            entity.HasKey(e => e.FileShareLogId).HasName("PK__FileShar__182E8D7EECA7DE80");

            entity.ToTable("FileShareLog");

            entity.HasIndex(e => e.FileVersionId, "IX_FileShareLog_FileVersionId");

            entity.HasIndex(e => e.OwnerUserId, "IX_FileShareLog_OwnerUserId");

            entity.HasIndex(e => e.ShareTime, "IX_FileShareLog_ShareTime");

            entity.HasIndex(e => e.SharedWithUserId, "IX_FileShareLog_SharedWithUserId");

            entity.Property(e => e.ShareTime)
                .HasDefaultValueSql("(getdate())")
                .HasColumnType("datetime");

            entity.HasOne(d => d.FileVersion).WithMany(p => p.FileShareLogs)
                .HasForeignKey(d => d.FileVersionId)
                .HasConstraintName("FK_FileShareLog_FileVersion");

            entity.HasOne(d => d.OwnerUser).WithMany(p => p.FileShareLogOwnerUsers)
                .HasForeignKey(d => d.OwnerUserId)
                .HasConstraintName("FK_FileShareLog_OwnerUser");

            entity.HasOne(d => d.SharedWithUser).WithMany(p => p.FileShareLogSharedWithUsers)
                .HasForeignKey(d => d.SharedWithUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FileShareLog_SharedWithUser");
        });

        modelBuilder.Entity<FileSharing>(entity =>
        {
            entity.HasKey(e => e.FileSharingId).HasName("PK__FileShar__BDEBD00097E62126");

            entity.ToTable("FileSharing");

            entity.Property(e => e.FileSharingId).HasColumnName("FileSharingID");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnType("datetime");
            entity.Property(e => e.ExpirationTime).HasColumnType("datetime");
            entity.Property(e => e.OwnerUserId).HasColumnName("OwnerUserID");
            entity.Property(e => e.SharedWithUserId).HasColumnName("SharedWithUserID");

            entity.HasOne(d => d.OwnerUser).WithMany(p => p.FileSharingOwnerUsers)
                .HasForeignKey(d => d.OwnerUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__FileShari__Owner__25518C17");

            entity.HasOne(d => d.SharedWithUser).WithMany(p => p.FileSharingSharedWithUsers)
                .HasForeignKey(d => d.SharedWithUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__FileShari__Share__2645B050");
        });

        modelBuilder.Entity<FileVersion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__FileVers__3214EC072A452F12");

            entity.Property(e => e.Created).HasColumnType("datetime");
            entity.Property(e => e.FilePath).HasMaxLength(255);

            entity.HasOne(d => d.User).WithMany(p => p.FileVersions)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_User");
        });

        modelBuilder.Entity<OtpRecord>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__OtpRecor__3214EC077F2D40D5");

            entity.Property(e => e.Email).HasMaxLength(255);
            entity.Property(e => e.ExpiryTime).HasColumnType("datetime");
            entity.Property(e => e.Otp).HasMaxLength(6);
        });

        modelBuilder.Entity<TrashedFile>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__TrashedF__3214EC0755DC37ED");

            entity.Property(e => e.DeletedAt).HasColumnType("datetime");
            entity.Property(e => e.UserId).HasMaxLength(450);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.UserId).HasName("PK__Users__1788CCAC5A1217A5");

            entity.HasIndex(e => e.Username, "UQ__Users__536C85E4C0E320FB").IsUnique();

            entity.HasIndex(e => e.Email, "UQ__Users__A9D1053486706793").IsUnique();

            entity.Property(e => e.UserId).HasColumnName("UserID");
            entity.Property(e => e.CompanyId).HasColumnName("CompanyID");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnType("datetime");
            entity.Property(e => e.Email)
                .HasMaxLength(100)
                .IsUnicode(false);
            entity.Property(e => e.PasswordHash)
                .HasMaxLength(255)
                .IsUnicode(false);
            entity.Property(e => e.Role)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.Username)
                .HasMaxLength(50)
                .IsUnicode(false);

            entity.HasOne(d => d.Company).WithMany(p => p.Users)
                .HasForeignKey(d => d.CompanyId)
                .HasConstraintName("FK__Users__CompanyID__4CA06362");
        });

        modelBuilder.Entity<UserActivity>(entity =>
        {
            entity.HasKey(e => e.UserActivityId).HasName("PK__UserActi__82560483F224C035");

            entity.ToTable("UserActivity");

            entity.Property(e => e.LoginTime).HasColumnType("datetime");

            entity.HasOne(d => d.User).WithMany(p => p.UserActivities)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_UserActivity_User");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
