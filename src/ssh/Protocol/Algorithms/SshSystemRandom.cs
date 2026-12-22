// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>Random bytes from the random number generator of the operating system.</summary>
/// <remarks>Specification: RFC 4251 section 9.1.</remarks>
public sealed class SshSystemRandom : ISshRandom
{
	/// <inheritdoc />
	public void Fill(Span<byte> destination) => throw new NotImplementedException();
}
