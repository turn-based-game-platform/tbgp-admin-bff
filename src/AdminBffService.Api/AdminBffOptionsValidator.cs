using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Hosting;

namespace TurnBasedGame.AdminBffService.Api;

/// <summary>
/// Checks the <c>Bff</c> section: a missing or invalid value stops the start, and the error names its key.
/// </summary>
public sealed class AdminBffOptionsValidator : IValidateOptions<AdminBffOptions>
{
    private const string Section = AdminBffOptions.SectionName;

    public ValidateOptionsResult Validate(string? name, AdminBffOptions options)
    {
        List<string> failures = [.. FailuresOf(options)];
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static IEnumerable<string> FailuresOf(AdminBffOptions options)
    {
        var addresses = new (string Key, string? Value)[]
        {
            (nameof(AdminBffOptions.IdentityUrl), options.IdentityUrl),
            (nameof(AdminBffOptions.ChatUrl), options.ChatUrl),
            (nameof(AdminBffOptions.GameUrl), options.GameUrl),
            (nameof(AdminBffOptions.NotificationUrl), options.NotificationUrl),
            (nameof(AdminBffOptions.UserBffUrl), options.UserBffUrl),
            (nameof(AdminBffOptions.Authority), options.Authority),
            (nameof(AdminBffOptions.RedirectUri), options.RedirectUri)
        };

        foreach (var (key, _) in addresses.Where(address => !IsHttpAddress(address.Value)))
        {
            yield return $"{Section}:{key} must be an absolute http(s) address.";
        }

        // The addresses a browser follows — the identity provider's and the BFF's own — are public: plain http only for a
        // local one. The components behind the BFF are reached inside the deployment's network, over whatever it uses.
        var publicAddresses = new (string Key, string? Value)[]
        {
            (nameof(AdminBffOptions.Authority), options.Authority),
            (nameof(AdminBffOptions.RedirectUri), options.RedirectUri)
        };

        foreach (var (key, _) in publicAddresses.Where(address =>
                     IsHttpAddress(address.Value) && !PublicAddress.IsAllowed(new Uri(address.Value!, UriKind.Absolute))))
        {
            yield return $"{Section}:{key} must be {PublicAddress.Requirement}.";
        }

        if (string.IsNullOrWhiteSpace(options.ClientId))
        {
            yield return $"{Section}:{nameof(AdminBffOptions.ClientId)} is required.";
        }

        if (string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            yield return $"{Section}:{nameof(AdminBffOptions.ClientSecret)} is required.";
        }

        if (options.SessionSlidingExpiration <= TimeSpan.Zero)
        {
            yield return $"{Section}:{nameof(AdminBffOptions.SessionSlidingExpiration)} must be positive.";
        }

        if (options.RefreshWindow < TimeSpan.Zero)
        {
            yield return $"{Section}:{nameof(AdminBffOptions.RefreshWindow)} must not be negative.";
        }
    }

    private static bool IsHttpAddress(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}
