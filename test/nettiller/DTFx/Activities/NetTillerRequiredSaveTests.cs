// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests, against the library itself and scripted devices, of a configuration send that must be followed by a save: where a commit is what persists and there is no save command, it is refused before its first line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerRequiredSaveTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.DTFx.Activities.Tests";

	private const int TIMEOUT_MILLISECONDS = 60_000;

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	private readonly List<ScriptedDeviceTransport> _transports = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	/// <summary>
	/// Verifies the refusal on IOS-XR, Junos and PAN-OS: no configuration mode is entered, no line and no commit is written, and the failure says that the device was not touched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_WhenARequiredSaveCannotFollow_IsRefusedBeforeAnyLine(string deviceType)
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For(deviceType);
		ScriptedDevice device = scenario.Create();
		NetTillerConfigActivities configs = Build(deviceType, device);
		DeviceConfigRequestV2 request = new(scenario.Config!.Lines) { Options = DeviceConfigOptions.CommitAfter, RequireSaveSupport = true };

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => configs.SendConfigV2Async(request).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("no save command", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsRollbackAttempted(failure));
		Assert.Empty(device.Applied);
		Assert.Empty(device.Commits);
		Assert.DoesNotContain(
			_transports.SelectMany(static transport => transport.Writes),
			write => write.StartsWith("configure", StringComparison.Ordinal) || write.StartsWith("commit", StringComparison.Ordinal) || scenario.Config.Lines.Contains(write.TrimEnd('\r', '\n')));
	}

	/// <summary>
	/// Verifies that the requirement of a save changes nothing else: a send without it commits on IOS-XR, and a send with it commits where the platform can save.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="required">Whether the send requires that a save can follow.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[InlineData("cisco_xr", false)]
	[InlineData("vyos", true)]
	public async Task SendConfigV2Async_WhereTheSaveCanFollowOrIsNotRequired_Commits(string deviceType, bool required)
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For(deviceType);
		ScriptedDevice device = scenario.Create();
		NetTillerConfigActivities configs = Build(deviceType, device);

		// Act
		DeviceConfigResultV2 result = await configs.SendConfigV2Async(new DeviceConfigRequestV2(scenario.Config!.Lines) { Options = DeviceConfigOptions.CommitAfter, RequireSaveSupport = required }).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.NotEmpty(device.Commits);
		Assert.NotEmpty(device.Running);
		Assert.Equal(0, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a send that its guard skips writes nothing and is therefore not refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigV2Async_WhenTheGuardSkips_IsNotRefused()
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For("cisco_xr");
		ScriptedDevice device = scenario.Create();
		NetTillerConfigActivities configs = Build("cisco_xr", device);
		DeviceConfigRequestV2 request = new(scenario.Config!.Lines)
		{
			Options = DeviceConfigOptions.CommitAfter,
			RequireSaveSupport = true,
			Guard = new DeviceConfigGuardV2(scenario.ShowCommand, SkipIfMatches: scenario.ShowExpected),
		};

		// Act
		DeviceConfigResultV2 result = await configs.SendConfigV2Async(request).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Skipped);
		Assert.Empty(device.Commits);
	}

	private NetTillerConfigActivities Build(string deviceType, ScriptedDevice device)
	{
		NetTillerOptions core = TestHarness.CoreOptions(
			options =>
			{
				options.DeviceType = deviceType;
				options.PrivilegedModeSecret = null;
				options.MaxConcurrentSessionsPerDevice = 1;
				options.SessionAcquireTimeout = TimeSpan.Zero;
			});
		Factory factory = new(() =>
		{
			ScriptedDeviceTransport transport = device.Attach(_time);
			_transports.Add(transport);
			return transport;
		});
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IOptions<NetTillerOptions>>(Options.Create(core));
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), factory);
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		return new NetTillerConfigActivities(client, new SessionDeviceRunner(client), TestHarness.Executor(coreOptions: core));
	}

	private sealed class Factory(Func<ScriptedDeviceTransport> attach) : IDeviceTransportFactory
	{
		public string Name => TestProtocols.SSH;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult<IDeviceTransport>(attach());
	}
}
