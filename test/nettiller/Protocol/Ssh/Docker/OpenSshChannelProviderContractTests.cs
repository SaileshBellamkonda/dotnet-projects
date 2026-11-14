// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;
using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The channel provider contract, run against the SSH package and a real OpenSSH server: what the in-process server cannot say (separate standard error, the exit signal of a real shell, the
/// slots of a real server that counts a channel until its command has ended).
/// </summary>
/// <param name="fixture">The container of the Docker tier.</param>
[Trait("Category", "Docker")]
[Collection(OpenSshCollection.NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class OpenSshChannelProviderContractTests(OpenSshLabFixture fixture) : SshChannelProviderContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override async ValueTask<ISshChannelProviderContractHarness> CreateHarnessAsync() => new OpenSshChannelProviderContractHarness(await fixture.RequireAsync());
}

/// <summary>
/// Opens the connection of a scenario to the OpenSSH container of the lab, through the factory of the package, with a password login and a pinned host key.
/// </summary>
/// <param name="lab">The lab of the container.</param>
internal sealed class OpenSshChannelProviderContractHarness(SshLab lab) : ISshChannelProviderContractHarness
{
	/// <inheritdoc/>
	public async ValueTask<ISshChannelProviderContractSession> OpenAsync(int maxConcurrentChannels, CancellationToken cancellationToken)
	{
		SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
		SshOptions options = endpoint.Pinned();
		options.MaxConcurrentChannels = maxConcurrentChannels;
		IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(endpoint.Request(), cancellationToken);
		return new Session((SshShellTransport)transport);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	// The commands run by the login shell of the container. A holding command ends with its standard input (which closes with the channel): a command that sleeps would go on and keep counting
	// against the session limit of the server after its channel was closed.
	private sealed class Device : ISshChannelContractDevice
	{
		public string HoldCommand => "echo started; cat";

		public string CatCommand => "cat";

		public int? ChannelRequestsSeen => null;

		public SshChannelTarget RefusedTarget { get; } = new("127.0.0.1", 1);

		public string EchoCommand(string text) => $"echo {text}";

		public string ExitCommand(int status) => string.Create(CultureInfo.InvariantCulture, $"sh -c 'exit {status}'");

		public string FloodCommand(int bytes) => string.Create(CultureInfo.InvariantCulture, $"head -c {bytes} /dev/zero");

		public string? OutputAndErrorCommand(int status) => string.Create(CultureInfo.InvariantCulture, $"sh -c 'echo out-text; echo err-text 1>&2; exit {status}'");

		public string? SignalCommand(string signal) => $"sh -c 'kill -{signal} $$'";

		public ValueTask<SshChannelTarget?> StartTcpEchoServiceAsync(CancellationToken cancellationToken) => ValueTask.FromResult<SshChannelTarget?>(null);
	}

	private sealed class Session(SshShellTransport shell) : ISshChannelProviderContractSession
	{
		public ISshChannelProvider Provider => shell.Channels;

		public ISshChannelContractDevice Device { get; } = new Device();

		public async ValueTask EndLeaseAsync(CancellationToken cancellationToken) => await shell.DisposeAsync();

		public async ValueTask DisposeAsync() => await shell.DisposeAsync();
	}
}
