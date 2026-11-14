// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The connection check the shared target fixture of <c>NetTiller.TestKit</c> makes before it hands a server to a test, built on the SSH transport itself.
/// </summary>
/// <remarks>The fixture's own default goes through the client of the core, which does not use this package yet; the package is proven on its own, so the check must not depend on it.</remarks>
internal static class OpenSshProbe
{
	/// <summary>Connects to the server with its pinned key and its password, and closes the connection again.</summary>
	/// <param name="target">The server.</param>
	/// <param name="cancellationToken">A token that abandons the attempt.</param>
	/// <returns>The outcome: connected with the key the server presented, or the kind and message of the failure.</returns>
	internal static async Task<DeviceProbeResult> ProbeAsync(SshTarget target, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(target);

		SshOptions options = SshHarness.Pinned(target.Host, target.Port, target.HostKeyFingerprintSha256);
		DeviceTransportRequest request = SshHarness.Request(target.Host, target.Port, target.User, target.Password, connectionTimeout: TimeSpan.FromSeconds(10), closeTimeout: TimeSpan.FromSeconds(5));
		long start = Stopwatch.GetTimestamp();

		try
		{
			await using IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(request, cancellationToken);
			return new DeviceProbeResult
			{
				Connected = true,
				Host = target.Host,
				Port = target.Port,
				DeviceType = target.DeviceType,
				HostKeyFingerprintSha256 = ((SshShellTransport)transport).Details.HostKeyFingerprintSha256,
				Duration = Stopwatch.GetElapsedTime(start),
			};
		}
		catch (NetTillerException ex)
		{
			return new DeviceProbeResult
			{
				Connected = false,
				Host = target.Host,
				Port = target.Port,
				DeviceType = target.DeviceType,
				Error = ex.Message,
				ErrorKind = ex.GetType().Name,
				Duration = Stopwatch.GetElapsedTime(start),
			};
		}
	}
}
