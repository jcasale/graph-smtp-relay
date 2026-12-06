namespace GraphSmtpRelay.Configuration.Tests;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Represents a helper that validates an object the same way the options pipeline validates each object it visits.
/// </summary>
internal static class TestValidator
{
    /// <summary>
    /// Validates the data annotations of all properties and, when they pass, the <see cref="IValidatableObject"/> implementation of an object.
    /// </summary>
    /// <param name="instance">The object to validate.</param>
    /// <returns>The validation results, which are empty when the object is valid.</returns>
    public static List<ValidationResult> Validate(object instance)
    {
        List<ValidationResult> results = [];
        _ = Validator.TryValidateObject(instance, new(instance), results, validateAllProperties: true);

        return results;
    }
}