// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// The telemetry of OpsRotaPlus: the names of its meter and activity source, and the measurement of a notification send.
/// </summary>
/// <remarks>
/// <para>
/// A host subscribes with <c>AddMeter(OpsRotaPlusTelemetry.METER_NAME)</c> and
/// <c>AddSource(OpsRotaPlusTelemetry.ACTIVITY_SOURCE_NAME)</c>; OpsRotaPlus needs no OpenTelemetry package.
/// </para>
/// <para>
/// Every tag takes a value of a closed set (<see cref="Channels"/>, <see cref="Providers"/>, <see cref="ErrorTypes"/>).
/// A recipient, a phone number, an address, a message identifier or a URL is never a tag of a metric or a span.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class OpsRotaPlusTelemetry
{
	/// <summary>The name of the meter of every OpsRotaPlus instrument.</summary>
	public const string METER_NAME = "GoldBull.OpsRotaPlus";

	/// <summary>The name of the activity source of every OpsRotaPlus span.</summary>
	public const string ACTIVITY_SOURCE_NAME = "GoldBull.OpsRotaPlus";

	/// <summary>The version of the meter and of the activity source. It changes when a name, a unit or a tag changes meaning.</summary>
	public const string VERSION = "V1";

	/// <summary>The name of the span of one notification send.</summary>
	public const string SPAN_NOTIFICATION_SEND = "opsrotaplus.notification.send";

	/// <summary>The counter of the sends that the provider accepted.</summary>
	public const string NOTIFICATIONS_SENT = "opsrotaplus.notification.sent";

	/// <summary>The counter of the sends that failed, tagged with <see cref="TAG_ERROR_TYPE"/>.</summary>
	public const string NOTIFICATION_FAILURES = "opsrotaplus.notification.failures";

	/// <summary>The histogram of the duration of a send in milliseconds, whatever its outcome.</summary>
	public const string NOTIFICATION_DURATION = "opsrotaplus.notification.duration";

	/// <summary>The tag that names the channel, one of <see cref="Channels"/>.</summary>
	public const string TAG_CHANNEL = "opsrotaplus.channel";

	/// <summary>The tag that names the provider, one of <see cref="Providers"/>.</summary>
	public const string TAG_PROVIDER = "opsrotaplus.provider";

	/// <summary>The tag that says why a send failed, one of <see cref="ErrorTypes"/>.</summary>
	public const string TAG_ERROR_TYPE = "error.type";

	private static readonly FrozenSet<string> _channels = FrozenSet.Create(StringComparer.Ordinal, Channels.EMAIL, Channels.SMS, Channels.PHONE_CALL, Channels.PUSH, Channels.SLACK, Channels.TEAMS, Channels.WEBHOOK);

	private static readonly FrozenSet<string> _providers = FrozenSet.Create(StringComparer.Ordinal, Providers.SMTP, Providers.GMAIL, Providers.OUTLOOK, Providers.TWILIO, Providers.PLIVO, Providers.SINCH, Providers.TELNYX, Providers.VONAGE, Providers.AZURE_NOTIFICATION_HUBS, Providers.SLACK, Providers.TEAMS, Providers.WEBHOOK);

	// Not disposed: both live as long as the process.
	private static readonly Meter _meter = new(METER_NAME, VERSION);
	private static readonly ActivitySource _source = new(ACTIVITY_SOURCE_NAME, VERSION);
	private static readonly Counter<long> _sent = _meter.CreateCounter<long>(NOTIFICATIONS_SENT, description: "Notification sends the provider accepted.");
	private static readonly Counter<long> _failures = _meter.CreateCounter<long>(NOTIFICATION_FAILURES, description: "Notification sends that failed.");
	private static readonly Histogram<double> _duration = _meter.CreateHistogram<double>(NOTIFICATION_DURATION, "ms", "Duration of a notification send.");

	/// <summary>
	/// Runs a notification send inside a span and records its outcome and duration.
	/// </summary>
	/// <typeparam name="T">The result of the send.</typeparam>
	/// <param name="channel">The channel, one of <see cref="Channels"/>. Any other value is recorded as <c>other</c>.</param>
	/// <param name="provider">The provider, one of <see cref="Providers"/>. Any other value is recorded as <c>other</c>.</param>
	/// <param name="send">The send.</param>
	/// <param name="accepted">
	/// Says whether a result means that the provider accepted the message. A result it refuses, such as <see langword="false"/>
	/// or a <see langword="null"/> message identifier, counts as a failure with the error type <see cref="ErrorTypes.REJECTED"/>.
	/// </param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of <paramref name="send"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// An exception of <paramref name="send"/> is counted and thrown on unchanged. Its message is recorded nowhere, because it
	/// can name the recipient or the address of a webhook. This method is asynchronous; <paramref name="send"/> observes the
	/// cancellation.
	/// </remarks>
	public static Task<T> MeasureAsync<T>(string channel, string provider, Func<Task<T>> send, Func<T, bool> accepted)
	{
		ArgumentNullException.ThrowIfNull(channel);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(send);
		ArgumentNullException.ThrowIfNull(accepted);

		return RunAsync(_channels.Contains(channel) ? channel : ErrorTypes.OTHER, _providers.Contains(provider) ? provider : ErrorTypes.OTHER, send, accepted);
	}

	private static async Task<T> RunAsync<T>(string channel, string provider, Func<Task<T>> send, Func<T, bool> accepted)
	{
		using Activity? activity = _source.StartActivity(SPAN_NOTIFICATION_SEND, ActivityKind.Client);
		activity?.SetTag(TAG_CHANNEL, channel);
		activity?.SetTag(TAG_PROVIDER, provider);
		long started = Stopwatch.GetTimestamp();
		string? errorType = null;

		try
		{
			T result = await send().ConfigureAwait(false);
			errorType = accepted(result) ? null : ErrorTypes.REJECTED;

			return result;
		}
		catch (Exception exception)
		{
			errorType = ErrorTypeOf(exception);
			throw;
		}
		finally
		{
			Record(activity, channel, provider, errorType, Stopwatch.GetElapsedTime(started));
		}
	}

	private static void Record(Activity? activity, string channel, string provider, string? errorType, TimeSpan elapsed)
	{
		TagList tags = new() { { TAG_CHANNEL, channel }, { TAG_PROVIDER, provider } };
		_duration.Record(elapsed.TotalMilliseconds, tags);

		if (errorType is null)
		{
			_sent.Add(1, tags);
			return;
		}

		tags.Add(TAG_ERROR_TYPE, errorType);
		_failures.Add(1, tags);
		activity?.SetTag(TAG_ERROR_TYPE, errorType);
		activity?.SetStatus(ActivityStatusCode.Error);
	}

	// HttpClient reports its own timeout as a cancellation that carries a TimeoutException.
	private static string ErrorTypeOf(Exception exception) => exception switch
	{
		TimeoutException or OperationCanceledException { InnerException: TimeoutException } => ErrorTypes.TIMEOUT,
		OperationCanceledException => ErrorTypes.CANCELLED,
		_ => ErrorTypes.OTHER,
	};

	/// <summary>The values of <see cref="TAG_CHANNEL"/>.</summary>
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The values of a tag are read as members of the telemetry class.")]
	[SuppressMessage("Naming", "CA1724:Type names should not match namespaces", Justification = "The type is only reached through its outer class.")]
	public static class Channels
	{
		/// <summary>The value <c>email</c>.</summary>
		public const string EMAIL = "email";

		/// <summary>The value <c>sms</c>.</summary>
		public const string SMS = "sms";

		/// <summary>The value <c>phone_call</c>.</summary>
		public const string PHONE_CALL = "phone_call";

		/// <summary>The value <c>push</c>.</summary>
		public const string PUSH = "push";

		/// <summary>The value <c>slack</c>.</summary>
		public const string SLACK = "slack";

		/// <summary>The value <c>teams</c>.</summary>
		public const string TEAMS = "teams";

		/// <summary>The value <c>webhook</c>.</summary>
		public const string WEBHOOK = "webhook";
	}

	/// <summary>The values of <see cref="TAG_PROVIDER"/>.</summary>
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The values of a tag are read as members of the telemetry class.")]
	public static class Providers
	{
		/// <summary>The value <c>smtp</c>.</summary>
		public const string SMTP = "smtp";

		/// <summary>The value <c>gmail</c>.</summary>
		public const string GMAIL = "gmail";

		/// <summary>The value <c>outlook</c>.</summary>
		public const string OUTLOOK = "outlook";

		/// <summary>The value <c>twilio</c>.</summary>
		public const string TWILIO = "twilio";

		/// <summary>The value <c>plivo</c>.</summary>
		public const string PLIVO = "plivo";

		/// <summary>The value <c>sinch</c>.</summary>
		public const string SINCH = "sinch";

		/// <summary>The value <c>telnyx</c>.</summary>
		public const string TELNYX = "telnyx";

		/// <summary>The value <c>vonage</c>.</summary>
		public const string VONAGE = "vonage";

		/// <summary>The value <c>azure_notification_hubs</c>.</summary>
		public const string AZURE_NOTIFICATION_HUBS = "azure_notification_hubs";

		/// <summary>The value <c>slack</c>.</summary>
		public const string SLACK = "slack";

		/// <summary>The value <c>teams</c>.</summary>
		public const string TEAMS = "teams";

		/// <summary>The value <c>webhook</c>.</summary>
		public const string WEBHOOK = "webhook";
	}

	/// <summary>The values of <see cref="TAG_ERROR_TYPE"/>.</summary>
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The values of a tag are read as members of the telemetry class.")]
	public static class ErrorTypes
	{
		/// <summary>The value <c>timeout</c>.</summary>
		public const string TIMEOUT = "timeout";

		/// <summary>The value <c>cancelled</c>.</summary>
		public const string CANCELLED = "cancelled";

		/// <summary>The value <c>rejected</c>.</summary>
		public const string REJECTED = "rejected";

		/// <summary>The value <c>other</c>.</summary>
		public const string OTHER = "other";
	}
}
