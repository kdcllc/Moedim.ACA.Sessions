using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Moedim.ACA.Sessions;

/// <summary>
/// Validation and generation of session identifiers.
/// </summary>
public static partial class SessionIdentifier
{
    /// <summary>
    /// Determines whether the value is a valid session identifier: 4 to 128 letters, digits, '_' or '-'.
    /// </summary>
    /// <param name="id">The identifier to check.</param>
    /// <returns><see langword="true"/> when the identifier is valid.</returns>
    public static bool IsValid(string? id) => id is not null && Pattern().IsMatch(id);

    /// <summary>
    /// Throws when the value is not a valid session identifier.
    /// </summary>
    /// <param name="id">The identifier to check.</param>
    /// <param name="paramName">The parameter name reported in the exception.</param>
    /// <exception cref="ArgumentException">The identifier is not valid.</exception>
    public static void Validate(string? id, string paramName)
    {
        if (!IsValid(id))
        {
            throw new ArgumentException("A session identifier must be 4 to 128 characters of letters, digits, '_' or '-'.", paramName);
        }
    }

    /// <summary>
    /// Creates a new cryptographically random session identifier of 32 lowercase hex characters.
    /// </summary>
    /// <returns>The new identifier.</returns>
    public static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{4,128}\z")]
    private static partial Regex Pattern();
}
