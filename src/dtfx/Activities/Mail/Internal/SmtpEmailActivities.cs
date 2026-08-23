// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Mail.Internal;

/// <summary>
/// Provides SMTP email activity implementations for DTFx orchestrations, supporting email delivery and HTML-to-text conversion.
/// </summary>
/// <remarks>
/// <para>
/// This implementation sends email notifications via SMTP with comprehensive OpenTelemetry telemetry tracking and HTML content processing.
/// All email operations are configured via <see cref="SmtpSettings"/> and support both plain text and HTML email formats.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>SMTP email delivery with SSL/TLS encryption support</item>
///   <item>HTML-to-plain-text conversion using configurable options</item>
///   <item>OpenTelemetry metrics for email send operations and conversions</item>
///   <item>Support for To, CC, and Reply-To recipients</item>
///   <item>Automatic exception handling with conversion to <see cref="DurableTaskFailureException"/></item>
/// </list>
/// </para>
/// <para>
/// Exception handling:
/// All SMTP errors (authentication failures, network errors, server rejections) are caught, logged, and re-thrown as
/// <see cref="DurableTaskFailureException"/> to enable DTFx orchestration error handling and retry policies.
/// </para>
/// <para>
/// Telemetry:
/// The implementation tracks email send operations and HTML-to-text conversions using OpenTelemetry counters and up-down counters
/// for active operations on the shared DTFx meter. The instruments carry no tags, since a tag whose value differs per call would mint
/// a new metric series for every measurement.
/// </para>
/// </remarks>
/// <seealso cref="IEmailActivities"/>
/// <seealso cref="SmtpSettings"/>
/// <seealso cref="SmtpClient"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the DTFx runtime and used as the implementation of IEmailActivities, so it is not actually unused.")]
internal sealed class SmtpEmailActivities : IEmailActivities
{
	/// <summary>
	/// Gets the meter instance for collecting telemetry metrics across all email operations.
	/// </summary>
	private readonly Meter _meterV1;
	
	/// <summary>
	/// Gets the counter for tracking the number of <see cref="SendEmailV1Async"/> attempts.
	/// </summary>
	/// <remarks>
	/// Incremented before the send is attempted, so a failed send is still counted.
	/// </remarks>
	private readonly Counter<long> _emailsSentCountV1;
	
	/// <summary>
	/// Gets the counter for tracking the total number of email-to-text conversions.
	/// </summary>
	private readonly Counter<long> _emailToTextCountV1;
	
	/// <summary>
	/// Gets the up-down counter for tracking active email send operations.
	/// </summary>
	private readonly UpDownCounter<long> _activeSendEmailV1;
	
	/// <summary>
	/// Gets the up-down counter for tracking active email-to-text conversion operations.
	/// </summary>
	private readonly UpDownCounter<long> _activeEmailToTextV1;

	/// <summary>
	/// Gets the shared HTML-to-text conversion options used for all conversion operations.
	/// </summary>
	private static readonly HtmlToTextOptions _htmlToTextOptions = new()
	{
		Wordwrap = 1024,
		PreserveNewlines = false
	};

	/// <summary>
	/// Gets the SMTP server configuration settings.
	/// </summary>
	private readonly SmtpSettings _smtpSettings;
	
