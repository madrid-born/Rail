using Microsoft.EntityFrameworkCore;

namespace Rail.Api.Models;

public partial class AppDbContext
{
    public DbSet<FeedbackReport> FeedbackReports => Set<FeedbackReport>();
    public DbSet<FeedbackReply> FeedbackReplies => Set<FeedbackReply>();

    private static void ConfigureFeedback(ModelBuilder builder)
    {
        builder.Entity<FeedbackReport>(report =>
        {
            report.ToTable("FeedbackReports", "app");
            report.Property(r => r.Id).ValueGeneratedNever();
            report.Property(r => r.GuestCodeHash).HasMaxLength(64).IsUnicode(false);
            report.Property(r => r.GuestEmail).HasMaxLength(254);
            report.Property(r => r.Kind).HasMaxLength(20).IsUnicode(false);
            report.Property(r => r.Area).HasMaxLength(30).IsUnicode(false);
            report.Property(r => r.Description).HasMaxLength(4000);
            report.Property(r => r.ReadAtUtc).IsConcurrencyToken();
            report.Property(r => r.ReadById).HasMaxLength(450);
            report.HasOne(r => r.Reporter).WithMany().HasForeignKey(r => r.ReporterId)
                .OnDelete(DeleteBehavior.SetNull);
            report.HasIndex(r => new { r.ReadAtUtc, r.CreatedAtUtc, r.Id });
            report.HasIndex(r => new { r.ReporterId, r.CreatedAtUtc, r.Id });
        });
        builder.Entity<FeedbackReply>(reply =>
        {
            reply.ToTable("FeedbackReplies", "app");
            reply.Property(r => r.Id).ValueGeneratedNever();
            reply.Property(r => r.AuthorId).HasMaxLength(450);
            reply.Property(r => r.Message).HasMaxLength(4000);
            reply.Property(r => r.EmailStatus).HasMaxLength(12).IsUnicode(false);
            reply.HasOne<FeedbackReport>().WithMany(r => r.Replies).HasForeignKey(r => r.ReportId);
            reply.HasIndex(r => new { r.ReportId, r.CreatedAtUtc, r.Id });
        });
    }
}
