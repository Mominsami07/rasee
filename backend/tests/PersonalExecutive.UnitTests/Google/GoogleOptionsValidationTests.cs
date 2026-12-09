using System.ComponentModel.DataAnnotations;
using PersonalExecutive.Api.Configuration;

namespace PersonalExecutive.UnitTests.Google;

/// <summary>
/// Startup validation of <c>Google:*</c>: the redirect must be loopback, the endpoints https (http
/// only for a loopback fake server) and the key ring outside the repository. A missing client id is
/// allowed (fake mode).
/// </summary>
public sealed class GoogleOptionsValidationTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5080/api/google/oauth/callback", true)]
    [InlineData("http://localhost:5080/api/google/oauth/callback", true)]
    [InlineData("https://127.0.0.1:5080/api/google/oauth/callback", true)]
    [InlineData("http://example.com/api/google/oauth/callback", false)]
    [InlineData("http://192.168.1.10:5080/callback", false)]
    [InlineData("/api/google/oauth/callback", false)]
    [InlineData("", false)]
    public void The_redirect_uri_must_be_absolute_and_loopback(string redirectUri, bool valid) =>
        Assert.Equal(valid, GoogleOptionsValidation.ValidateRedirectUri(redirectUri) == ValidationResult.Success);

    [Theory]
    [InlineData("https://oauth2.googleapis.com/token", true)]
    [InlineData("http://127.0.0.1:9999/token", true)]
    [InlineData("http://localhost:9999/token", true)]
    [InlineData("http://oauth2.googleapis.com/token", false)]
    [InlineData("ftp://oauth2.googleapis.com/token", false)]
    [InlineData("not a url", false)]
    public void An_endpoint_must_be_https_except_for_loopback_http(string endpoint, bool valid) =>
        Assert.Equal(
            valid,
            GoogleOptionsValidation.ValidateEndpoint("Google:TokenEndpoint", endpoint) == ValidationResult.Success);

    [Fact]
    public void A_missing_client_id_is_valid_because_the_app_runs_in_fake_mode() =>
        Assert.Equal(ValidationResult.Success, GoogleOptionsValidation.ValidateClientId(null));

    [Fact]
    public void The_key_ring_must_be_outside_the_repository()
    {
        var repositoryRoot = Directory.GetCurrentDirectory();
        var inside = Path.Combine(repositoryRoot, "keys");

        Assert.NotEqual(ValidationResult.Success, GoogleOptionsValidation.ValidateKeyRingPath(inside));
        Assert.Equal(
            ValidationResult.Success,
            GoogleOptionsValidation.ValidateKeyRingPath(Path.Combine(Path.GetTempPath(), "personal-executive-keys")));
    }

    [Fact]
    public void The_frontend_base_url_must_be_absolute()
    {
        Assert.Equal(ValidationResult.Success, GoogleOptionsValidation.ValidateFrontendBaseUrl("http://localhost:5173"));
        Assert.NotEqual(ValidationResult.Success, GoogleOptionsValidation.ValidateFrontendBaseUrl("localhost:5173"));
    }
}
