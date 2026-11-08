// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A NetTiller client built the way a consumer builds it, with the SSH transport package added, pointed at the real SSH server of the T2 tests with its host key pinned.
/// </summary>
internal sealed class TargetClient : IDisposable
{
	private readonly ServiceProvider _provider;

	private TargetClient(ServiceProvider provider, SshTarget target)
	{
		_provider = provider;
		Target = target;
		Client = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>Gets the client under test.</summary>
	public INetTillerClient Client { get; }

	/// <summary>Gets the server the client is pinned to.</summary>
	public SshTarget Target { get; }

	/// <summary>Gets the NetTiller target that addresses the server.</summary>
	public DeviceTarget DeviceTarget => Target.ToDeviceTarget();

	/// <summary>Creates a client for the server.</summary>
	/// <param name="target">The server.</param>
	/// <param name="configure">Further option changes, applied after the server's login.</param>
	/// <param name="configureBuilder">Changes to the NetTiller builder (bundled templates, driver customization).</param>
	/// <param name="configureSsh">Further changes to the options of the SSH transport, applied after the Strict pin of the server.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static TargetClient Create(SshTarget target, Action<NetTillerOptions>? configure = null, Action<INetTillerBuilder>? configureBuilder = null, Action<SshOptions>? configureSsh = null)
	{
		ArgumentNullException.ThrowIfNull(target);

		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(options =>
		{
			target.Apply(options);
			configure?.Invoke(options);
		});
		_ = builder.UseSshProtocol(ssh =>
		{
			target.ApplySsh(ssh);
			configureSsh?.Invoke(ssh);
		});
		configureBuilder?.Invoke(builder);
		return new TargetClient(services.BuildServiceProvider(), target);
	}

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
