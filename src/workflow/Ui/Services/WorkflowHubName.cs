// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>Says which names a task hub may have in an address.</summary>
/// <remarks>
/// <para>
/// A hub name is a path segment of the address and a segment of the API's own addresses, so a name that a client could read
/// as a path (<c>.</c>, <c>..</c>, a separator) is refused before any address or call is built from it.
/// </para>
/// </remarks>
internal static class WorkflowHubName
{
	/// <summary>The longest name accepted, in characters.</summary>
	public const int MAXIMUM_LENGTH = 255;

	/// <summary>Gets whether a name can be a task hub in an address.</summary>
	/// <param name="name">The name as the router decodes it, not as it stands escaped in the address.</param>
	/// <returns>
	/// <see langword="true"/> for 1 to 255 characters that are not <c>.</c> or <c>..</c> and hold no <c>/</c>, no <c>\</c>
	/// and no control character.
	/// </returns>
	public static bool IsValid([NotNullWhen(true)] string? name)
		=> name is { Length: > 0 and <= MAXIMUM_LENGTH }
			&& name is not ("." or "..")
			&& !name.Any(static character => character is '/' or '\\' || char.IsControl(character));
}
