// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for SMTP integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Mirrors <c>GoldBull.Workflow.Steps.Mail.SmtpSettings</c>' shape - host, port, SSL, and credential - since
/// both wrap the same <see cref="SmtpClient"/> BCL type, but is a distinct type: this options class belongs to the
/// OpsRotaPlus notification-channel family, not the Workflow Steps family, and the two are never meant to share a
/// binding path.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All required properties are validated using data annotations.</item>
///   <item>Credentials should be stored securely using environment variables or secret management.</item>
///   <item>Prefer port 587 with STARTTLS, or port 465 for SMTPS.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso cref="SmtpClient"/>
/// <seealso href="https://datatracker.ietf.org/doc/html/rfc5321">RFC 5321: Simple Mail Transfer Protocol</seealso>
public sealed class OpsRotaPlusSmtpOptions
{
	/// <summary>
	/// Gets or sets the SMTP server hostname or IP address.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the SMTP server hostname (e.g., <c>smtp.example.com</c>), or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? Host { get; set; }

	/// <summary>
	/// Gets or sets the SMTP server port number.
	/// </summary>
	/// <value>
	/// An <see langword="int"/> representing the TCP port number. Default is 587 (submission with STARTTLS).
	/// </value>
	public int Port { get; set; } = 587;

	/// <summary>
	/// Gets or sets a value indicating whether to use SSL/TLS encryption for the SMTP connection.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to enable SSL/TLS encryption; otherwise, <see langword="false"/>. Default is <see langword="true"/>.
	/// </value>
	public bool UseSsl { get; set; } = true;

	/// <summary>
	/// Gets or sets the network credentials for SMTP server authentication.
	/// </summary>
	/// <value>
	/// A <see cref="NetworkCredential"/> instance containing username and password, or <see langword="null"/> for anonymous/default credentials.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	public NetworkCredential? Credential { get; set; }

	/// <summary>
	/// Gets or sets the address used as the sender for outbound email.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing an RFC 5322-compliant email address, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid email address during validation.</exception>
	[Required]
	[EmailAddress]
	public string? FromAddress { get; set; }
}
