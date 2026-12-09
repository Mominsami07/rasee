using System.ComponentModel.DataAnnotations;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Options for the PostgreSQL persistence layer. <see cref="ConnectionString"/> is read from
/// <c>ConnectionStrings:Default</c> (user-secrets in Development, or the
/// <c>ConnectionStrings__Default</c> environment variable) and is required.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public const string ConnectionStringKey = "ConnectionStrings:Default";

    public const string MigrateOnStartupKey = "Database:MigrateOnStartup";

    [Required(ErrorMessage = "Configuration '" + ConnectionStringKey + "' is required. Set it with 'dotnet user-secrets set \"ConnectionStrings:Default\" \"...\"' or the 'ConnectionStrings__Default' environment variable.")]
    public string ConnectionString { get; set; } = string.Empty;

    public bool MigrateOnStartup { get; set; }
}
