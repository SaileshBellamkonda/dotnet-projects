// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests, over a real client and a scripted device, of what <c>Config/Send</c> writes after the device refuses the commit of a push that has rollback lines.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusedCommitRollbackTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Workflow.Steps.Tests";

	private readonly ManualTimeProvider _time = new();

	private readonly List<ScriptedDeviceTransport> _transports = [];

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	/// <summary>
	/// Verifies on the platforms whose candidate belongs to the session that the refused lines are gone with the configuration mode, so the step reports that the device holds none of them and writes no rollback line, which
	/// would otherwise undo configuration that was never added.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="line">The line of the push.</param>
	/// <param name="rollback">The rollback line of the request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("cisco_xr", "description uplink", "no description uplink")]
	[InlineData("vyos", "set system host-name other", "delete system host-name")]
	[InlineData("nokia_srl", "set / system information location lab", "delete / system information location")]
	[InlineData("huawei_vrpv8", "description uplink", "undo description")]
	public async Task SendConfigV2Async_WhenACandidateOfTheSessionRefusesTheCommit_WritesNoRollbackLine(string deviceType, string line, string rollback)
	{
		// Arrange
		(Func<ScriptedDeviceTransport> attach, Func<IReadOnlyList<string>> running) = RefusingDevice(deviceType);
		NetTillerConfigSteps steps = Build(deviceType, attach);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2([line]) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = [rollback] }, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.Committed);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, result.Rollback);
		Assert.DoesNotContain(Written(), write => write.Contains(rollback, StringComparison.Ordinal));
		_ = Assert.Single(Written(), static write => write.StartsWith("commit", StringComparison.Ordinal));
		Assert.DoesNotContain(line, running());
	}

	/// <summary>
	/// Verifies the other side on a shared candidate, where the refused lines would stay pending: Core discards the clean candidate itself, so the step writes no rollback line and sends no second commit, and the failure
	/// reports that the device holds none of the lines.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_WhenASharedCandidateRefusesTheCommit_DiscardsTheCandidateAndWritesNoRollbackLine()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		NetTillerConfigSteps steps = Build("juniper_junos", () => device.Attach(_time));

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(
			new DeviceConfigRequestV2(["set system ntp server 10.0.0.1"]) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = ["delete system ntp server 10.0.0.1"] }, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, result.Rollback);
		Assert.DoesNotContain(Written(), static write => write.StartsWith("delete system ntp server", StringComparison.Ordinal));
		_ = Assert.Single(Written(), static write => write.StartsWith("commit", StringComparison.Ordinal));
		Assert.Empty(device.Running);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Pending);
		Assert.NotEmpty(device.Rollbacks);
	}

	/// <summary>
	/// Verifies that a shared candidate that already held changes before the push is not discarded (it would delete what the push did not add), so the refused lines stay pending next to them: the step writes no rollback line and
	/// no second commit, and reports the outcome as unknown.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_WhenASharedCandidateThatWasNotCleanRefusesTheCommit_WritesNoRollbackLineAndLeavesTheLinesPending()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		device.SeedPending("set system host-name other");
		NetTillerConfigSteps steps = Build("juniper_junos", () => device.Attach(_time));

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(
			new DeviceConfigRequestV2(["set system ntp server 10.0.0.1"]) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = ["delete system ntp server 10.0.0.1"] }, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, result.Rollback);
		Assert.DoesNotContain(Written(), static write => write.StartsWith("delete system ntp server", StringComparison.Ordinal));
		_ = Assert.Single(Written(), static write => write.StartsWith("commit", StringComparison.Ordinal));
		Assert.Empty(device.Running);
		Assert.Empty(device.Rollbacks);
		Assert.Contains("set system ntp server 10.0.0.1", device.Pending);
		Assert.Contains("set system host-name other", device.Pending);
	}

	private (Func<ScriptedDeviceTransport> Attach, Func<IReadOnlyList<string>> Running) RefusingDevice(string deviceType)
	{
		switch (deviceType)
		{
			case "cisco_xr":
				XrScript xr = new("router") { FailCommits = true };
				return (() => xr.Attach(_time), () => xr.Running);
			case "vyos":
				VyosScript vyos = new() { FailCommits = true };
				return (() => vyos.Attach(_time), () => vyos.Running);
			case "nokia_srl":
				NokiaSrlScript srl = new() { FailCommits = true };
				return (() => srl.Attach(_time), () => srl.Running);
			default:
				HuaweiScript huawei = new(vrpv8: true) { FailCommits = true };
				return (() => huawei.Attach(_time), () => huawei.Running);
		}
	}

	private NetTillerConfigSteps Build(string deviceType, Func<ScriptedDeviceTransport> attach)
	{
		NetTillerOptions core = TestHarness.CoreOptions(options =>
		{
			options.DeviceType = deviceType;
			options.PrivilegedModeSecret = null;
		});
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IOptions<NetTillerOptions>>(Options.Create(core));
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), new ScriptedFactory(attach, _transports));
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		return new NetTillerConfigSteps(client, new SessionDeviceRunner(client), TestHarness.Executor(coreOptions: core));
	}

	private IEnumerable<string> Written() => _transports.SelectMany(static transport => transport.Writes);

	private sealed class ScriptedFactory(Func<ScriptedDeviceTransport> attach, List<ScriptedDeviceTransport> transports) : IDeviceTransportFactory
	{
		public string Name => TestProtocols.SSH;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ScriptedDeviceTransport transport = attach();
			transports.Add(transport);
			return ValueTask.FromResult<IDeviceTransport>(transport);
		}
	}
}
