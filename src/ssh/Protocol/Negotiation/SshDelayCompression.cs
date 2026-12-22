// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// The <c>delay-compression</c> extension, which turns a compression on once authentication has succeeded. It takes
/// effect only when both sides send it.
/// </summary>
/// <remarks>Specification: RFC 8308 section 3.2.</remarks>
public sealed class SshDelayCompression : ISshExtension
{
	/// <summary>Initializes a new instance of the <see cref="SshDelayCompression"/> class.</summary>
	/// <param name="clientToServer">The compressions for the direction from the client, the preferred one first.</param>
	/// <param name="serverToClient">The compressions for the direction from the server, the preferred one first.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when a list is empty or names a compression that has a delayed start of its own.
	/// </exception>
	public SshDelayCompression(IReadOnlyList<string> clientToServer, IReadOnlyList<string> serverToClient) =>
		throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => throw new NotImplementedException();
}
