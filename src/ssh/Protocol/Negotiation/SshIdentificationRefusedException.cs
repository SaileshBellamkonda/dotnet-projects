// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// An <see cref="ISshIdentificationExtension"/> did not accept the identification line of the peer.
/// </summary>
/// <remarks>
/// <para>
/// It is told apart from an extension that failed, so that a server can count it against the peer.
/// </para>
/// <para>
/// Specification: draft-gutmann-ssh-preauth-06 sections 3 and 7.
/// </para>
/// </remarks>
[Experimental("GBSSH010", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/draft-extensions.html")]
public class SshIdentificationRefusedException : SshDisconnectedException
{
	/// <summary>Initializes a new instance of the <see cref="SshIdentificationRefusedException"/> class.</summary>
	public SshIdentificationRefusedException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshIdentificationRefusedException"/> class.</summary>
	/// <param name="message">What happened.</param>
	public SshIdentificationRefusedException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshIdentificationRefusedException"/> class.</summary>
	/// <param name="message">What happened.</param>
	/// <param name="innerException">What caused it.</param>
	public SshIdentificationRefusedException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}
}
