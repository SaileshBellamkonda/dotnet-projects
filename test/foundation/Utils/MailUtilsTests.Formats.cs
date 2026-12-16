// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

public sealed partial class MailUtilsTests
{
	#region ExtractValidEmailAddresses - Performance Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles large input with many emails efficiently.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithLargeInputAndManyEmails_ExtractsAllValidEmails()
	{
		// Arrange
		StringBuilder sb = new();
		const int emailCount = 100;
		for (int i = 0; i < emailCount; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $"user{i}@example.com");
			if (i < emailCount - 1)
			{
				sb.Append(", ");
			}
		}
		string input = sb.ToString();

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(emailCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles large input with international domain emails efficiently.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithLargeInputAndInternationalEmails_ExtractsAllValidEmails()
	{
		// Arrange
		StringBuilder sb = new();
		string[] domains = ["example.com", "café.example", "中国.example", "москва.испытание", "xn--bcher-kva.example"];
		const int emailCount = 50;
		for (int i = 0; i < emailCount; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $"user{i}@{domains[i % domains.Length]}");
			if (i < emailCount - 1)
			{
				sb.Append(", ");
			}
		}
		string input = sb.ToString();

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(emailCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles input with large amounts of text between emails.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithLargeTextBetweenEmails_ExtractsCorrectly()
	{
		// Arrange
		string largeText = new('X', 10000); // 10,000 characters of filler text
		string input = $"first@example.com {largeText} second@example.com {largeText} third@example.com";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(3, result.Count());
		Assert.Contains("first@example.com", result);
		Assert.Contains("second@example.com", result);
		Assert.Contains("third@example.com", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Case Preservation Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> preserves original casing but deduplicates case-insensitively.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMixedCase_PreservesFirstOccurrenceCasing()
	{
		// Arrange
		const string input = "Admin@Example.COM, SUPPORT@example.com, admin@example.com";

		// Act
		string[] result = [.. ExtractValidEmailAddresses(input)];

		// Assert
		Assert.Equal(2, result.Length);
		Assert.Equal("Admin@Example.COM", result[0]);
		Assert.Equal("SUPPORT@example.com", result[1]);
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles all uppercase emails.
	/// </summary>
	[Theory]
	[InlineData("ADMIN@EXAMPLE.COM", "ADMIN@EXAMPLE.COM")] // All uppercase basic
	[InlineData("USER.NAME@DOMAIN-ORG.EXAMPLE", "USER.NAME@DOMAIN-ORG.EXAMPLE")] // All uppercase with dot
	[InlineData("TEST+TAG@COMPANY.UK.EXAMPLE", "TEST+TAG@COMPANY.UK.EXAMPLE")] // All uppercase with plus sign
	[InlineData("USER@CAFÉ.EXAMPLE", "USER@CAFÉ.EXAMPLE")] // Uppercase with accented domain
	[InlineData("ADMIN@中国.EXAMPLE", "ADMIN@中国.EXAMPLE")] // Uppercase local with Chinese domain
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithAllUppercase_PreservesCasing(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Single(result);
		Assert.Equal(expectedEmail, result.First());
	}

	#endregion

	#region ExtractValidEmailAddresses - Numeric Domain Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles numeric domains correctly.
	/// </summary>
	[Theory]
	[InlineData("user@123.example", 1)] // Numeric domain name
	[InlineData("test@192.example.com", 1)] // Domain starting with numbers
	[InlineData("contact@12345.67890.example", 1)] // Multiple numeric parts
	[InlineData("admin@123.café.example", 1)] // Numeric subdomain with international TLD
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithNumericDomains_ExtractsCorrectly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - HTML/XML Context Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> extracts emails from HTML/XML content.
	/// </summary>
	[Theory]
	[InlineData("<email>user@example.com</email>", 1)] // Email in XML tag
	[InlineData("<div>Contact: admin@test-org.example</div>", 1)] // Email in HTML div
	[InlineData("<p>Email us at <strong>support@company.example</strong></p>", 1)] // Email in nested HTML tags
	[InlineData("Email: <span>info@example.com</span> or <span>sales@example.com</span>", 2)] // Two emails in span tags
	[InlineData("<email>user@café.example</email>", 1)] // International domain in XML tag
	[InlineData("<div>联系: admin@中国.example</div>", 1)] // Chinese text with Chinese domain
	[InlineData("<p>Email: <strong>test@xn--bcher-kva.example</strong></p>", 1)] // Punycode in HTML
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromHtmlXmlContent_ExtractsCorrectCount(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - Real-World Email Formats

	/// <summary>
	/// Verifies extraction from common real-world email display formats.
	/// </summary>
	[Theory]
	[InlineData("John Doe <john.doe@example.com>", "john.doe@example.com")] // Display name with email in angle brackets
	[InlineData("jane.smith@company-org.example (Jane Smith)", "jane.smith@company-org.example")] // Email with name in parentheses
	[InlineData("noreply@example.com", "noreply@example.com")] // Noreply email address
	[InlineData("support+ticket-123@example.com", "support+ticket-123@example.com")] // Plus sign addressing with numeric tag
	[InlineData("José García <jose@café.example>", "jose@café.example")] // International name with accented domain
	[InlineData("李明 <li.ming@中国.example>", "li.ming@中国.example")] // Chinese name with Chinese domain
	[InlineData("noreply@xn--bcher-kva.example", "noreply@xn--bcher-kva.example")] // Punycode domain
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromRealWorldFormats_ExtractsCorrectly(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Contains(expectedEmail, result);
	}

	/// <summary>
	/// Verifies extraction from email headers and metadata.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromEmailHeaders_ExtractsAllUniqueAddresses()
	{
		// Arrange
		const string input = """
From: alice@example.com
To: bob@example.com, charlie@example.com
CC: diana@example.com
BCC: eve@example.com
Reply-To: alice.reply@example.com
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(6, result.Count());
		Assert.Contains("alice@example.com", result);
		Assert.Contains("bob@example.com", result);
		Assert.Contains("charlie@example.com", result);
		Assert.Contains("diana@example.com", result);
		Assert.Contains("eve@example.com", result);
		Assert.Contains("alice.reply@example.com", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Security Edge Cases

	/// <summary>
	/// Verifies safe handling of potentially malicious input patterns.
	/// </summary>
	[Theory]
	[InlineData("user@example.com<script>alert('xss')</script>", 1)] // XSS attempt after email
	[InlineData("user@example.com'; DROP TABLE users; --", 1)] // SQL injection attempt
	[InlineData("user@example.com%0anull@test.example", 2)] // URL encoded newline - regex treats % as valid char
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithPotentiallyMaliciousInput_ExtractsValidEmailsOnly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = [.. ExtractValidEmailAddresses(input)];

		// Assert
		Assert.Equal(expectedCount, result.Count());
		// Verify extracted emails don't contain obvious malicious patterns
		foreach (string email in result)
		{
			Assert.DoesNotContain("<script>", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("DROP", email, StringComparison.OrdinalIgnoreCase);
		}
	}

	/// <summary>
	/// Verifies handling of IP address-based domains.
	/// Note: The regex pattern requires a proper TLD, so IP addresses as domains are not matched.
	/// </summary>
	[Theory]
	[InlineData("admin@127.0.0.1", 0)] // IPv4 localhost - not matched by regex (no TLD)
	[InlineData("root@192.168.1.1", 0)] // IPv4 private network - not matched by regex (no TLD)
	[InlineData("test@10.0.0.1", 0)] // IPv4 private network - not matched by regex (no TLD)
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithIPAddressDomains_HandlesAccordingToMailAddress(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Regex requires TLD, so IP addresses are not matched
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion
}
