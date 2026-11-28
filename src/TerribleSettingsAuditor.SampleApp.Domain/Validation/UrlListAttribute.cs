using System.Collections;
using System.ComponentModel.DataAnnotations;

namespace TerribleSettingsAuditor.SampleApp.Domain.Validation;

/// <summary>
///  Validates that every item in a collection of strings is an absolute http/https URL.
///  The built-in <see cref="UrlAttribute"/> only works on a single string property,
///  so it can't be applied to <c>List&lt;string&gt;</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class UrlListAttribute : ValidationAttribute
{
    public UrlListAttribute() : base("{0} contains invalid URL(s): {1}") { }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        // null is handled by [Required]
        if (value is null)
            return ValidationResult.Success;

        if (value is not IEnumerable items || value is string)
            return new ValidationResult($"{validationContext.DisplayName} must be a collection of strings.");

        var invalid = items
            .Cast<object?>()
            .Select(i => i as string)
            .Where(s => !IsValidUrl(s))
            .Select(s => string.IsNullOrWhiteSpace(s) ? "(empty)" : s!)
            .ToList();

        if (invalid.Count == 0)
            return ValidationResult.Success;

        return new ValidationResult(
            string.Format(ErrorMessageString, validationContext.DisplayName, string.Join(", ", invalid)),
            validationContext.MemberName is null ? null : new[] { validationContext.MemberName });
    }

    private static bool IsValidUrl(string? s) =>
        !string.IsNullOrWhiteSpace(s)
        && Uri.TryCreate(s, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
