using Microsoft.Extensions.Options;

namespace TurnBasedGame.AdminBffService.Api;

/// <summary>
/// Checks the addresses of the components behind the proxy and in the systems overview: a missing or invalid one stops
/// the start, and the error names its key. They are reached inside the deployment's network, over whatever it uses.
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
            (nameof(AdminBffOptions.UserBffUrl), options.UserBffUrl)
        };

        foreach (var (key, _) in addresses.Where(address => !IsHttpAddress(address.Value)))
        {
            yield return $"{Section}:{key} must be an absolute http(s) address.";
        }
    }

    private static bool IsHttpAddress(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}
