// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Protocol.Registry;

/// <summary>
/// The form of a name that SSH carries.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 6.
/// </para>
/// </remarks>
internal static class SshNames
{
	/// <summary>The length of the longest name.</summary>
	internal const int MAXIMUM = 64;

	// Printable US-ASCII without the space and without the comma that separates the names of a list.
	private static readonly SearchValues<char> _allowed = SearchValues.Create("!\"#$%&'()*+-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");

	/// <summary>Determines whether a name has the form of one.</summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="true"/> for 1 to 64 allowed characters with at most one <c>@</c> between two parts.</returns>
	public static bool IsValid(string? name)
	{
		if (string.IsNullOrEmpty(name) || name.Length > MAXIMUM || name.AsSpan().ContainsAnyExcept(_allowed))
		{
			return false;
		}

		int at = name.IndexOf('@', StringComparison.Ordinal);

		return at < 0 || (at > 0 && at < name.Length - 1 && at == name.LastIndexOf('@'));
	}
}
