// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Represents configuration settings for SMTP email server connections and authentication.
/// </summary>
/// <remarks>
/// <para>
/// This class encapsulates all configuration required to connect to an SMTP server for sending email messages,
/// including server endpoint, security settings, and authentication credentials.
/// </para>
/// <para>
/// Security considerations:
/// <list type="bullet">
///   <item>Store credentials securely using application secrets, environment variables, or secure configuration providers</item>
///   <item>Never commit credentials to source control</item>
///   <item>Use TLS (<see cref="UseSSL"/>) when transmitting sensitive data; a <see cref="Credential"/> is refused while <see cref="UseSSL"/> is <see langword="false"/></item>
///   <item>Prefer port 587 with STARTTLS for secure submission</item>
/// </list>
/// </para>
/// <para>
/// Common SMTP port configurations:
/// <list type="bullet">
///   <item>Port 25: Traditional SMTP (often blocked by ISPs, use for server-to-server only)</item>
///   <item>Port 587: Mail submission with STARTTLS (recommended for client-to-server)</item>
///   <item>Port 465: TLS from the first byte (SMTPS), which the email senders do not support</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso cref="SmtpClient"/>
/// <seealso href="https://datatracker.ietf.org/doc/html/rfc5321">RFC 5321: Simple Mail Transfer Protocol</seealso>
/// <seealso href="https://datatracker.ietf.org/doc/html/rfc3207">RFC 3207: SMTP Service Extension for Secure SMTP over Transport Layer Security</seealso>
public sealed class SmtpSettings
{
	/// <summary>
	/// Gets or sets the SMTP server hostname or IP address.
	/// </summary>
	/// <value>
	/// A <see langword="string"/> containing the SMTP server hostname (e.g., "smtp.example.com") or IP address.
	/// </value>
	/// <remarks>
	/// This property is required and must be configured for SMTP email delivery to function.
	/// </remarks>
	[Required]
	public string Host { get; set; } = default!;

	/// <summary>
	/// Gets or sets the SMTP server port number.
	/// </summary>
	/// <value>
	/// An <see langword="int"/> representing the TCP port number. Default is 25.
	/// Common values: 25 (SMTP), 587 (submission with STARTTLS).
	/// </value>
	/// <remarks>
	/// <para>
	/// Port 587 with <see cref="UseSSL"/> is recommended for secure client-to-server email submission.
	/// Port 465, which expects TLS from the first byte (SMTPS), is not supported.
	/// </para>
	/// </remarks>
	public int Port { get; set; } = 25;

	/// <summary>
	/// Gets or sets a value indicating whether the SMTP connection has to be encrypted with <c>STARTTLS</c>.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to require <c>STARTTLS</c>; otherwise, <see langword="false"/>. Default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// When enabled, a server that offers no <c>STARTTLS</c> gets no message. TLS from the first byte (port 465) is not supported.
	/// Encryption protects credentials and email content during transmission.
	/// </para>
	/// <para>
	/// A <see cref="Credential"/> requires this property to be <see langword="true"/>: settings with a credential that has a user name or a password and no TLS are refused when the email service is resolved (an options validation failure)
	/// or created (<see cref="InvalidOperationException"/>), before any connection is made, so a credential is never sent in clear text. A relay without a credential, for example on port 25 inside a trusted network, needs no TLS.
	/// </para>
	/// </remarks>
	public bool UseSSL { get; set; }

	/// <summary>
	/// Gets or sets the network credentials for SMTP server authentication.
	/// </summary>
	/// <value>
	/// A <see cref="NetworkCredential"/> instance containing username and password, or <see langword="null"/> for anonymous/default credentials.
	/// </value>
	/// <remarks>
	/// <para>
	/// When <see langword="null"/>, the system will attempt to use default credentials on Windows platforms.
	/// For authenticated SMTP servers, provide username and password via this property, together with <see cref="UseSSL"/> set to <see langword="true"/>:
	/// a credential with a user name or a password and <see cref="UseSSL"/> <see langword="false"/> is refused, because it would be sent in clear text.
	/// </para>
	/// <para>
	/// Store credentials securely using application secrets, environment variables, or Azure Key Vault.
	/// </para>
	/// </remarks>
	public NetworkCredential? Credential { get; set; }

	/// <summary>
	/// Gets or sets how long a send may run before it is canceled, or <see langword="null"/> to rely solely on the caller's own <see cref="CancellationToken"/>.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/> bounding a single send, or <see langword="null"/>.</value>
	/// <remarks>
	/// Enforced by combining a timer with the calling <see cref="CancellationToken"/>, not by <see cref="SmtpClient.Timeout"/>:
	/// that property is documented as having no effect on <see cref="SmtpClient.SendMailAsync(MailMessage, CancellationToken)"/>,
	/// only on the synchronous <c>Send</c> overloads this step never calls.
	/// </remarks>
	public TimeSpan? SendTimeout { get; set; }

	/// <summary>Gets the folders an attachment may be read from.</summary>
	/// <value>Absolute paths, checked when the settings are resolved. With none, an attachment cannot name a file.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>Gets or sets the largest size of the attachments of one message together.</summary>
	/// <value>Bytes of the content before it is encoded, 10 MiB by default. A larger message fails the step before any connection.</value>
	public long MaxAttachmentBytes { get; set; } = 10_485_760;
}
