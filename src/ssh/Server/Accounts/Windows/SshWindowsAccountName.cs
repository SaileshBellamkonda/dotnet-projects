// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The forms in which a client may name a Windows account.</summary>
/// <remarks>
/// <para>
/// <c>name</c> and <c>.\name</c> are accounts of this computer, <c>DOMAIN\name</c> is that of the domain, or of this
/// computer when the domain is its name, and <c>name@domain</c> is a user principal name of a domain. A name without a
/// domain is never looked for in a domain
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/secauthn/user-name-formats">user name formats</see>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed record SshWindowsAccountName(string User, string? Domain, bool Principal)
{
	// A user principal name has at most 1024 characters, and nothing near that is a real one.
	private const int LONGEST = 320;

	// The characters a user name cannot have (NetUserAdd), and those that separate the parts.
	private static readonly SearchValues<char> Forbidden = SearchValues.Create("\"/\\[]:;|=,+*?<>@");

	/// <summary>Gets a value indicating whether the name asks for an account of this computer whatever it is called.</summary>
	/// <value><see langword="true"/> for a bare name and for <c>.\name</c>.</value>
	public bool IsBare => !Principal && Domain is null;

	/// <summary>Takes a name a client sent apart.</summary>
	/// <param name="name">The name.</param>
	/// <returns>Its parts, or <see langword="null"/> when it cannot be the name of an account.</returns>
	public static SshWindowsAccountName? Parse(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (name.Length is 0 or > LONGEST)
		{
			return null;
		}

		foreach (char character in name)
		{
			if (char.IsControl(character))
			{
				return null;
			}
		}

		int separator = name.IndexOf('\\', StringComparison.Ordinal);

		if (separator >= 0)
		{
			string domain = name[..separator];
			string user = name[(separator + 1)..];

			return !IsPart(user) ? null
				: domain == "." ? new(user, Domain: null, Principal: false)
				: IsPart(domain) ? new(user, domain, Principal: false)
				: null;
		}

		int at = name.LastIndexOf('@');

		if (at >= 0)
		{
			return IsPart(name[..at]) && IsPart(name[(at + 1)..]) ? new(name[..at], name[(at + 1)..], Principal: true) : null;
		}

		return IsPart(name) ? new(name, Domain: null, Principal: false) : null;
	}

	// The system drops dots and spaces at the ends of names, which would give one account several names.
	private static bool IsPart(string part) =>
		part.Length > 0
		&& part.AsSpan().IndexOfAny(Forbidden) < 0
		&& part[0] is not (' ' or '.')
		&& part[^1] is not (' ' or '.');
}
