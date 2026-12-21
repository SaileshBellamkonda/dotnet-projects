// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Maps what the engine knows (an exception, a failure kind, a device type, a transport, the access and name of an operation) to the bounded values of the tags and attributes in <see cref="NetTillerTelemetryNames"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every method returns a value from the set of its tag, a value of the bounded shape of its tag (the device type and the protocol: a length limit and a set of characters), or the fixed fallback of that tag, never
/// the input as it came: this is the one place where an unbounded string is turned into a bounded one, so a tag value that does not pass through here is a defect (a source scan in the tests looks for it). None of the
/// methods allocates for a value that is already in its set, and none reflects: an exception is classified by type pattern and a failure kind by <see langword="switch"/>.
/// </para>
/// </remarks>
internal static class NetTillerTagValues
{
	private static readonly SearchValues<char> _deviceTypeCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789_-");

	private const string ACCESS_UNSPECIFIED = "unspecified";

	private const string ACCESS_READ = "read";

	private const string ACCESS_WRITE = "write";

	private const string ACCESS_CONTROL = "control";

	private const string ACCESS_SUBSCRIBE = "subscribe";

	/// <summary>Gets the closed set of the values of <see cref="NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS"/>.</summary>
	internal static IReadOnlySet<string> AccessValues { get; } =
		FrozenSet.ToFrozenSet<string>([ACCESS_UNSPECIFIED, ACCESS_READ, ACCESS_WRITE, ACCESS_CONTROL, ACCESS_SUBSCRIBE], StringComparer.Ordinal);

	/// <summary>Bounds a device type to a tag value.</summary>
	/// <param name="deviceType">The device type, as the registry knows it; <see langword="null"/> or blank when there is none.</param>
	/// <returns>
	/// <see cref="NetTillerTelemetryNames.DEVICE_TYPE_UNKNOWN"/> for a missing or blank device type; the device type (letters folded to lower case) when it has at most
	/// <see cref="NetTillerTelemetryNames.DEVICE_TYPE_MAX_LENGTH"/> characters and only letters, digits, <c>_</c> and <c>-</c>; otherwise <see cref="NetTillerTelemetryNames.VALUE_OTHER"/>.
	/// </returns>
	internal static string DeviceType(string? deviceType)
	{
		if (string.IsNullOrWhiteSpace(deviceType))
		{
			return NetTillerTelemetryNames.DEVICE_TYPE_UNKNOWN;
		}

		if (deviceType.Length > NetTillerTelemetryNames.DEVICE_TYPE_MAX_LENGTH)
		{
			return NetTillerTelemetryNames.VALUE_OTHER;
		}

		bool needsFolding = false;
		foreach (char c in deviceType)
		{
			if (c is >= 'A' and <= 'Z')
			{
				needsFolding = true;
			}
			else if (!_deviceTypeCharacters.Contains(c))
			{
				return NetTillerTelemetryNames.VALUE_OTHER;
			}
		}

		return needsFolding
			? string.Create(deviceType.Length, deviceType, static (destination, source) =>
			{
				for (int index = 0; index < source.Length; index++)
				{
					char c = source[index];
					destination[index] = c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
				}
			})
			: deviceType;
	}

	/// <summary>Bounds an outcome to a tag value.</summary>
	/// <param name="outcome">The outcome a caller computed.</param>
	/// <returns><paramref name="outcome"/> when it is one of <see cref="NetTillerTelemetryNames.Outcomes"/>, otherwise <see cref="NetTillerTelemetryNames.OUTCOME_ERROR"/>.</returns>
	internal static string Outcome(string? outcome) =>
		outcome is not null && NetTillerTelemetryNames.Outcomes.Contains(outcome) ? outcome : NetTillerTelemetryNames.OUTCOME_ERROR;

