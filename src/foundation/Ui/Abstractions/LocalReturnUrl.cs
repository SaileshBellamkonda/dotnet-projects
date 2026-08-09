// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Decides whether a return address taken from a request stays inside the application, so that sign-in and sign-out
/// cannot be used to send a user to another site.
/// </summary>
/// <remarks>
/// <para>
/// An address is accepted only when it is a path that starts with one slash. Addresses with a scheme or a host,
/// relative references, paths that a browser reads as a host (<c>//host</c>, <c>/\host</c>) and paths that become one
/// of these after percent-decoding, once or several times, are rejected. So are paths with control characters, which
/// browsers drop while they parse an address.
/// </para>
/// <para>
/// Percent-encoded characters further down a path stay allowed, for example an encoded slash inside one segment.
/// </para>
/// </remarks>
public static class LocalReturnUrl
{
	/// <summary>
	/// How often an address may be percent-decoded before it is rejected as deliberately obscured.
	/// </summary>
	private const int MAXIMUM_DECODING_PASSES = 4;

	/// <summary>
	/// Determines whether an address is a path of this application.
	/// </summary>
	/// <param name="returnUrl">The address to check, as received.</param>
	/// <returns><see langword="true"/> when redirecting to <paramref name="returnUrl"/> cannot leave the application's origin.</returns>
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The value is untrusted text; parsing it into a System.Uri first would normalize away what has to be checked.")]
	public static bool IsLocal([NotNullWhen(true)] string? returnUrl)
	{
		if (string.IsNullOrEmpty(returnUrl) || returnUrl.Any(char.IsControl))
		{
			return false;
		}

		string current = returnUrl;

		for (int pass = 0; pass < MAXIMUM_DECODING_PASSES; pass++)
		{
			if (!IsLocalPath(current))
			{
				return false;
			}

			string decoded = Uri.UnescapeDataString(current);

			if (string.Equals(decoded, current, StringComparison.Ordinal))
			{
				return true;
			}

			current = decoded;
		}

		return false;
	}

	/// <summary>
	/// Returns an address when it is a path of this application, and a fallback otherwise.
	/// </summary>
	/// <param name="returnUrl">The address to check, as received.</param>
	/// <param name="fallback">The address to use instead; the application's own choice, so it is not checked.</param>
	/// <returns><paramref name="returnUrl"/> unchanged when <see cref="IsLocal"/> accepts it, otherwise <paramref name="fallback"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="fallback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An application that runs under a path base passes that base as <paramref name="fallback"/>.
	/// </remarks>
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The value is untrusted text; parsing it into a System.Uri first would normalize away what has to be checked.")]
	public static string Normalize(string? returnUrl, string fallback = "/")
	{
		ArgumentNullException.ThrowIfNull(fallback);

		return IsLocal(returnUrl) ? returnUrl : fallback;
	}

	/// <summary>
	/// Checks one decoding of an address: it starts with a single slash and its path holds no control character.
	/// </summary>
	private static bool IsLocalPath(string value)
	{
		// The second pattern does not look at the first character: the first one has already
		// taken every address that does not start with a slash.
		if (value is not ['/', ..] or [_, '/' or '\\', ..])
		{
			return false;
		}

		int end = value.AsSpan().IndexOfAny('?', '#');
		ReadOnlySpan<char> path = end < 0 ? value : value.AsSpan(0, end);

		foreach (char character in path)
		{
			if (char.IsControl(character))
			{
				return false;
			}
		}

		return true;
	}
}
