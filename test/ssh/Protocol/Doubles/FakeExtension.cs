// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A protocol extension as a consumer would supply one; it announces nothing.</summary>
internal sealed class FakeExtension(string name) : ISshExtension
{
	public string Name => name;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => null;
}
