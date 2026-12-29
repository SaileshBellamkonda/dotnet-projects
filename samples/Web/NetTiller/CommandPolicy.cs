// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Web.NetTiller;

/// <summary>
/// The sample's guard in front of <c>POST /devices/{host}/show</c>: read-only commands only, one line, no shell operators.
/// </summary>
/// <remarks>
/// This is demo policy, not a security boundary: real deployments put authentication and authorization in front of the API
/// and give the device account only the privileges the API needs. A prefix match cannot tell a read from a change by itself
/// (a bare <c>ip </c> would also let <c>ip link set</c> and <c>ip netns exec</c> through), so a prefix has to name the read verb too.
/// </remarks>
internal static class CommandPolicy
{
	private const int MAX_COMMAND_LENGTH = 256;

	private static readonly SearchValues<char> ForbiddenCharacters = SearchValues.Create(";&|`$<>\\\r\n\0");

	/// <summary>The start of the intent text of a NETCONF edit of the candidate; the local names of the changed top elements follow, separated by commas.</summary>
	private const string NETCONF_EDIT_PREFIX = "netconf edit-config candidate ";

	/// <summary>Checks one write intent of NETCONF, such as <c>netconf edit-config candidate interfaces</c>, against the policy.</summary>
	/// <param name="intent">The intent text of the write.</param>
	/// <param name="allowedElements">The local names of the top elements that may be edited.</param>
	/// <returns>
	/// <see langword="true"/> for an edit of the candidate whose top elements are all allowed, and for a confirmed commit, its confirmation
	/// and its cancellation; <see langword="false"/> for every other write, a commit without a confirm timeout among them.
	/// </returns>
	public static bool AllowsNetConfWrite(string intent, IEnumerable<string> allowedElements)
	{
		ArgumentNullException.ThrowIfNull(intent);
		ArgumentNullException.ThrowIfNull(allowedElements);

		// The intent holds local names only, so this cannot tell two namespaces apart, nor a merge from a delete inside an element.
		return intent.StartsWith(NETCONF_EDIT_PREFIX, StringComparison.Ordinal)
			? intent[NETCONF_EDIT_PREFIX.Length..].Split(',').All(name => allowedElements.Contains(name, StringComparer.Ordinal))
			: intent.StartsWith("netconf commit confirmed ", StringComparison.Ordinal) || intent is "netconf confirm-commit" or "netconf cancel-commit";
	}

	/// <summary>Checks a command against the policy.</summary>
	/// <param name="command">The requested command.</param>
	/// <param name="allowedPrefixes">The configured prefixes; a command must start with one of them.</param>
	/// <returns>A short reason when the command is refused; <see langword="null"/> when it is allowed.</returns>
	public static string? Refusal(string? command, IEnumerable<string> allowedPrefixes)
	{
		ArgumentNullException.ThrowIfNull(allowedPrefixes);

		if (string.IsNullOrWhiteSpace(command))
		{
			return "A command is required.";
		}

		if (command.Length > MAX_COMMAND_LENGTH)
		{
			return $"A command may be at most {MAX_COMMAND_LENGTH} characters.";
		}

		if (command.AsSpan().ContainsAny(ForbiddenCharacters))
		{
			return "The command contains a character that is not allowed (shell operators, redirection, control characters).";
		}

		return allowedPrefixes.Any(prefix => command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			? null
			: "The command does not start with one of the configured AllowedCommandPrefixes.";
	}
}
