// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for sending email notifications within the OpsRotaPlus domain.
/// </summary>
/// <remarks>
/// <para>
/// Abstracts email notification mechanism for pluggable infrastructure implementations (SMTP, cloud APIs).
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Asynchronous methods with cancellation support</item>
///   <item>Secure transmission (TLS/SSL) and authentication</item>
///   <item>Audit logging and delivery status tracking</item>
/// </list>
/// </para>
/// </remarks>
public interface IOpsRotaPlusEmailNotificationService
{
	/// <summary>
	/// Sends an email asynchronously to the specified recipient.
	/// </summary>
	/// <param name="toEmail">The recipient's email address. Must be a valid RFC 5322-compliant address.</param>
	/// <param name="subject">The subject of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="body">The body content of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation. 
	/// The task result is <see langword="true"/> if the email was sent successfully; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// Implements asynchronous email delivery with retry logic, error handling, and audit logging.
	/// </remarks>
	Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default);
}
