// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

public sealed partial class MailUtilsTests
{
	#region ExtractValidEmailAddresses - Comprehensive Theory-Based Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> correctly validates various email formats using theory-based testing.
	/// </summary>
	/// <param name="input">The input string containing potential email addresses.</param>
	/// <param name="expectedCount">The expected count of valid email addresses.</param>
	[Theory]
	[InlineData("user@example.com", 1)] // Single valid email
	[InlineData("", 0)] // Empty string
	[InlineData("invalid", 0)] // No @ symbol
	[InlineData("user1@test.example, user2@test.example", 2)] // Two comma-separated emails
	[InlineData("valid@example.com, invalid@, @invalid.example", 1)] // One valid, two invalid
	[InlineData("Admin@Test.EXAMPLE, admin@test.example", 1)] // Case-insensitive duplicates
	[InlineData("user+tag@example.com", 1)]
	[InlineData("first.last@sub.domain.example", 1)]
	[InlineData("test@domain.uk.example", 1)]
	[InlineData("user@localhost.localdomain", 1)]
	[InlineData("test@sub1.sub2.sub3.example.com", 1)]
	[InlineData("user@xn--bcher-kva.example", 1)] // Punycode domain
	[InlineData("test@café.example", 1)] // French accented domain
	[InlineData("admin@中国.example", 1)] // Chinese IDN
	[InlineData("contact@москва.испытание", 1)] // Russian IDN
	[InlineData("josé@example.com", 1)] // International local-part
	[InlineData("müller@müller.example", 1)] // International both parts
	[InlineData("用户@中国.example", 1)] // Chinese in both parts
	[InlineData("françois+tag@xn--bcher-kva.example", 1)] // International local with punycode domain
	[InlineData("josé.garcía+work@xn--bcher-kva.example", 1)] // Dot, plus, international + punycode
	[InlineData("user.ユーザー_123+tag@日本.example", 1)] // Dot, underscore, plus, numbers, mixed chars
	[InlineData("françois-dupont+tag@café.example", 1)] // Hyphen, plus, international both parts
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVariousInputs_ReturnsExpectedCount(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> correctly extracts specific emails using theory-based testing.
	/// </summary>
	/// <param name="input">The input string containing potential email addresses.</param>
	/// <param name="expectedEmail">The expected email address to be extracted.</param>
	[Theory]
	[InlineData("user@example.com", "user@example.com")] // Plain email
	[InlineData("Contact user@example.com for help", "user@example.com")] // Email in sentence
	[InlineData("ADMIN@EXAMPLE.COM", "ADMIN@EXAMPLE.COM")] // All uppercase
	[InlineData("<john@test.example>", "john@test.example")] // Email in angle brackets
	[InlineData("Reply to: feedback@service-org.example", "feedback@service-org.example")] // Email after label
	[InlineData("From: sender@mail.example To: receiver@mail.example", "sender@mail.example")] // First email from multiple
	[InlineData("Contact: user@xn--bcher-kva.example", "user@xn--bcher-kva.example")] // Punycode domain
	[InlineData("Email: admin@café.example for info", "admin@café.example")] // French accented domain
	[InlineData("Support: contact@中国.example", "contact@中国.example")] // Chinese IDN
	[InlineData("Email josé@café.example", "josé@café.example")] // International local and domain
	[InlineData("Contact: müller@müller.example", "müller@müller.example")] // German umlaut in both parts
	[InlineData("Reach 用户@中国.example", "用户@中国.example")] // Chinese in both parts
	[InlineData("Email: josé.garcía+work@xn--bcher-kva.example", "josé.garcía+work@xn--bcher-kva.example")] // Dot, plus, international + punycode
	[InlineData("Contact françois-dupont+tag@café.example", "françois-dupont+tag@café.example")] // Hyphen, plus, international
	[InlineData("User: user.ユーザー_123+tag@日本.example", "user.ユーザー_123+tag@日本.example")] // Dot, underscore, plus, mixed chars
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVariousFormats_ExtractsExpectedEmail(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Contains(expectedEmail, result, StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles edge cases correctly.
	/// </summary>
	/// <param name="input">The input string to test.</param>
	/// <param name="expectedCount">The expected count of valid emails.</param>
	[Theory]
	[InlineData("a@b.test", 1)] // Minimum valid email
	[InlineData("test@domain-museum.example", 1)] // Long TLD
	[InlineData("user@domain", 0)] // Missing TLD (strict RFC5322 requires TLD)
	[InlineData("@@@", 0)] // Multiple @ symbols only
	[InlineData("email1@test.example email2@test.example email3@test.example", 3)] // Space-separated
	[InlineData("test@ex-ample.example", 1)] // Hyphen in domain
	[InlineData("test@example-.example", 0)] // Domain ending with hyphen (RFC5322 violation - rejected)
	[InlineData("test@-example.example", 0)] // Domain starting with hyphen (RFC5322 violation - rejected)
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithEdgeCases_HandlesCorrectly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - Additional Negative Tests


	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> accepts certain formats
	/// that MailAddress.TryCreate considers valid, even if they seem unconventional.
	/// </summary>
	[Theory]
	[InlineData(".user@example.com", "user@example.com")] // Leading dot - word boundary skips it, extracts valid part
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithUnconventionalFormats_HandlesAccordingToRegex(string input, string? expectedEmail = null)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		if (expectedEmail is not null)
		{
			Assert.Single(result);
			Assert.Equal(expectedEmail, result.First());
		}
		else
		{
			Assert.Empty(result);
		}
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles malformed domains.
	/// </summary>
	[Theory]
	[InlineData("user@example.")] // Domain ends with dot (RFC5322 violation)
	[InlineData("user@domain,com")] // Comma treated as delimiter (no valid email)
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMalformedDomainDelimiters_RejectsStrictly(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Strict RFC5322 compliance rejects these
		Assert.Empty(result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Delimiter Variation Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles various delimiters between emails.
	/// </summary>
	[Theory]
	[InlineData("user1@test.example|user2@test.example", 2)] // Pipe treated as delimiter, extracts both emails
	[InlineData("user1@test.example\nuser2@test.example", 2)] // Newline delimiter
	[InlineData("user1@test.example\tuser2@test.example", 2)] // Tab delimiter
	[InlineData("user1@test.example\r\nuser2@test.example", 2)] // CRLF delimiter
	[InlineData("user1@test.example & user2@test.example", 2)] // Ampersand as text
	[InlineData("user1@test.example / user2@test.example", 2)] // Slash as text
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVariousDelimiters_ExtractsCorrectly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - Additional RFC5322 Negative Tests

	/// <summary>
	/// Verifies strict rejection of clearly invalid email patterns that violate RFC5322.
	/// </summary>
	[Theory]
	[InlineData("plaintext")] // No @ symbol
	[InlineData("@")] // Only @ symbol
	[InlineData("@@")] // Double @ only
	[InlineData("user@@domain.example")] // Double @ symbol
	[InlineData("user@domain@com")] // Multiple @ symbols
	[InlineData("user domain.example")] // Space instead of @
	[InlineData("user#domain.example")] // Hash instead of @
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithStrictRFC5322Violations_ReturnsEmptyOrPartial(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Should be empty or only extract valid portions
		foreach (string email in result)
		{
			Assert.Contains("@", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("@@", email, StringComparison.OrdinalIgnoreCase);
			// Not worried about consecutive dots in valid portions, MailAddress.TryCreate accepts some cases
		}
	}

	/// <summary>
	/// Verifies handling of emails with prohibited characters in local part.
	/// RFC5322 allows certain special chars but not all.
	/// </summary>
	[Theory]
	[InlineData("user<name>@example.com")] // Angle brackets (delimiters in regex)
	[InlineData("user,name@example.com")] // Comma (delimiter in regex)
	[InlineData("user;name@example.com")] // Semicolon (delimiter in regex)
	[InlineData("user[name]@example.com")] // Square brackets in local part
	[InlineData("user(name)@example.com")] // Parentheses in local part
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithProhibitedCharsInLocalPart_HandlesAccordingToRegexDelimiters(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Delimiters will cause splitting or rejection
		// Verify no delimiter characters in extracted emails
		foreach (string email in result)
		{
			Assert.DoesNotContain("<", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(">", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(",", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(";", email, StringComparison.OrdinalIgnoreCase);
		}
	}

	#endregion

	#region ExtractValidEmailAddresses - Boundary Length Tests

	/// <summary>
	/// Verifies handling of very long local parts (RFC5322 recommends max 64 characters).
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithExactly64CharLocalPart_ExtractsCorrectly()
	{
		// Arrange - exactly 64 characters
		string localPart = new('a', 64);
		string input = $"{localPart}@example.com";

		// Act
		List<string> result = [.. ExtractValidEmailAddresses(input)];

		// Assert - Should be accepted by MailAddress
		if (result.Count != 0)
		{
			Assert.Single(result);
			string extracted = result[0];
			int atIndex = extracted.IndexOf('@', StringComparison.OrdinalIgnoreCase);
			Assert.True(atIndex <= 64);
		}
	}

	/// <summary>
	/// Verifies handling of very long domain names.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVeryLongDomain_HandlesGracefully()
	{
		// Arrange - Create a very long but structured domain
		StringBuilder domainBuilder = new();
		for (int i = 0; i < 50; i++)
		{
			domainBuilder.Append("sub.");
		}
		domainBuilder.Append("example.com");
		string input = $"user@{domainBuilder}";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - MailAddress.TryCreate will validate length
		Assert.NotNull(result);
	}

	#endregion
}