	/// <summary>Maps a failure to its outcome tag value.</summary>
	/// <param name="exception">The failure, or <see langword="null"/> for success.</param>
	/// <returns>One of <see cref="NetTillerTelemetryNames.Outcomes"/>: the exception type decides, and a failure that is not a NetTiller failure is <see cref="NetTillerTelemetryNames.OUTCOME_ERROR"/>.</returns>
	internal static string OutcomeOf(Exception? exception) => exception switch
	{
		null => NetTillerTelemetryNames.OUTCOME_SUCCESS,
		OperationCanceledException => NetTillerTelemetryNames.OUTCOME_CANCELED,
		DeviceAuthenticationException => NetTillerTelemetryNames.OUTCOME_AUTH,
		DeviceHostKeyException => NetTillerTelemetryNames.OUTCOME_HOST_KEY,
		DeviceConnectTimeoutException => NetTillerTelemetryNames.OUTCOME_CONNECT_TIMEOUT,
		DeviceConnectionException => NetTillerTelemetryNames.OUTCOME_CONNECT,
		DeviceBusyException => NetTillerTelemetryNames.OUTCOME_BUSY,
		DeviceReadTimeoutException => NetTillerTelemetryNames.OUTCOME_READ_TIMEOUT,
		DevicePromptNotFoundException => NetTillerTelemetryNames.OUTCOME_PROMPT,
		DeviceConfigException => NetTillerTelemetryNames.OUTCOME_CONFIG,
		DeviceCommitOutcomeUnknownException => NetTillerTelemetryNames.OUTCOME_COMMIT_UNKNOWN,
		DeviceModeException => NetTillerTelemetryNames.OUTCOME_MODE,
		DeviceUnsupportedException => NetTillerTelemetryNames.OUTCOME_UNSUPPORTED,
		DeviceFileTransferException => NetTillerTelemetryNames.OUTCOME_TRANSFER,
		NetTillerException => NetTillerTelemetryNames.OUTCOME_NET_TILLER,
		_ => NetTillerTelemetryNames.OUTCOME_ERROR,
	};

	/// <summary>Maps a failure kind to its <c>error.type</c> value.</summary>
	/// <param name="kind">The failure kind.</param>
	/// <returns>The value of the kind; <see cref="NetTillerTelemetryNames.ERROR_TYPE_OTHER"/> for a kind this version does not know.</returns>
	internal static string ErrorType(NetTillerFailureKind kind) => kind switch
	{
		NetTillerFailureKind.Unknown => NetTillerTelemetryNames.ERROR_TYPE_UNKNOWN,
		NetTillerFailureKind.ConnectFailed => NetTillerTelemetryNames.ERROR_TYPE_CONNECT_FAILED,
		NetTillerFailureKind.ConnectTimeout => NetTillerTelemetryNames.ERROR_TYPE_CONNECT_TIMEOUT,
		NetTillerFailureKind.AuthenticationFailed => NetTillerTelemetryNames.ERROR_TYPE_AUTHENTICATION_FAILED,
		NetTillerFailureKind.HostKeyRejected => NetTillerTelemetryNames.ERROR_TYPE_HOST_KEY_REJECTED,
		NetTillerFailureKind.ReadFailed => NetTillerTelemetryNames.ERROR_TYPE_READ_FAILED,
		NetTillerFailureKind.ReadTimeout => NetTillerTelemetryNames.ERROR_TYPE_READ_TIMEOUT,
		NetTillerFailureKind.OutputLimitExceeded => NetTillerTelemetryNames.ERROR_TYPE_OUTPUT_LIMIT_EXCEEDED,
		NetTillerFailureKind.PromptNotFound => NetTillerTelemetryNames.ERROR_TYPE_PROMPT_NOT_FOUND,
		NetTillerFailureKind.ModeChangeFailed => NetTillerTelemetryNames.ERROR_TYPE_MODE_CHANGE_FAILED,
		NetTillerFailureKind.ConfigRejected => NetTillerTelemetryNames.ERROR_TYPE_CONFIG_REJECTED,
		NetTillerFailureKind.CommitOutcomeUnknown => NetTillerTelemetryNames.ERROR_TYPE_COMMIT_OUTCOME_UNKNOWN,
		NetTillerFailureKind.DeviceBusy => NetTillerTelemetryNames.ERROR_TYPE_DEVICE_BUSY,
		NetTillerFailureKind.Unsupported => NetTillerTelemetryNames.ERROR_TYPE_UNSUPPORTED,
		NetTillerFailureKind.FileTransferFailed => NetTillerTelemetryNames.ERROR_TYPE_FILE_TRANSFER_FAILED,
		NetTillerFailureKind.LeaseStoreUnavailable => NetTillerTelemetryNames.ERROR_TYPE_LEASE_STORE_UNAVAILABLE,
		NetTillerFailureKind.LockoutGuard => NetTillerTelemetryNames.ERROR_TYPE_LOCKOUT_GUARD,
		NetTillerFailureKind.AuthorizationDenied => NetTillerTelemetryNames.ERROR_TYPE_AUTHORIZATION_DENIED,
		NetTillerFailureKind.ProtocolError => NetTillerTelemetryNames.ERROR_TYPE_PROTOCOL_ERROR,
		_ => NetTillerTelemetryNames.ERROR_TYPE_OTHER,
	};

