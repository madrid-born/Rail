using Microsoft.EntityFrameworkCore;

namespace Rail.Api.Models;

public partial class AppDbContext
{
    public DbSet<AppNotice> AppNotices => Set<AppNotice>();
    public DbSet<AppNoticeDismissal> AppNoticeDismissals => Set<AppNoticeDismissal>();

    private static void ConfigureAppNotices(ModelBuilder builder)
    {
        builder.Entity<AppNotice>(notice =>
        {
            notice.ToTable("Notices", "app");
            notice.Property(n => n.Revision).IsConcurrencyToken();
            notice.Property(n => n.Title).HasMaxLength(160);
            notice.Property(n => n.Message).HasMaxLength(4000);
            notice.Property(n => n.ActionLabel).HasMaxLength(80);
            notice.Property(n => n.ActionUrl).HasMaxLength(2048);
            notice.Property(n => n.TargetVersion).HasMaxLength(43);
            notice.Property(n => n.MinimumSupportedVersion).HasMaxLength(43);
            notice.HasIndex(n => new { n.Enabled, n.ArchivedAtUtc, n.Platform });
            notice.HasMany(n => n.Recipients).WithOne().HasForeignKey(r => r.NoticeId);
            notice.HasMany(n => n.Dismissals).WithOne().HasForeignKey(d => d.NoticeId);
        });

        builder.Entity<AppNoticeRecipient>(recipient =>
        {
            recipient.ToTable("NoticeRecipients", "app");
            recipient.HasKey(r => new { r.NoticeId, r.UserId }).IsClustered(false);
            recipient.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId);
        });

        builder.Entity<AppNoticeDismissal>(dismissal =>
        {
            dismissal.ToTable("NoticeDismissals", "app");
            dismissal.HasKey(d => new { d.NoticeId, d.UserId }).IsClustered(false);
            dismissal.HasOne<ApplicationUser>().WithMany().HasForeignKey(d => d.UserId);
        });
    }
}
