using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;

namespace DataAnalysis.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Dataset> Datasets => Set<Dataset>();
    public DbSet<AnalysisJob> AnalysisJobs => Set<AnalysisJob>();
    public DbSet<AnalysisResult> AnalysisResults => Set<AnalysisResult>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<Dataset>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.StoredFileName).HasMaxLength(100).IsRequired();
            e.Property(x => x.FileType).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.OwnerId);
            e.HasOne(x => x.Owner).WithMany(u => u.Datasets)
                .HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AnalysisJob>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Error).HasMaxLength(2000);
            e.HasIndex(x => new { x.DatasetId, x.CreatedAt });
            e.HasOne(x => x.Dataset).WithMany(d => d.Jobs)
                .HasForeignKey(x => x.DatasetId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AnalysisResult>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.JsonData).IsRequired();
            e.HasIndex(x => new { x.JobId, x.Type }).IsUnique();
            e.HasOne(x => x.Job).WithMany(j => j.Results)
                .HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
