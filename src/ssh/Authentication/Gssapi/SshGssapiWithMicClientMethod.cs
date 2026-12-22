// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The <c>gssapi-with-mic</c> method of a client.
/// </summary>
/// <remarks>
/// <para>
/// One instance sends one request, which lists its mechanisms in preference order. To rank another method between two
/// mechanisms, give each its own instance.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 3.1 to 3.9, 7.1 to 7.3.
/// </para>
/// </remarks>
public sealed class SshGssapiWithMicClientMethod : ISshClientAuthenticationMethod
{
	/// <summary>The name of the method.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string METHOD_NAME = "gssapi-with-mic";

	/// <summary>Initializes a new instance of the <see cref="SshGssapiWithMicClientMethod"/> class.</summary>
	/// <param name="mechanisms">The mechanisms, the preferred one first; at least one.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="mechanisms"/> is empty.</exception>
	public SshGssapiWithMicClientMethod(IReadOnlyList<ISshGssMechanism> mechanisms, SshGssapiClientOptions? options = null) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name => METHOD_NAME;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
