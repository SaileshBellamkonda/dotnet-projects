// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

/// <summary>
/// Provides utility methods for extracting and validating email addresses from text input.
/// </summary>
/// <remarks>
/// <para>
/// This static utility class offers functionality to parse email addresses from strings and validate them
/// against standard email format rules using <see cref="MailAddress"/> validation.
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Extracting email addresses from unstructured text (e.g., user input, logs)</item>
///   <item>Validating multiple email addresses in a single operation</item>
///   <item>Removing duplicate email addresses (case-insensitive comparison)</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var emails = MailUtils.ExtractValidEmailAddresses("Contact us at support@example.com or sales@example.com");
/// // Returns: ["support@example.com", "sales@example.com"]
/// </code>
/// </example>
/// <seealso cref="MailAddress"/>
public static partial class MailUtils
{
	/// <summary>The longest the pattern may run on one match attempt over caller text.</summary>
	private const int EMAIL_MATCH_TIMEOUT_MILLISECONDS = 1000;

	/// <summary>
	/// Gets the source-generated regular expression that extracts potential email addresses from text.
	/// </summary>
	/// <returns>
	/// A <see cref="Regex"/> object configured with case-insensitive matching for RFC5322-compliant email patterns and a match timeout of one second.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The regex follows RFC5322 and RFC6531 specifications for email address format, capturing both the local part
	/// (before @) and domain part (after @) with proper character restrictions and length limits. Strict validation is still
	/// delegated to <see cref="MailAddress.TryCreate(string, out MailAddress)"/> for complete RFC 5322
	/// compliance including quoted strings and domain literals.
	/// </para>
	/// <para>
	/// This method uses source-generated regex via <see cref="GeneratedRegexAttribute"/> for improved
	/// performance compared to runtime-compiled patterns.
	/// </para>
	/// <para>
	/// Pattern breakdown:
	/// <list type="bullet">
	///   <item>Local part (max 64 chars): Supports ASCII alphanumeric, RFC5322-allowed special characters (! # $ % &amp; ' * + - / = ? ^ _ ` { | } ~ and dot), and Unicode letters/numbers (per RFC6531 SMTPUTF8) for international email addresses like josé@example.com or 用户@example.com</item>
	///   <item>Domain part (max 255 chars): Supports both ASCII (a-z, A-Z, 0-9) and Unicode characters for Internationalized Domain Names (IDN per RFC5890-5894). Allows hyphens (-) within labels and dots (.) as label separators. Each label must start/end with alphanumeric. TLD must be at least 2 characters.</item>
	///   <item>Uses word boundaries to prevent partial matches within larger strings</item>
	/// </list>
	/// </para>
	/// <para>
	/// Note: The domain part follows DNS naming conventions (RFC1035) with support for Internationalized Domain Names (IDN).
	/// Unicode characters (\p{L} = letters, \p{N} = numbers) are supported for international domains like münchen.de or 中国.cn.
	/// The pattern also supports Punycode-encoded IDN domains (xn-- prefix).
	/// </para>
	/// </remarks>
	[GeneratedRegex(@"\b[\p{L}\p{N}.!#$%&'*+/=?^_`{|}~-]{1,64}@[\p{L}\p{N}](?:[\p{L}\p{N}-]{0,61}[\p{L}\p{N}])?(?:\.[\p{L}\p{N}](?:[\p{L}\p{N}-]{0,61}[\p{L}\p{N}])?){0,126}\.[\p{L}]{2,}\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: EMAIL_MATCH_TIMEOUT_MILLISECONDS)]
	public static partial Regex GetEmailAddressRegularExpression();

	/// <summary>
	/// Extracts and validates email addresses from the specified input string.
	/// </summary>
	/// <param name="input">The input string containing potential email addresses. May be <see langword="null"/> or whitespace.</param>
	/// <returns>
	/// An <see cref="IEnumerable{T}"/> of <see cref="string"/> containing distinct, valid email addresses.
	/// Returns an empty collection if <paramref name="input"/> is <see langword="null"/>, whitespace, or contains no valid email addresses.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method performs a two-stage extraction and validation process:
	/// <list type="number">
	///   <item>Uses a simple regex pattern to identify potential email address candidates in the text</item>
	///   <item>Validates each candidate using <see cref="MailAddress.TryCreate(string, out MailAddress)"/> to ensure RFC 5322 compliance</item>
	/// </list>
	/// </para>
	/// <para>
	/// The regex pattern is intentionally permissive (matching <c>\S+@\S+</c>) to capture potential email addresses,
	/// while <see cref="MailAddress.TryCreate(string, out MailAddress)"/> handles strict validation according to
	/// RFC 5322 specifications. This approach simplifies the regex while maintaining robust validation.
	/// </para>
	/// <para>
	/// Surrounding quotes and brackets are stripped first; duplicate email addresses are then removed using case-insensitive comparison via
	/// <see cref="StringComparer.OrdinalIgnoreCase"/>, keeping the order of first occurrence.
	/// The method returns only successfully validated email addresses that conform to standard email format rules.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Example 1: Extract from comma-separated list
	/// var input1 = "admin@example.com, support@test.org";
	/// var result1 = MailUtils.ExtractValidEmailAddresses(input1);
	/// // Returns: ["admin@example.com", "support@test.org"]
	///
	/// // Example 2: Extract from sentence
	/// var input2 = "Contact support@company.com or sales@company.com for help";
	/// var result2 = MailUtils.ExtractValidEmailAddresses(input2);
	/// // Returns: ["support@company.com", "sales@company.com"]
	///
	/// // Example 3: Handle duplicates (case-insensitive)
	/// var input3 = "Admin@Test.com, admin@test.com";
	/// var result3 = MailUtils.ExtractValidEmailAddresses(input3);
	/// // Returns: ["Admin@Test.com"] (first occurrence retained)
	///
	/// // Example 4: Handle null/whitespace input
	/// var result4 = MailUtils.ExtractValidEmailAddresses(null);
	/// // Returns: empty collection
	/// </code>
	/// </example>
	/// <exception cref="RegexMatchTimeoutException">Thrown when matching <paramref name="input"/> takes longer than the timeout of the pattern.</exception>
	public static IEnumerable<string> ExtractValidEmailAddresses(string input)
	{
		// Return an empty list if the input is null or whitespace
		if (string.IsNullOrWhiteSpace(input))
		{
			return [];
		}

		// Use regex to find potential email addresses
		Regex emailPattern = GetEmailAddressRegularExpression();
		// MatchCollection contains all matches found in the input string
		MatchCollection matches = emailPattern.Matches(input);
		// Strip the characters that commonly surround an address ("a@b.com", <a@b.com>, {a@b.com) before the duplicates are removed
		IEnumerable<string> candidates = matches
			.Select(m => m.Value.Trim().Trim('"', '<', '>', '(', ')', '[', ']', '{', '}').Trim())
			.Distinct(StringComparer.OrdinalIgnoreCase);

		List<string> validEmailAddresses = [];
		// Validate each email address using MailAddress.TryCreate
		foreach (string candidate in candidates)
		{
			if (MailAddress.TryCreate(candidate, out _))
			{
				validEmailAddresses.Add(candidate);
			}
		}

		return validEmailAddresses;
	}
}
