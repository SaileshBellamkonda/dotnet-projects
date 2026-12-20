// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Maps an answer with an error status to a failure of Core. The status decides (RFC 8040 section 7); the error tags only tell apart what one status stands for.
/// </summary>
/// <remarks>
/// A 4xx is a request that the device refused, so nothing of it was applied. Every other status leaves the impact to the type of the failure and to Core, which takes the state for unknown
/// once a write was sent. The message holds the status, the tags and the node names of the paths, never a text of the device.
/// </remarks>
internal static partial class RestConfErrorMapper
{
	private const int MAX_SHOWN_PATH = 256;

	/// <summary>Creates the failure of an answer.</summary>
	/// <param name="answer">The answer, whose status is not a success of the call.</param>
	/// <param name="what">What was answered, for the message.</param>
	/// <param name="mask">What masks the secrets of the call, or <see langword="null"/> to leave the body unread.</param>
	/// <param name="setup">Whether the request is one that the client makes on its own, which holds no configuration that a device could reject.</param>
	/// <param name="advice">What the message says after the status, or <see langword="null"/>.</param>
	/// <param name="statusTags">The tags of a <c>yang-patch-status</c>, which stand in where there is no <c>errors</c> body.</param>
	/// <returns>The exception, which holds the errors of the answer.</returns>
	internal static NetTillerException Map(
		RestConfMessage answer, string what, Func<string, string>? mask = null, bool setup = false, string? advice = null, IEnumerable<string>? statusTags = null)
	{
		IReadOnlyList<RestConfError> errors = mask is null ? [] : RestConfErrorBody.Parse(answer, mask);
		(string Tag, string? Path)[] reported = errors.Count > 0
			? [.. errors.Select(static error => (error.Tag, Shown(error.Path)))]
			: [.. (statusTags ?? []).Select(static tag => (tag, (string?)null))];
		string summary = reported.Length == 0
			? string.Empty
			: $" ({string.Join(", ", reported.Take(RestConfErrorBody.MAX_ERRORS).Select(static error => error.Path is null ? error.Tag : $"{error.Tag} at {error.Path}"))})";
		string message = string.Create(CultureInfo.InvariantCulture, $"The device answered the {what} with status {answer.StatusCode}{summary}{advice ?? "."}");

		string[] tags = [.. reported.Select(static error => error.Tag)];
		NetTillerException failure = answer.StatusCode is >= 400 and < 500
			? Refused(answer.StatusCode, tags, message, setup)
			: Failed(answer.StatusCode, message);
		RestConfExceptionExtensions.Keep(failure, errors);
		return failure;
	}

	// The device refused the request, so nothing was applied. It is said, since Core takes a failure after a write for unknown where none is.
	private static NetTillerException Refused(int status, string[] tags, string message, bool setup)
	{
		const DeviceStateImpact NONE = DeviceStateImpact.None;
		return status switch
		{
			401 => new DeviceAuthenticationException(message) { IsDeviceRefusal = true, DeviceStateImpact = NONE },
			403 => new DeviceAuthorizationException(message) { DeviceStateImpact = NONE },

			// RFC 8040 section 7: too-big is 413 for a request and 400 for a response.
			413 => new DeviceOutputLimitExceededException(message) { DeviceStateImpact = NONE },
			400 when tags.Contains("too-big") => new DeviceOutputLimitExceededException(message) { DeviceStateImpact = NONE },

			// Busy only when every error is: an error that a retry does not clear is the more severe one.
			409 when tags.Length > 0 && tags.All(static tag => tag is "in-use" or "lock-denied") => new DeviceBusyException(message) { DeviceStateImpact = NONE },
			429 => new DeviceBusyException(message) { DeviceStateImpact = NONE },
			405 or 406 or 415 => new DeviceUnsupportedException(message) { DeviceStateImpact = NONE },
			400 or 404 or 409 or 412 or 422 when !setup => new DeviceConfigException(message) { DeviceStateImpact = NONE },
			_ => new DeviceProtocolException(message) { DeviceStateImpact = NONE },
		};
	}

	private static NetTillerException Failed(int status, string message) => status switch
	{
		501 => new DeviceUnsupportedException(message),
		503 => new DeviceBusyException(message),
		>= 500 => new NetTillerException(message),

		// A redirect is never followed, and a success that the call does not expect says nothing that can be trusted.
		_ => new DeviceProtocolException(message),
	};

	// A path can hold key values, and a device can send any text in its place: only one that is node names once the predicates are taken out is shown.
	private static string? Shown(string? path)
	{
		if (path is null)
		{
			return null;
		}

		string names = Predicate().Replace(path, string.Empty);
		return names.Length <= MAX_SHOWN_PATH && NodePath().IsMatch(names) ? names : null;
	}

	[GeneratedRegex("""\[(?:[^\]'"]|'[^']*'|"[^"]*")*\]""", RegexOptions.CultureInvariant)]
	private static partial Regex Predicate();

	[GeneratedRegex(@"^(?:/[A-Za-z_][A-Za-z0-9_.\-]*(?::[A-Za-z_][A-Za-z0-9_.\-]*)?)+\z", RegexOptions.CultureInvariant)]
	private static partial Regex NodePath();
}