	/// <summary>
	/// Gets the optional logger for recording operation details and errors.
	/// </summary>
	private readonly ILogger<SmtpEmailActivities>? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SmtpEmailActivities"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="smtpSettings">The SMTP server configuration settings containing host, port, and authentication details.</param>
	/// <param name="logger">The optional logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="DTFxMeter.Instance"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="smtpSettings"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="smtpSettings"/> carries a <see cref="SmtpSettings.Credential"/> and <see cref="SmtpSettings.UseSSL"/> is <see langword="false"/>, before any connection is made.</exception>
	/// <remarks>
	/// <para>
	/// This constructor initializes the telemetry infrastructure by creating OpenTelemetry counters for tracking email operations.
	/// </para>
	/// <para>
	/// Telemetry metrics created:
	/// <list type="bullet">
	///   <item>activity.send_email.runs - Counter for total send attempts (including ones that fail)</item>
	///   <item>activity.send_email.active - UpDownCounter for active send operations</item>
	///   <item>activity.email_to_text.runs - Counter for total conversions performed</item>
	///   <item>activity.email_to_text.active - UpDownCounter for active conversion operations</item>
	/// </list>
	/// </para>
	/// </remarks>
	public SmtpEmailActivities(
		SmtpSettings smtpSettings,
		ILogger<SmtpEmailActivities>? logger,
		IMeterFactory? meterFactory
		)
	{
		SmtpSettingsValidator.ThrowIfCredentialWithoutTls(smtpSettings);
		_smtpSettings = smtpSettings;
		_logger = logger;
		_meterV1 = meterFactory?.Create(DTFxMeter.Instance.Name, "V1") ?? DTFxMeter.Instance;
		_emailsSentCountV1 = _meterV1.CreateCounter<long>("activity.send_email.runs");
		_emailToTextCountV1 = _meterV1.CreateCounter<long>("activity.email_to_text.runs");
		_activeEmailToTextV1 = _meterV1.CreateUpDownCounter<long>("activity.email_to_text.active");
		_activeSendEmailV1 = _meterV1.CreateUpDownCounter<long>("activity.send_email.active");
	}

	/// <summary>
	/// Initializes static members of the <see cref="SmtpEmailActivities"/> class, configuring HTML-to-text conversion options.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This static constructor configures the shared <see cref="_htmlToTextOptions"/> instance with formatting rules
	/// for converting HTML email content to plain text, including paragraph formatting, horizontal rules, and table handling.
	/// </para>
	/// </remarks>
	static SmtpEmailActivities()
	{
		_htmlToTextOptions.P.Options.LeadingLineBreaks = 1;
		_htmlToTextOptions.P.Options.TrimEmptyLines = true;
		_htmlToTextOptions.P.Options.TrailingLineBreaks = 0;
		_htmlToTextOptions.Hr.Options.Length = 10;
		_htmlToTextOptions.Hr.Options.LeadingLineBreaks = 1;
		_htmlToTextOptions.Hr.Options.TrailingLineBreaks = 0;
		_htmlToTextOptions.Table.Format = "dataTable";
	}

