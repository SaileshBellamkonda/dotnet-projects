// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>
/// Provides SMTP email step implementations for workflows, supporting email delivery and HTML-to-text conversion.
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
///   <item>Support for To, CC, and Reply-To recipients, and in version 2 for Bcc recipients and attachments</item>
///   <item>Automatic exception handling with conversion to <see cref="StepFailureException"/></item>
/// </list>
/// </para>
/// <para>
/// Exception handling:
/// All SMTP errors (authentication failures, network errors, server rejections) are caught, logged, and re-thrown as
/// <see cref="StepFailureException"/> to enable workflow error handling and retry policies. The password of the credential is
/// taken out of what is logged and thrown.
/// </para>
/// <para>
/// Telemetry:
/// The implementation tracks email send operations and HTML-to-text conversions using OpenTelemetry counters and up-down counters
/// for active operations, with unique correlation IDs for distributed tracing.
/// </para>
/// </remarks>
/// <seealso cref="IEmailSteps"/>
/// <seealso cref="SmtpSettings"/>
/// <seealso cref="SmtpClient"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the Workflow runtime and used as the implementation of IEmailSteps, so it is not actually unused.")]
internal sealed partial class SmtpEmailSteps : IEmailSteps
{
	/// <summary>
	/// Gets the meter instance for collecting telemetry metrics across all email operations.
	/// </summary>
	private readonly Meter _meterV1;

	/// <summary>
	/// Gets the counter for tracking the number of <see cref="SendEmailV1Async"/> attempts.
	/// </summary>
	/// <remarks>
	/// Named (and incremented) for attempts, not successes, matching the <c>.runs</c> convention this library's
	/// other step counters use (e.g. SFTP's <c>step.sftp.upload.runs</c>) — it is incremented before the send is
	/// attempted, so a failed send is still counted.
	/// </remarks>
	private readonly Counter<long> _sendEmailRunCountV1;

	/// <summary>
	/// Gets the counter for tracking the <see cref="SendEmailV1Async"/> attempts that failed.
	/// </summary>
	/// <remarks>A cancellation requested through the token of the step is not a failure.</remarks>
	private readonly Counter<long> _sendEmailFailureCountV1;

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

	/// <summary>Gets the meter instance of the instruments of <see cref="SendEmailV2Async"/>.</summary>
	private readonly Meter _meterV2;

	/// <summary>Counts the <see cref="SendEmailV2Async"/> attempts, on the instrument name of version 1.</summary>
	private readonly Counter<long> _sendEmailRunCountV2;

	/// <summary>Counts the <see cref="SendEmailV2Async"/> attempts that failed, on the instrument name of version 1.</summary>
	private readonly Counter<long> _sendEmailFailureCountV2;

