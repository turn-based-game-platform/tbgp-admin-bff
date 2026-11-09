using Microsoft.Extensions.Options;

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
