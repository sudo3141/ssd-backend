using CodeRoom.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeRoom.Infrastructure.Persistence.Configurations;

internal sealed class LanguageConfiguration : IEntityTypeConfiguration<Language>
{
    public void Configure(EntityTypeBuilder<Language> builder)
    {
        builder.ToTable("Languages");
        builder.HasKey(l => l.Id);

        builder.Property(l => l.Key).HasMaxLength(32).IsRequired();
        builder.HasIndex(l => l.Key).IsUnique();
        builder.Property(l => l.Name).HasMaxLength(64).IsRequired();
        builder.Property(l => l.MonacoId).HasMaxLength(32).IsRequired();
        builder.Property(l => l.FileExtension).HasMaxLength(16).IsRequired();

        builder.HasData(SeedData.Languages);
    }
}

internal sealed class TemplateConfiguration : IEntityTypeConfiguration<Template>
{
    public void Configure(EntityTypeBuilder<Template> builder)
    {
        builder.ToTable("Templates");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Name).HasMaxLength(80).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(500);

        builder.HasOne(t => t.Language)
            .WithMany(l => l.Templates)
            .HasForeignKey(t => t.LanguageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(SeedData.Templates);
    }
}

internal sealed class TemplateFileConfiguration : IEntityTypeConfiguration<TemplateFile>
{
    public void Configure(EntityTypeBuilder<TemplateFile> builder)
    {
        builder.ToTable("TemplateFiles");
        builder.HasKey(f => f.Id);

        builder.Property(f => f.Path).HasMaxLength(1024).IsRequired();
        builder.Property(f => f.Content).HasColumnType("longtext").IsRequired();

        builder.HasOne(f => f.Template)
            .WithMany(t => t.Files)
            .HasForeignKey(f => f.TemplateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasData(SeedData.TemplateFiles);
    }
}
