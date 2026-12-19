// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusEmailNotificationService"/> using Microsoft Graph's <c>sendMail</c> action.
/// </summary>
/// <param name="graphServiceClient">The Microsoft Graph client, authenticated app-only against <see cref="OpsRotaPlusOutlookOptions"/>.</param>
/// <param name="outlookOptions">Validated Outlook configuration options, including the sending mailbox.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Mail is sent as <see cref="OpsRotaPlusOutlookOptions.SenderUserPrincipalName"/>'s mailbox
/// (<c>/users/{userPrincipalName}/sendMail</c>), not <c>/me/sendMail</c> - there is no signed-in user in an
/// app-only, service-to-service dispatch path.
/// </para>
/// <para>
/// Like SMTP, Microsoft Graph's <c>sendMail</c> action reports success/failure purely via HTTP status (a
/// <c>202 Accepted</c> once the request is queued, never a synchronous delivery verdict) - there is no structured
/// body this service can inspect. Accordingly it returns <see langword="true"/> once Graph accepts the request and
/// lets failures propagate as exceptions.
/// </para>
/// </remarks>
/// <seealso cref="OpsRotaPlusOutlookOptions"/>
/// <seealso cref="IOpsRotaPlusEmailNotificationService"/>
/// <seealso href="https://learn.microsoft.com/en-us/graph/api/user-sendmail">Microsoft Graph: user: sendMail</seealso>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusEmailNotificationService, so it is not actually unused.")]
internal sealed class OpsRotaPlusEmailNotificationService(
	GraphServiceClient graphServiceClient,
	OpsRotaPlusOutlookOptions outlookOptions,
	ILogger<OpsRotaPlusEmailNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusEmailNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	/// <summary>
	/// Sends an email asynchronously to the specified recipient via Microsoft Graph.
	/// </summary>
	/// <param name="toEmail">The recipient's email address. Must be a valid RFC 5322-compliant address.</param>
	/// <param name="subject">The subject of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="body">The body content of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> once Microsoft Graph accepts the message.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="toEmail"/>, <paramref name="subject"/>, or <paramref name="body"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="toEmail"/> is not a valid RFC 5322 address.</exception>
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
			OpsRotaPlusTelemetry.Providers.OUTLOOK,
			() => SendEmailCoreAsync(toAddress, toEmail, subject, body, cancellationToken),
			static sent => sent).ConfigureAwait(false);
	}

	private async Task<bool> SendEmailCoreAsync(MailAddress toAddress, string toEmail, string subject, string body, CancellationToken cancellationToken)
	{
		try
		{
			SendMailPostRequestBody requestBody = new()
			{
				Message = new Message
				{
					Subject = subject,
					Body = new ItemBody
					{
						ContentType = BodyType.Text,
						Content = body,
					},
					ToRecipients =
					[
						new Recipient { EmailAddress = new EmailAddress { Address = toAddress.Address } },
					],
				},
				SaveToSentItems = false,
			};

			await graphServiceClient.Users[outlookOptions.SenderUserPrincipalName].SendMail
				.PostAsync(requestBody, cancellationToken: cancellationToken).ConfigureAwait(false);

			return true;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending Outlook email to {_redactors.Redact(Taxonomy.EmailAddress, toEmail)}", ex);
			throw;
		}
	}
}
