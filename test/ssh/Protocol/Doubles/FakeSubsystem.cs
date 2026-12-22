// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A subsystem as a consumer would supply one.</summary>
internal sealed class FakeSubsystem(string name) : ISshSubsystem
{
	public string Name => name;

	public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}
