// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Maps the errors of a reply (RFC 6241 appendix A) to the failures of the library. A message holds the tags that the appendix names and no other text of the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetConfErrorMapper
{
	private const int MAX_SHOWN_TAGS = 8;

	// The order of the kinds when a reply holds several errors: the lowest wins.
	private const int OUTCOME_UNKNOWN = 0;

	private const int NOT_AUTHORIZED = 1;

	private const int BUSY = 2;

	private const int REJECTED = 3;

	private const int UNSUPPORTED = 4;

	private const int TOO_BIG = 5;

	private const int PROTOCOL = 6;

	private static readonly FrozenDictionary<string, int> _kinds = new Dictionary<string, int>(StringComparer.Ordinal)
	{
		["rollback-failed"] = OUTCOME_UNKNOWN,
		["partial-operation"] = OUTCOME_UNKNOWN,
		["access-denied"] = NOT_AUTHORIZED,
		["in-use"] = BUSY,
		["lock-denied"] = BUSY,
		["resource-denied"] = BUSY,
		["invalid-value"] = REJECTED,
		["bad-element"] = REJECTED,
		["unknown-element"] = REJECTED,
		["unknown-namespace"] = REJECTED,
		["bad-attribute"] = REJECTED,
		["unknown-attribute"] = REJECTED,
		["missing-attribute"] = REJECTED,
		["missing-element"] = REJECTED,
		["data-exists"] = REJECTED,
		["data-missing"] = REJECTED,
		["operation-failed"] = REJECTED,
		["malformed-message"] = REJECTED,
		["operation-not-supported"] = UNSUPPORTED,
		["too-big"] = TOO_BIG,
	}.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>Makes the failure of a reply with at least one error.</summary>
	/// <param name="errors">The errors and warnings of the reply.</param>
	/// <param name="what">The operation, in words of the package.</param>
	/// <param name="mayHaveApplied">Whether the operation may have applied a part before the error.</param>
	/// <returns>The failure, which holds <paramref name="errors"/>.</returns>
	internal static NetTillerException Map(IReadOnlyList<NetConfRpcError> errors, string what, bool mayHaveApplied = false)
	{
		NetConfRpcError[] failed = [.. errors.Where(static error => error.Severity == NetConfErrorSeverity.Error)];
		int kind = failed.Length == 0 ? PROTOCOL : failed.Min(static error => KindOf(error.Tag));
		string tags = string.Join(", ", failed.Take(MAX_SHOWN_TAGS).Select(static error => error.Tag is { } tag && _kinds.ContainsKey(tag) ? tag : "unknown"));
		string message = $"The NETCONF server refused the {what} ({tags}).";

		NetTillerException failure = kind switch
		{
			OUTCOME_UNKNOWN => new DeviceCommitOutcomeUnknownException(message),
			NOT_AUTHORIZED => new DeviceAuthorizationException(message) { DeviceStateImpact = Impact(mayHaveApplied) },
			BUSY => new DeviceBusyException(message) { IsRetriable = !mayHaveApplied, DeviceStateImpact = Impact(mayHaveApplied) },
			REJECTED => new DeviceConfigException(message) { DeviceStateImpact = Impact(mayHaveApplied) },
			UNSUPPORTED => new DeviceUnsupportedException(message) { DeviceStateImpact = Impact(mayHaveApplied) },
			TOO_BIG => new DeviceOutputLimitExceededException(message) { DeviceStateImpact = Impact(mayHaveApplied) },
			_ => new DeviceProtocolException(message) { DeviceStateImpact = Impact(mayHaveApplied) },
		};

		NetConfExceptionExtensions.Keep(failure, errors);
		return failure;
	}

	private static int KindOf(string? tag) => tag is not null && _kinds.TryGetValue(tag, out int kind) ? kind : PROTOCOL;

	private static DeviceStateImpact Impact(bool mayHaveApplied) => mayHaveApplied ? DeviceStateImpact.Unknown : DeviceStateImpact.None;
}