	/// <summary>Determines whether a name has the shape of a protocol key, which is the shape that bounds the <c>network.protocol.name</c> value.</summary>
	/// <param name="name">The name, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when <paramref name="name"/> is a protocol key (<see cref="ProtocolKeys.IsValid"/>:
	/// 1 to 32 characters that are lower-case ASCII letters, digits or <c>-</c> and starts with a letter);
	/// <see langword="false"/> otherwise, for a missing name too. An underscore is not allowed.</returns>
	internal static bool IsProtocolName([NotNullWhen(true)] string? name) => ProtocolKeys.IsValid(name);

	/// <summary>Bounds the name of a protocol to its <c>network.protocol.name</c> value.</summary>
	/// <param name="name">The telemetry name of the descriptor of the protocol, or the registered name of its transport factory; <see langword="null"/> or blank when there is none.</param>
	/// <returns><paramref name="name"/> when it has the shape of a protocol key (<see cref="IsProtocolName"/>, which bounds the value by length and by characters), otherwise <see cref="NetTillerTelemetryNames.PROTOCOL_OTHER"/>.</returns>
	internal static string Protocol(string? name) =>
		IsProtocolName(name) ? name : NetTillerTelemetryNames.PROTOCOL_OTHER;

	/// <summary>Maps the access of a typed operation to its value.</summary>
	/// <param name="access">The access.</param>
	/// <returns>One of <see cref="AccessValues"/>; <c>unspecified</c> for a value outside the enumeration.</returns>
	internal static string Access(DeviceOperationAccess access) => access switch
	{
		DeviceOperationAccess.Read => ACCESS_READ,
		DeviceOperationAccess.Write => ACCESS_WRITE,
		DeviceOperationAccess.Control => ACCESS_CONTROL,
		DeviceOperationAccess.Subscribe => ACCESS_SUBSCRIBE,
		_ => ACCESS_UNSPECIFIED,
	};

#pragma warning disable GBNP0003 // the UDP transport value is experimental
	/// <summary>Maps the network transport of a protocol to its <c>network.transport</c> value.</summary>
	/// <param name="transport">The transport.</param>
	/// <returns><see cref="NetTillerTelemetryNames.NETWORK_TRANSPORT_UDP"/> for UDP, otherwise <see cref="NetTillerTelemetryNames.NETWORK_TRANSPORT_TCP"/>.</returns>
	internal static string Transport(EndpointNetworkTransport transport) =>
		transport == EndpointNetworkTransport.Udp ? NetTillerTelemetryNames.NETWORK_TRANSPORT_UDP : NetTillerTelemetryNames.NETWORK_TRANSPORT_TCP;
#pragma warning restore GBNP0003

	/// <summary>Bounds the name of a typed operation.</summary>
	/// <param name="name">The name, or <see langword="null"/>.</param>
	/// <returns><paramref name="name"/> when it has the grammar of an operation name, otherwise <see cref="NetTillerTelemetryNames.VALUE_OTHER"/>.</returns>
	internal static string OperationName(string? name) => OperationNames.IsValid(name) ? name : NetTillerTelemetryNames.VALUE_OTHER;
}
