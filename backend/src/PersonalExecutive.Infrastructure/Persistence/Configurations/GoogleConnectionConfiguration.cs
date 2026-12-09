using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>google_connections</c>: the single OAuth connection of the single user. The token columns hold
/// Data Protection ciphertext (never plain values); the status is a string, and the account email is
/// nullable until Gmail can read the profile.
/// </summary>
public sealed class GoogleConnectionConfiguration : IEntityTypeConfiguration<GoogleConnection>
{
    public void Configure(EntityTypeBuilder<GoogleConnection> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("google_connections");

        builder.HasKey(connection => connection.Id);

        builder.Property(connection => connection.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(connection => connection.AccountEmail)
            .HasColumnName("account_email")
            .HasMaxLength(320);

        builder.Property(connection => connection.GrantedScopes)
            .HasColumnName("granted_scopes")
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(connection => connection.EncryptedRefreshToken)
            .HasColumnName("encrypted_refresh_token")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(connection => connection.EncryptedAccessToken)
            .HasColumnName("encrypted_access_token")
            .HasColumnType("text");

        builder.Property(connection => connection.AccessTokenExpiresAtUtc)
            .HasColumnName("access_token_expires_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(connection => connection.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(connection => connection.ConnectedAtUtc)
            .HasColumnName("connected_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(connection => connection.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(connection => connection.LastErrorCode)
            .HasColumnName("last_error_code")
            .HasMaxLength(100);

        // Derived from the stored text: never a column.
        builder.Ignore(connection => connection.Scopes);
        builder.Ignore(connection => connection.IsConnected);
    }
}
