// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenario that measures what a session costs on the fake clock.</content>
public static partial class DriverContractScenarios
{
	private static async Task SetupAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.SetupSamples.Count > 0, "The harness supplies no scripted device, so the cost of a session cannot be measured.");

		foreach (DriverSetupSample sample in harness.SetupSamples)
		{
			await MeasureAsync(harness, sample, cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the transport and disposes it, also when the open fails.")]
	private static async Task MeasureAsync(IDriverContractHarness harness, DriverSetupSample sample, CancellationToken cancellationToken)
	{
		ManualTimeProvider clock = new();
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = sample.DeviceType,
			Username = "netops",
			Password = sample.Password,
			PrivilegedModeSecret = sample.PrivilegedModeSecret,
			TimeProvider = clock,
			ReadTimeout = TimeSpan.FromSeconds(10),
			ConfigReadTimeout = TimeSpan.FromSeconds(15),
			DriverRegistry = harness.Registry,

			// The scripted device stands in for the protocol that the sample describes: the session logs in as the descriptor says, with a dialog in the session or in the transport.
			Transport = sample.Protocol,
		};
		DriverSetupBudget budget = sample.Budget;

		DeviceSession session = await OpenSessionAsync(sample, options, clock, cancellationToken).ConfigureAwait(false);
		TimeSpan opened = clock.Elapsed;
		_ = await session.SendCommandAsync(sample.Command, null, cancellationToken).ConfigureAwait(false);
		TimeSpan commanded = clock.Elapsed;
		TimeSpan entered = commanded;
		TimeSpan left = commanded;
		if (sample.HasConfigMode)
		{
			_ = await session.EnterConfigModeAsync(null, cancellationToken).ConfigureAwait(false);
			entered = clock.Elapsed;
			_ = await session.ExitConfigModeAsync(cancellationToken).ConfigureAwait(false);
			left = clock.Elapsed;
		}

		await session.DisposeAsync().ConfigureAwait(false);
		TimeSpan closed = clock.Elapsed;

		string type = $"{sample.DeviceType} over {sample.Protocol.Key}";
		ContractCheck.True(opened <= budget.Open, $"{type}: opening cost {Ms(opened)} ms, the budget is {Ms(budget.Open)} ms.");
		ContractCheck.True(commanded - opened <= budget.Command, $"{type}: the first command cost {Ms(commanded - opened)} ms, the budget is {Ms(budget.Command)} ms.");
		ContractCheck.True(entered - commanded <= budget.EnterConfigMode, $"{type}: entering the configuration mode cost {Ms(entered - commanded)} ms, the budget is {Ms(budget.EnterConfigMode)} ms.");
		ContractCheck.True(left - entered <= budget.LeaveConfigMode, $"{type}: leaving the configuration mode cost {Ms(left - entered)} ms, the budget is {Ms(budget.LeaveConfigMode)} ms.");
		ContractCheck.True(closed - left <= budget.Close, $"{type}: closing cost {Ms(closed - left)} ms, the budget is {Ms(budget.Close)} ms.");
	}

	private static async Task<DeviceSession> OpenSessionAsync(DriverSetupSample sample, DeviceConnectionOptions options, ManualTimeProvider clock, CancellationToken cancellationToken)
	{
		IDeviceTransport transport = sample.OpenDevice(clock);
		try
		{
			return await DeviceSession.CreateAsync(transport, options, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException and not ContractViolationException)
		{
			throw ContractCheck.Fail($"{sample.DeviceType}: opening the session over the scripted device failed with {ex.GetType().Name}");
		}
	}

	private static string Ms(TimeSpan time) => time.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture);
}
