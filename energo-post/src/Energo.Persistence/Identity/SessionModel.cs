using Microsoft.EntityFrameworkCore;

namespace Energo.Persistence.Identity;

internal static class SessionModel
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SessionFamilyRow>(b =>
        {
            b.ToTable("session_family", "access", t =>
                t.HasCheckConstraint("ck_session_family_lifetime", "\"CreatedAt\" < \"ExpiresAt\""));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.ExpiresAt);
        });
        model.Entity<RefreshTokenRow>(b =>
        {
            b.ToTable("refresh_token", "access", t =>
            {
                t.HasCheckConstraint("ck_refresh_token_hash", "octet_length(\"TokenHash\") = 32");
                t.HasCheckConstraint("ck_refresh_csrf_hash", "octet_length(\"CsrfHash\") = 32");
                t.HasCheckConstraint("ck_refresh_token_lifetime", "\"IssuedAt\" < \"ExpiresAt\"");
            });
            b.HasKey(x => x.TokenHash);
            b.Property(x => x.TokenHash).ValueGeneratedNever();
            b.Property(x => x.UsedAt).IsConcurrencyToken();
            b.HasOne<SessionFamilyRow>().WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.FamilyId).IsUnique().HasFilter("\"UsedAt\" IS NULL");
        });
        model.Entity<IntegrationTokenRow>(b =>
        {
            b.ToTable("integration_token", "access", t =>
            {
                t.HasCheckConstraint("ck_integration_token_hash", "octet_length(\"TokenHash\") = 32");
                t.HasCheckConstraint("ck_integration_token_lifetime",
                    "\"IssuedAt\" < \"ExpiresAt\" AND \"ExpiresAt\" - \"IssuedAt\" <= interval '90 days'");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(500);
            JsonStorage.Configure(b.Property(x => x.Scope));
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.IssuerId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<LoginAttemptRow>(b =>
        {
            b.ToTable("login_attempt", "access", t =>
            {
                t.HasCheckConstraint("ck_login_attempt_account_hash", "octet_length(\"AccountHash\") = 32");
                t.HasCheckConstraint("ck_login_attempt_address_hash", "octet_length(\"AddressHash\") = 32");
            });
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.AccountHash, x.AttemptedAt });
            b.HasIndex(x => new { x.AddressHash, x.AttemptedAt });
            b.HasIndex(x => x.AttemptedAt);
        });
    }
}
