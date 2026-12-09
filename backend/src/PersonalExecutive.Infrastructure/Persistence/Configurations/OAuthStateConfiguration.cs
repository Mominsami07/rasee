using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>oauth_states</c>: pending authorizations. The state value is unique (the callback looks it up),
/// the PKCE verifier is ciphertext and the row expires after 10 minutes. Rows are swept on start.
/// </summary>
public sealed class OAuthStateConfiguration : IEntityTypeConfiguration<OAuthState>
{
    public void Configure(EntityTypeBuilder<OAuthState> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("oauth_states");

        builder.HasKey(state => state.Id);

        builder.Property(state => state.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(state => state.State)
            .HasColumnName("state")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(state => state.EncryptedCodeVerifier)
            .HasColumnName("encrypted_code_verifier")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(state => state.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(state => state.ExpiresAtUtc)
            .HasColumnName("expires_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(state => state.Used)
            .HasColumnName("used")
            .IsRequired();

        builder.HasIndex(state => state.State)
            .IsUnique()
            .HasDatabaseName("ux_oauth_states_state");

        builder.HasIndex(state => state.ExpiresAtUtc)
            .HasDatabaseName("ix_oauth_states_expires_at_utc");
    }
}
