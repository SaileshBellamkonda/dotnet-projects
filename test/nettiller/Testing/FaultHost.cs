// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Builds the hosts of the fault tests the way a consumer of the test-support package does: the in-memory device is the session protocol, the lab platform of the consumer samples serves it (and a copy of it that removes escape sequences), the clock is a manual one, and the faults are
/// put in with the verb of the package.
/// </summary>
internal static class FaultHost
{
	/// <summary>The device type of the copy of the lab platform that removes terminal escape sequences from the output.</summary>
	internal const string STRIPPING_TYPE = "lab_stripping";

	private const string OWNER = "GoldBull.NetTiller.Testing.Tests";

	/// <summary>Creates the target of a call to the lab device.</summary>
	/// <param name="deviceType">The device type of the platform that serves the call.</param>
	/// <returns>A target that names the host of the lab and the device type.</returns>
	internal static DeviceTarget Target(string deviceType = LabDriver.DEVICE_TYPE) => new(LabHost.DEVICE_HOST, DeviceType: deviceType);

	/// <summary>Builds a host whose protocol is the in-memory device and whose transports are decorated by the given callback.</summary>
	/// <param name="clock">The manual clock of the host.</param>
	/// <param name="decorate">What the host does in the decorators scope.</param>
	/// <param name="configure">Optional changes to the options of the host.</param>
	/// <param name="sessionLogDirectory">The directory for the recordings of the host, or <see langword="null"/> for none.</param>
	/// <returns>The container; the caller disposes it.</returns>
	internal static ServiceProvider Build(TimeProvider clock, Action<IDecoratorsBuilder> decorate, Action<NetTillerOptions>? configure = null, string? sessionLogDirectory = null)
	{
		(ServiceCollection services, INetTillerBuilder builder) = LabHost.Register(clock, sessionLogDirectory, configure);
		_ = builder
			.ConfigureDrivers(static drivers => drivers.Add(OWNER, new DriverDefinition("LabStripping", Stripping(), static platform => new LabDriver(platform))))
			.UseFakeDeviceProtocol()
			.ConfigureDecorators(decorate);
		return LabHost.BuildProvider(services);
	}

	/// <summary>Builds a host whose transports are put through one set of faults.</summary>
	/// <param name="clock">The manual clock of the host.</param>
	/// <param name="faults">The faults.</param>
	/// <param name="configure">Optional changes to the options of the host.</param>
	/// <returns>The container; the caller disposes it.</returns>
	internal static ServiceProvider Build(TimeProvider clock, FaultPlan faults, Action<NetTillerOptions>? configure = null) =>
		Build(clock, decorators => _ = decorators.AddFaultInjection(faults), configure);

	/// <summary>Reads the in-memory device that the host talks to.</summary>
	/// <param name="provider">The container of the host.</param>
	/// <returns>The device of the lab host.</returns>
	internal static InMemoryDevice Device(IServiceProvider provider) => provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);

	/// <summary>Runs an operation on one session and reports how it failed and whether the session still vouched for its shell when it did.</summary>
	/// <param name="provider">The container of the host.</param>
	/// <param name="operation">The operation: what it does on the session.</param>
	/// <param name="target">The target of the call, or <see langword="null"/> for the lab device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the operation to complete.</param>
	/// <returns>The failure the operation ended in, or <see langword="null"/> when it succeeded, and whether the engine could vouch for the shell of the session at that moment.</returns>
	internal static async Task<(NetTillerException? Failure, bool ShellStateKnown)> FailureOfAsync(IServiceProvider provider, Func<DeviceSession, CancellationToken, Task> operation, DeviceTarget? target, CancellationToken cancellationToken)
	{
		NetTillerException? failure = null;
		bool known = true;
		_ = await provider.GetRequiredService<INetTillerClient>().ExecuteAsync(target ?? Target(), async (session, token) =>
		{
			try
			{
				await operation(session, token);
			}
			catch (NetTillerException ex)
			{
				failure = ex;
				known = session.IsShellStateKnown;
			}

			return true;
		}, cancellationToken);
		return (failure, known);
	}

	/// <summary>Stages the lines of the lab session and writes its commit line, which is one configuration call that stays in configuration mode.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the commit was judged.</returns>
	internal static async Task StageAndCommitAsync(DeviceSession session, CancellationToken cancellationToken)
	{
		_ = await session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false }, cancellationToken);
		_ = await session.CommitAsync(cancellationToken: cancellationToken);
	}

	private static PlatformDescriptor Stripping() => LabDriver.Describe() with { Name = STRIPPING_TYPE, Terminal = new TerminalSpec { RemovesEscapeSequences = true } };
}
