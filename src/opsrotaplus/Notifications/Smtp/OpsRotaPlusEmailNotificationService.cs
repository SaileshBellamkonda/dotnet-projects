// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusEmailNotificationService"/> using <see cref="SmtpClient"/>.
/// </summary>
/// <param name="smtpOptions">Validated SMTP configuration options, including host, port, and sender address.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// A new <see cref="SmtpClient"/> is created per send (mirroring <c>GoldBull.Workflow.Steps.Mail.Internal.SmtpEmailSteps</c>'s
/// own precedent) rather than injected, since <see cref="SmtpClient"/> is not safe to share across concurrent sends.
/// </para>
/// <para>
/// Unlike the SMS/phone-call vendor channels, SMTP has no separate delivery-status concept to poll: <see cref="SmtpClient.SendMailAsync(MailMessage)"/>
/// either completes (delivery accepted by the SMTP server) or throws. Accordingly this service returns <see langword="true"/>
/// on success and lets send failures propagate as exceptions, rather than swallowing them into a <see langword="false"/> return.
/// </para>
/// </remarks>
/// <seealso cref="OpsRotaPlusSmtpOptions"/>
/// <seealso cref="IOpsRotaPlusEmailNotificationService"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusEmailNotificationService, so it is not actually unused.")]
internal sealed class OpsRotaPlusEmailNotificationService(
	OpsRotaPlusSmtpOptions smtpOptions,
	ILogger<OpsRotaPlusEmailNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusEmailNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	/// <summary>
	/// Sends an email asynchronously to the specified recipient via SMTP.
	/// </summary>
	/// <param name="toEmail">The recipient's email address. Must be a valid RFC 5322-compliant address.</param>
	/// <param name="subject">The subject of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="body">The body content of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> once the SMTP server accepts the message for delivery.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="toEmail"/>, <paramref name="subject"/>, or <paramref name="body"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="toEmail"/> is not a valid RFC 5322 address.</exception>
	/// <exception cref="SmtpException">Thrown if the SMTP server rejects or cannot deliver the message.</exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendEmailAsync(&quot;user@example.com&quot;, &quot;Subject&quot;, &quot;Body&quot;);
	/// </code>
	/// </example>
	public async Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(toEmail);
		ArgumentException.ThrowIfNullOrWhiteSpace(subject);
		ArgumentException.ThrowIfNullOrWhiteSpace(body);

		MailAddress toAddress = new(toEmail);

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.EMAIL,
			OpsRotaPlusTelemetry.Providers.SMTP,
			() => SendEmailCoreAsync(toAddress, toEmail, subject, body, cancellationToken),
			static sent => sent).ConfigureAwait(false);
	}

	private async Task<bool> SendEmailCoreAsync(MailAddress toAddress, string toEmail, string subject, string body, CancellationToken cancellationToken)
	{
		try
		{
			using SmtpClient smtpClient = CreateSmtpClient();
			using MailMessage mailMessage = new(smtpOptions.FromAddress!, toAddress.Address, subject, body);

			await smtpClient.SendMailAsync(mailMessage, cancellationToken).ConfigureAwait(false);

			return true;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending email to {_redactors.Redact(Taxonomy.EmailAddress, toEmail)}", ex);
			throw;
		}
	}

	/// <summary>
	/// Creates and configures an SMTP client instance using the configured <see cref="OpsRotaPlusSmtpOptions"/>.
	/// </summary>
	/// <returns>A configured <see cref="SmtpClient"/> instance ready for sending email messages.</returns>
	private SmtpClient CreateSmtpClient()
	{
		SmtpClient smtpClient = new(smtpOptions.Host, smtpOptions.Port)
		{
			EnableSsl = smtpOptions.UseSsl,
		};

		if (smtpOptions.Credential is not null)
		{
			smtpClient.Credentials = smtpOptions.Credential;
		}
		else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			smtpClient.UseDefaultCredentials = true;
		}

		return smtpClient;
	}
}
