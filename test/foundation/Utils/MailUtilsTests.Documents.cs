// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

public sealed partial class MailUtilsTests
{
	#region ExtractValidEmailAddresses - Real-World Document Scenarios

	/// <summary>
	/// Verifies extraction from customer support ticket content.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromSupportTicket_ExtractsAllEmails()
	{
		// Arrange
		const string input = """
Ticket #12345: Payment Issue
Customer: john.customer@webmail.example
Assigned to: support.agent@company.example
CC: finance@company.example, billing-team@company.example

Customer wrote:
Hi, I need help with my account. Please contact me at john.customer@webmail.example
or my alternate email johndoe123@freemail.example.

Best regards,
John Customer
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("john.customer@webmail.example", result);
		Assert.Contains("support.agent@company.example", result);
		Assert.Contains("finance@company.example", result);
		Assert.Contains("billing-team@company.example", result);
		Assert.Contains("johndoe123@freemail.example", result);
	}

	/// <summary>
	/// Verifies extraction from business email signatures.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromEmailSignature_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
Best Regards,

Jane Smith
Senior Software Engineer
TechCorp Inc.

Email: jane.smith@techcorp.example
Alternative: j.smith@techcorp-mail.example
Team Lead: team-lead@techcorp.example
Phone: +1 (555) 123-4567
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(3, result.Count());
		Assert.Contains("jane.smith@techcorp.example", result);
		Assert.Contains("j.smith@techcorp-mail.example", result);
		Assert.Contains("team-lead@techcorp.example", result);
	}

	/// <summary>
	/// Verifies extraction from log files and system messages.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromSystemLogs_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
[2025-12-17 10:30:15] INFO: Email sent to user@example.com
[2025-12-17 10:30:16] INFO: Notification delivered to admin@system.local
[2025-12-17 10:30:17] ERROR: Failed to send to invalid@
[2025-12-17 10:30:18] INFO: CC sent to manager@company.example, supervisor@company.example
[2025-12-17 10:30:19] DEBUG: Processing queue for alerts@monitoring.system-io.example
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("user@example.com", result);
		Assert.Contains("admin@system.local", result);
		Assert.Contains("manager@company.example", result);
		Assert.Contains("supervisor@company.example", result);
		Assert.Contains("alerts@monitoring.system-io.example", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - XML Content with Emails

	/// <summary>
	/// Verifies extraction of emails from XML configuration files.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromXmlConfig_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<?xml version="1.0" encoding="UTF-8"?>
<configuration>
	<emailSettings>
		<smtp>
			<from>noreply@system.example</from>
			<adminEmail>admin@system.example</adminEmail>
			<supportEmail>support@system.example</supportEmail>
		</smtp>
		<notifications>
			<recipients>
			<recipient type="primary">alerts@company.example</recipient>
			<recipient type="backup">backup-alerts@company.example</recipient>
			</recipients>
		</notifications>
	</emailSettings>
</configuration>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("noreply@system.example", result);
		Assert.Contains("admin@system.example", result);
		Assert.Contains("support@system.example", result);
		Assert.Contains("alerts@company.example", result);
		Assert.Contains("backup-alerts@company.example", result);
	}

	/// <summary>
	/// Verifies extraction from XML SOAP messages.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromSoapMessage_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<?xml version="1.0"?>
<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
	<soap:Body>
		<UserRequest>
			<Email>user.request@company.example</Email>
			<AlternateEmail>user.alt@company.example</AlternateEmail>
			<NotificationEmails>
			<Email>notify1@company.example</Email>
			<Email>notify2@company.example</Email>
			</NotificationEmails>
		</UserRequest>
	</soap:Body>
</soap:Envelope>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(4, result.Count());
		Assert.Contains("user.request@company.example", result);
		Assert.Contains("user.alt@company.example", result);
		Assert.Contains("notify1@company.example", result);
		Assert.Contains("notify2@company.example", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - HTML Content with Emails

	/// <summary>
	/// Verifies extraction from HTML email templates.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromHtmlEmailTemplate_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<!DOCTYPE html>
<html>
<head><title>Welcome Email</title></head>
<body>
	<h1>Welcome to Our Service!</h1>
	<p>Thank you for signing up with <a href="mailto:welcome@service.example">welcome@service.example</a></p>
	<p>If you have questions, contact us at:</p>
	<ul>
		<li>Support: <a href="mailto:support@service.example">support@service.example</a></li>
		<li>Sales: <a href="mailto:sales@service.example">sales@service.example</a></li>
		<li>Billing: <strong>billing@service.example</strong></li>
	</ul>
	<footer>
		<p>This email was sent to <span>user@example.com</span></p>
	</footer>
</body>
</html>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("welcome@service.example", result);
		Assert.Contains("support@service.example", result);
		Assert.Contains("sales@service.example", result);
		Assert.Contains("billing@service.example", result);
		Assert.Contains("user@example.com", result);
	}

	/// <summary>
	/// Verifies extraction from multilingual HTML email templates with international domains.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromInternationalHtmlTemplate_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<!DOCTYPE html>
<html lang="fr">
<head><title>Bienvenue</title></head>
<body>
	<h1>Bienvenue!</h1>
	<p>Contactez-nous: <a href="mailto:welcome@café.example">welcome@café.example</a></p>
	<ul>
		<li>Support: <a href="mailto:support@中国.example">support@中国.example</a></li>
		<li>Sales: <a href="mailto:sales@москва.испытание">sales@москва.испытание</a></li>
		<li>Info: <strong>info@xn--bcher-kva.example</strong></li>
	</ul>
	<footer>
		<p>Email envoyé à <span>user@日本.example</span></p>
	</footer>
</body>
</html>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("welcome@café.example", result);
		Assert.Contains("support@中国.example", result);
		Assert.Contains("sales@москва.испытание", result);
		Assert.Contains("info@xn--bcher-kva.example", result);
		Assert.Contains("user@日本.example", result);
	}

	/// <summary>
	/// Verifies extraction from HTML tables with email data.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromHtmlTable_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<table>
	<tr>
		<th>Name</th>
		<th>Email</th>
		<th>Department</th>
	</tr>
	<tr>
		<td>John Doe</td>
		<td>john.doe@company.example</td>
		<td>Engineering</td>
	</tr>
	<tr>
		<td>Jane Smith</td>
		<td>jane.smith@company.example</td>
		<td>Marketing</td>
	</tr>
	<tr>
		<td>Bob Wilson</td>
		<td>bob.wilson@company.example</td>
		<td>Sales</td>
	</tr>
</table>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(3, result.Count());
		Assert.Contains("john.doe@company.example", result);
		Assert.Contains("jane.smith@company.example", result);
		Assert.Contains("bob.wilson@company.example", result);
	}

	/// <summary>
	/// Verifies extraction from complex nested HTML with multiple email references.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromComplexHtml_ExtractsAllEmails()
	{
		// Arrange
		const string input = """
<div class="contact-section">
	<div class="primary">
		<p>Primary Contact: <a href="mailto:primary@example.com">primary@example.com</a></p>
	</div>
	<div class="secondary">
		<p>Secondary: <em>secondary@example.com</em></p>
	</div>
	<div class="team">
		<ul>
			<li>Sales: <b>sales@example.com</b></li>
			<li>Support: <i>support@example.com</i></li>
			<li>Info: <span class="email">info@example.com</span></li>
		</ul>
	</div>
</div>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("primary@example.com", result);
		Assert.Contains("secondary@example.com", result);
		Assert.Contains("sales@example.com", result);
		Assert.Contains("support@example.com", result);
		Assert.Contains("info@example.com", result);
	}

	#endregion

	#region Trimming Tests

	/// <summary>
	/// Verifies that an address that differs only by a surrounding character that is stripped is returned once.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithABracedRepeat_ReturnsTheAddressOnce()
	{
		// The second match starts at the brace, because the first one ends right before it.
		IEnumerable<string> result = ExtractValidEmailAddresses("a@example.com{A@example.com");

		Assert.Equal(["a@example.com"], result);
	}

	#endregion
}
