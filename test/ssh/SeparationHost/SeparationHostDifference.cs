// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Features;

/// <summary>Makes the names of the network process differ from those of the monitor.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SeparationHostDifference
{
	private const string OWNER = "test";

	/// <summary>Adds a subsystem the monitor does not have.</summary>
	/// <param name="builder">The server.</param>
	public static void Apply(ISshServerBuilder builder) =>
		builder.ConfigureChannels(static channels => channels.AddSubsystem(OWNER, new ExtraSubsystem()));

	private sealed class ExtraSubsystem : ISshSubsystem
	{
		public string Name => "separation-extra";

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}
}
