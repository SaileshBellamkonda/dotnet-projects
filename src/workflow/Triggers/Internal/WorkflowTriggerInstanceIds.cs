// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>
/// The instance ids of a subscription. Every one starts with <c>msg:</c> and the name of the subscription, so that a sender
/// cannot take an entity address or an id of another source.
/// </summary>
internal static class WorkflowTriggerInstanceIds
{
	// Throws on half a surrogate pair instead of writing U+FFFD, which would give different keys one instance.
	private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Gets what every id of a subscription starts with.</summary>
	/// <param name="subscription">The name of the subscription.</param>
	/// <returns>The prefix.</returns>
	public static string Prefix(string subscription) => $"msg:{subscription}:";

	/// <summary>Gets the part of an id that stands for a message key.</summary>
	/// <param name="key">The message key.</param>
	/// <param name="hash">The SHA-256 of the key in UTF-8, as lower case hexadecimal.</param>
	/// <returns><see langword="false"/> when the key is not well-formed UTF-16.</returns>
	public static bool TryHash(string key, [NotNullWhen(true)] out string? hash)
	{
		try
		{
			hash = Convert.ToHexStringLower(SHA256.HashData(s_utf8.GetBytes(key)));
			return true;
		}
		catch (EncoderFallbackException)
		{
			hash = null;
			return false;
		}
	}
}
