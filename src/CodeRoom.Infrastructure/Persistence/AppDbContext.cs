using CodeRoom.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CodeRoom.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<RoomMember> RoomMembers => Set<RoomMember>();
    public DbSet<RoomFolder> RoomFolders => Set<RoomFolder>();
    public DbSet<RoomFile> RoomFiles => Set<RoomFile>();
    public DbSet<RoomFileUpdate> RoomFileUpdates => Set<RoomFileUpdate>();
    public DbSet<Language> Languages => Set<Language>();
    public DbSet<Template> Templates => Set<Template>();
    public DbSet<TemplateFile> TemplateFiles => Set<TemplateFile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Identity's own tables (AspNetUsers, AspNetRoles, ...) are configured by the base class.
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasCharSet("utf8mb4").UseCollation("utf8mb4_unicode_ci");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
