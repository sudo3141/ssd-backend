using CodeRoom.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeRoom.Infrastructure.Persistence.Configurations;

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("Rooms");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Name).HasMaxLength(Room.NameMaxLength).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(Room.DescriptionMaxLength);
        builder.Property(r => r.Visibility).HasConversion<string>().HasMaxLength(16);

        builder.HasOne(r => r.Language)
            .WithMany()
            .HasForeignKey(r => r.LanguageId)
            .OnDelete(DeleteBehavior.SetNull);

        // An account that still owns rooms cannot be deleted by accident; ownership is handed over first.
        builder.HasOne(r => r.Owner)
            .WithMany()
            .HasForeignKey(r => r.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => r.Visibility); // public room search
    }
}

internal sealed class RoomMemberConfiguration : IEntityTypeConfiguration<RoomMember>
{
    public void Configure(EntityTypeBuilder<RoomMember> builder)
    {
        builder.ToTable("RoomMembers");
        builder.HasKey(m => new { m.RoomId, m.UserId });

        builder.Property(m => m.Role).HasConversion<string>().HasMaxLength(16);

        builder.HasOne(m => m.Room)
            .WithMany(r => r.Members)
            .HasForeignKey(m => m.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(m => m.User)
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(m => m.UserId); // "my rooms"
    }
}

internal sealed class RoomFolderConfiguration : IEntityTypeConfiguration<RoomFolder>
{
    public void Configure(EntityTypeBuilder<RoomFolder> builder)
    {
        builder.ToTable("RoomFolders");
        builder.HasKey(f => f.Id);

        builder.Property(f => f.Name).HasMaxLength(Domain.Rooms.FileNames.MaxLength).IsRequired();

        builder.HasOne(f => f.Room)
            .WithMany(r => r.Folders)
            .HasForeignKey(f => f.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a folder deletes everything inside it (the database cascades down the tree).
        builder.HasOne(f => f.Parent)
            .WithMany(f => f.Children)
            .HasForeignKey(f => f.ParentId)
            .OnDelete(DeleteBehavior.Cascade);

        // No two subfolders with the same name in one folder (case-insensitive, like the collation).
        builder.HasIndex(f => new { f.ParentId, f.Name }).IsUnique();
    }
}

internal sealed class RoomFileConfiguration : IEntityTypeConfiguration<RoomFile>
{
    public void Configure(EntityTypeBuilder<RoomFile> builder)
    {
        builder.ToTable("RoomFiles");
        builder.HasKey(f => f.Id);

        builder.Property(f => f.Name).HasMaxLength(Domain.Rooms.FileNames.MaxLength).IsRequired();
        builder.Property(f => f.Content).HasColumnType("longtext").IsRequired();

        builder.HasOne(f => f.Room)
            .WithMany(r => r.Files)
            .HasForeignKey(f => f.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(f => f.Folder)
            .WithMany(f => f.Files)
            .HasForeignKey(f => f.FolderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(f => f.UpdatedBy)
            .WithMany()
            .HasForeignKey(f => f.UpdatedById)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(f => new { f.FolderId, f.Name }).IsUnique();
        builder.HasIndex(f => f.RoomId);
    }
}

internal sealed class RoomFileUpdateConfiguration : IEntityTypeConfiguration<RoomFileUpdate>
{
    public void Configure(EntityTypeBuilder<RoomFileUpdate> builder)
    {
        builder.ToTable("RoomFileUpdates");
        builder.HasKey(u => u.Id);

        builder.Property(u => u.Data).HasColumnType("longblob").IsRequired();

        builder.HasOne(u => u.File)
            .WithMany(f => f.Updates)
            .HasForeignKey(u => u.FileId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(u => new { u.FileId, u.Seq }).IsUnique();
    }
}