	/// <summary>Tracks the <see cref="SendEmailV2Async"/> operations in progress, on the instrument name of version 1.</summary>
	private readonly UpDownCounter<long> _activeSendEmailV2;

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
	private readonly ILogger<SmtpEmailSteps>? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SmtpEmailSteps"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="smtpSettings">The SMTP server configuration settings containing host, port, and authentication details.</param>
	/// <param name="logger">The optional logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="WorkflowInfrastructureMeter.Instance"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="smtpSettings"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="smtpSettings"/> carries a <see cref="SmtpSettings.Credential"/> and <see cref="SmtpSettings.UseSSL"/> is <see langword="false"/>, before any connection is made.</exception>
	/// <remarks>
	/// <para>
	/// This constructor initializes the telemetry infrastructure by creating OpenTelemetry counters for tracking email operations.
	/// </para>
	/// <para>
	/// Telemetry metrics created:
	/// <list type="bullet">
	///   <item>step.send_email.runs - Counter for total send attempts (including ones that fail)</item>
	///   <item>step.send_email.failures - Counter for send attempts that failed (a cancellation of the step is not counted)</item>
	///   <item>step.send_email.active - UpDownCounter for active send operations</item>
	///   <item>step.email_to_text.runs - Counter for total conversions performed</item>
	///   <item>step.email_to_text.active - UpDownCounter for active conversion operations</item>
	/// </list>
	/// </para>
	/// </remarks>
	public SmtpEmailSteps(
		SmtpSettings smtpSettings,
		ILogger<SmtpEmailSteps>? logger,
		IMeterFactory? meterFactory
		)
	{
		SmtpSettingsValidator.ThrowIfCredentialWithoutTls(smtpSettings);
		_smtpSettings = smtpSettings;
		_logger = logger;
		_meterV1 = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
		_sendEmailRunCountV1 = _meterV1.CreateCounter<long>("step.send_email.runs");
		_sendEmailFailureCountV1 = _meterV1.CreateCounter<long>("step.send_email.failures");
		_emailToTextCountV1 = _meterV1.CreateCounter<long>("step.email_to_text.runs");
		_activeEmailToTextV1 = _meterV1.CreateUpDownCounter<long>("step.email_to_text.active");
		_activeSendEmailV1 = _meterV1.CreateUpDownCounter<long>("step.send_email.active");
		_meterV2 = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V2") ?? WorkflowInfrastructureMeter.Instance;
		_sendEmailRunCountV2 = _meterV2.CreateCounter<long>("step.send_email.runs");
		_sendEmailFailureCountV2 = _meterV2.CreateCounter<long>("step.send_email.failures");
		_activeSendEmailV2 = _meterV2.CreateUpDownCounter<long>("step.send_email.active");
	}

	/// <summary>
	/// Initializes static members of the <see cref="SmtpEmailSteps"/> class, configuring HTML-to-text conversion options.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This static constructor configures the shared <see cref="_htmlToTextOptions"/> instance with formatting rules
	/// for converting HTML email content to plain text, including paragraph formatting, horizontal rules, and table handling.
	/// </para>
	/// </remarks>
	static SmtpEmailSteps()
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

	/// <inheritdoc/>
	/// <exception cref="StepFailureException">
	/// Thrown when SMTP sending fails due to authentication errors, network failures, server rejections, or other SMTP protocol errors.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled, so the dispatcher can tell an abort or attempt timeout from a step failure.
	/// </exception>
	public async Task SendEmailV1Async(EmailNotificationDataV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		_activeSendEmailV1.Add(1);
		_sendEmailRunCountV1.Add(1);
		try
		{
			// Create and configure SMTP client and mail message
			using SmtpClient smtpClient = GetSmtpClient();
			using MailMessage mailMessage = new();

			// A SendTimeout is combined with the caller's own token rather than replacing it, so either one ending
			// the wait cancels the send; SmtpClient.Timeout is not used here since it has no effect on
			// SendMailAsync -- see SmtpSettings.SendTimeout's own remarks.
			using CancellationTokenSource? timeoutSource = _smtpSettings.SendTimeout is { } sendTimeout
				? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
				: null;
			timeoutSource?.CancelAfter(_smtpSettings.SendTimeout!.Value);
			CancellationToken effectiveToken = timeoutSource?.Token ?? cancellationToken;

			mailMessage.From = new MailAddress(request.From);
			mailMessage.Subject = request.Subject;
			mailMessage.Body = request.Body;
			mailMessage.IsBodyHtml = request.IsBodyHtml;

			// Add recipients
			foreach (string toAddress in request.To.Distinct(StringComparer.OrdinalIgnoreCase))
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

			// Send the email asynchronously
			await smtpClient.SendMailAsync(mailMessage, effectiveToken).ConfigureAwait(false);
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure. The filter keeps a timeout that did not
		// come from that token (for example SmtpSettings.SendTimeout) a genuine step failure.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			// Count, log and rethrow as step failure
			_sendEmailFailureCountV1.Add(1);
			StepFailureException failure = EmailSendFailure.Create(ex, _smtpSettings.Credential);
			// Without the inner exception, which is left out when it holds the password, the redacted failure is logged
			_logger?.LogException(failure.Message, failure.InnerException ?? failure);
			throw failure;
		}
		finally
		{
			_activeSendEmailV1.Add(-1);
		}
	}
}
