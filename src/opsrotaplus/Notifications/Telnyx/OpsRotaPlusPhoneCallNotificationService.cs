// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusPhoneCallNotificationService"/> using the Telnyx Call Control API.
/// </summary>
/// <param name="callControlDialService">The Telnyx Call Control dial service client for REST operations.</param>
/// <param name="telnyxOptions">Telnyx configuration options including sender phone number, connection ID, and webhook URL.</param>
/// <param name="logger">Logger for diagnostics and error reporting; may be <see langword="null"/>.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Telnyx's Call Control API is asynchronous and webhook-driven: dialing a number only rings it - speaking
/// <c>message</c>[see <see cref="MakePhoneCallAsync"/>] requires a separate <c>actions/speak</c>
/// command issued once the call answers, an event this webhook-receiver-less class has no way to observe.
/// <see cref="MakePhoneCallAsync"/> passes <c>message</c> through as the call's Base64-encoded
/// <c>client_state</c> and relies on <see cref="OpsRotaPlusTelnyxOptions.WebhookUrl"/> - a caller-hosted endpoint -
/// to read it back off the <c>call.answered</c> webhook and issue the actual speak command. This is Telnyx's own
/// documented mechanism for exactly this situation, not a workaround.
/// </para>
/// <para>
/// <b>Unlike Plivo</b>, whose <c>Call.Create</c> response cannot be resolved via a later status query (see
/// <c>OpsRotaPlus.Notifications.Plivo</c>), Telnyx's Dial response's <c>call_control_id</c> is the same identifier
/// <see cref="GetPhoneCallStatusAsync"/> queries - no request/call ID split. The trade-off is coarser status: a
/// Call Control retrieve reports only <c>is_alive</c> (a boolean), not a granular status enum, so
/// <see cref="GetPhoneCallStatusAsync"/> can only tell that the leg is still up (mapped to
/// <see cref="PhoneCallStatus.InProgress"/>). A leg that is no longer up is reported as
/// <see cref="PhoneCallStatus.Unknown"/>: without listening for the call's own webhooks, a normal hangup cannot be told apart
/// from a busy signal, a missed call or a failure. This is a genuine, verified Call Control API constraint, not an
/// implementation gap.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
/// var status = await service.GetPhoneCallStatusAsync(callId);
/// </code>
/// </example>
/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
/// <seealso cref="OpsRotaPlusTelnyxOptions"/>
/// <seealso href="https://developers.telnyx.com/docs/voice/programmable-voice/call-control"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusPhoneCallNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusPhoneCallNotificationService(
	CallControlDialService callControlDialService,
	OpsRotaPlusTelnyxOptions telnyxOptions,
	ILogger<OpsRotaPlusPhoneCallNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusPhoneCallNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	#region Private
	/// <summary>
	/// Returns the source-generated regular expression for validating E.164 phone numbers.
	/// </summary>
	/// <returns>A <see cref="Regex"/> instance for E.164 phone number validation.</returns>
	[GeneratedRegex(@"^\+\d{10,15}$")]
	private partial Regex GetPhoneNumberRegex();
	#endregion Private

	/// <summary>
	/// Retrieves the current status of a previously initiated phone call by its call control ID.
	/// </summary>
	/// <param name="callId">The Telnyx <c>call_control_id</c> of the phone call to query, as returned by <see cref="MakePhoneCallAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="PhoneCallStatus"/> of the call.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="callId"/> is null or empty.</exception>
	/// <remarks>
	/// See the class remarks for why this only ever resolves to <see cref="PhoneCallStatus.InProgress"/> or
	/// <see cref="PhoneCallStatus.Unknown"/>. Errors are logged and rethrown for upstream handling.
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetPhoneCallStatusAsync(callControlId);
	/// </code>
	/// </example>
	/// <seealso cref="PhoneCallStatus"/>
	/// <seealso href="https://developers.telnyx.com/api/call-control/call-status"/>
	public async Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(callId);

		try
		{
			CallDialResponse call = await callControlDialService.RetrieveAsync(callId, cancellationToken: cancellationToken).ConfigureAwait(false);

			return call.IsAlive ? PhoneCallStatus.InProgress : PhoneCallStatus.Unknown;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error fetching phone call status for Call ID: {callId}", ex);
			throw;
		}
	}

	/// <summary>
	/// Initiates a phone call asynchronously to the specified phone number with a message.
	/// </summary>
	/// <param name="phoneNumber">The recipient's phone number in E.164 format (e.g., <c>+1234567890</c>).</param>
	/// <param name="message">The message to be spoken during the call, round-tripped via <c>client_state</c> to <see cref="OpsRotaPlusTelnyxOptions.WebhookUrl"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the Telnyx <c>call_control_id</c>, or <c>null</c> if the call could not be queued.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the call cannot be initiated due to Telnyx API errors.</exception>
	/// <remarks>
	/// See the class remarks for how <paramref name="message"/> reaches the caller-hosted webhook that speaks it.
	/// Errors are logged and rethrown for upstream handling. Cancellation is supported for long-running operations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Your appointment is scheduled.&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetPhoneCallStatusAsync"/>
	/// <seealso href="https://developers.telnyx.com/api/call-control/dial"/>
	public async Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		if (!GetPhoneNumberRegex().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.PHONE_CALL,
			OpsRotaPlusTelemetry.Providers.TELNYX,
			() => MakePhoneCallCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> MakePhoneCallCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			CallControlDialOptions dialOptions = new()
			{
				From = telnyxOptions.FromPhoneNumber,
				To = phoneNumber,
				ConnectionId = telnyxOptions.ConnectionId,
				WebhookUrl = telnyxOptions.WebhookUrl,
				ClientState = Convert.ToBase64String(Encoding.UTF8.GetBytes(message)),
			};

			CallDialResponse call = await callControlDialService.CreateAsync(dialOptions, cancellationToken: cancellationToken).ConfigureAwait(false);

			if (string.IsNullOrEmpty(call.CallControlId))
			{
				logger?.LogPhoneCallFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), "NoCallControlIdReturned");
				return null;
			}

			return call.CallControlId;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error making phone call to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