	/// <inheritdoc/>
	public Task<string> EmailDataToTextV1Async(EmailNotificationDataV1 request)
	{
		_activeEmailToTextV1.Add(1);
		try
		{
			_emailToTextCountV1.Add(1);
			StringBuilder stringBuilder = new();
			// Add sender information
			stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "From: {0}\n", request.From);
			// Add recipient information
			stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "To: {0}\n", string.Join(", ", request.To));
			// Add CC information if present
			if (request.Cc?.Any() == true)
			{
				stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "CC: {0}\n", string.Join(", ", request.Cc));
			}
			// Add subject
			stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "Subject: {0}\n", request.Subject);
			stringBuilder.AppendLine();
			// Add body, converting HTML to text if necessary
			if (!string.IsNullOrWhiteSpace(request.Body))
			{
				HtmlToTextConverter converter = new();
				string message = request.IsBodyHtml ? converter.Convert(request.Body, _htmlToTextOptions) : request.Body;
				stringBuilder.AppendLine(message);
			}
			return Task.FromResult(stringBuilder.ToString());
		}
		finally
		{
			_activeEmailToTextV1.Add(-1);
		}
	}

	/// <summary>
	/// Creates and configures an SMTP client instance using the configured <see cref="SmtpSettings"/>.
	/// </summary>
	/// <returns>
	/// A configured <see cref="SmtpClient"/> instance ready for sending email messages.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method creates a new SMTP client with the configured host, port, SSL settings, and credentials.
	/// On Windows platforms, if no credentials are provided, the client will attempt to use default Windows credentials.
	/// </para>
	/// </remarks>
	private SmtpClient GetSmtpClient()
	{
		SmtpClient smtpClient = new(_smtpSettings.Host, _smtpSettings.Port)
		{
			EnableSsl = _smtpSettings.UseSSL,
		};

		// Set credentials if provided, otherwise use default credentials on Windows
		if (_smtpSettings.Credential is not null)
		{
			smtpClient.Credentials = _smtpSettings.Credential;
		}
		else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			smtpClient.UseDefaultCredentials = true;
		}

		return smtpClient;
	}

	/// <summary>
	/// Builds the <see cref="MailMessage"/> for an email notification.
	/// </summary>
	/// <param name="request">The <see cref="EmailNotificationDataV1"/> to build the message from.</param>
	/// <returns>
	/// A new <see cref="MailMessage"/> that the caller owns and disposes.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The recipients in <see cref="EmailNotificationDataV1.To"/> are added as given. The carbon copy and reply-to addresses are added once per
	/// address, compared without regard to case, with the first spelling winning.
	/// </para>
	/// <para>
	/// Building the message touches no network, so it is separate from the delivery to keep it testable.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown when neither <see cref="EmailNotificationDataV1.To"/> nor <see cref="EmailNotificationDataV1.Cc"/> of <paramref name="request"/>
	/// holds a recipient.
	/// </exception>
	/// <exception cref="FormatException">
	/// Thrown when the sender or one of the recipient addresses is not a valid email address.
	/// </exception>
	internal static MailMessage CreateMailMessage(EmailNotificationDataV1 request)
	{
		ThrowIfNotSendable(request);

		MailMessage mailMessage = new();
		try
		{
			mailMessage.From = new MailAddress(request.From);
			mailMessage.Subject = request.Subject;
			mailMessage.Body = request.Body;
			mailMessage.IsBodyHtml = request.IsBodyHtml;

			// Add recipients
			foreach (string toAddress in request.To ?? [])
			{
				mailMessage.To.Add(toAddress);
			}

			// Add CC recipients if present
			if (request.Cc?.Any() == true)
			{
				foreach (string toAddress in request.Cc.Distinct(StringComparer.OrdinalIgnoreCase))
				{
					mailMessage.CC.Add(toAddress);
				}
			}

			// Add Reply-To addresses if present
			if (request.ReplyTo?.Any() == true)
			{
				foreach (string replyTo in request.ReplyTo.Distinct(StringComparer.OrdinalIgnoreCase))
				{
					mailMessage.ReplyToList.Add(replyTo);
				}
			}

			return mailMessage;
		}
		catch
		{
			mailMessage.Dispose();
			throw;
		}
	}

	/// <summary>
	/// Refuses a request that no message can be built from.
	/// </summary>
	/// <param name="request">The request to check.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when neither <see cref="EmailNotificationDataV1.To"/> nor <see cref="EmailNotificationDataV1.Cc"/> of <paramref name="request"/>
	/// holds a recipient.
	/// </exception>
	private static void ThrowIfNotSendable(EmailNotificationDataV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.To?.Any() != true && request.Cc?.Any() != true)
		{
			throw new ArgumentException(
				$"{nameof(EmailNotificationDataV1)}.{nameof(EmailNotificationDataV1.To)} or {nameof(EmailNotificationDataV1.Cc)} must hold at least one recipient.",
				nameof(request));
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown when neither <see cref="EmailNotificationDataV1.To"/> nor <see cref="EmailNotificationDataV1.Cc"/> of <paramref name="request"/>
	/// holds a recipient.
	/// </exception>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when SMTP sending fails due to authentication errors, network failures, server rejections, or other SMTP protocol errors.
	/// </exception>
	public async Task SendEmailV1Async(EmailNotificationDataV1 request)
	{
		// Before the counters: a request that cannot be sent is not an attempt, and must not leave the active count raised
		ThrowIfNotSendable(request);

		_activeSendEmailV1.Add(1);
		_emailsSentCountV1.Add(1);
		try
		{
			// Create and configure SMTP client and mail message
			using SmtpClient smtpClient = GetSmtpClient();
			using MailMessage mailMessage = CreateMailMessage(request);

			// Send the email asynchronously
			await smtpClient.SendMailAsync(mailMessage).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			// Log exception and rethrow as durable task failure
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			_activeSendEmailV1.Add(-1);
		}
	}
}
