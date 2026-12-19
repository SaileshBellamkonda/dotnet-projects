// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="DeviceChannelProviderContractScenarios"/>: derive a test class in the test project of an <see cref="IDeviceChannelProvider"/> implementation,
/// supply its harness, and every scenario of the channel provider contract runs against that implementation as a test of the same name.
/// </summary>
/// <remarks>A scenario that the provider cannot run is reported as skipped with the reason.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class DeviceChannelProviderContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<IDeviceChannelProviderContractHarness> CreateHarnessAsync();

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Capabilities_AreStableAcrossCalls() => RunAsync(nameof(Capabilities_AreStableAcrossCalls));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_Command_ReturnsADuplexChannel() => RunAsync(nameof(Open_Command_ReturnsADuplexChannel));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_AtTheRemoteEnd_ReturnsZero() => RunAsync(nameof(Read_AtTheRemoteEnd_ReturnsZero));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task CompleteWriting_HalfCloses_AndTheReaderStillReads() => RunAsync(nameof(CompleteWriting_HalfCloses_AndTheReaderStillReads));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Cancel_DuringARead_ReturnsWithinTheBound() => RunAsync(nameof(Cancel_DuringARead_ReturnsWithinTheBound));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task MaxBufferedBytes_Exceeded_ThrowsOutputLimitExceeded() => RunAsync(nameof(MaxBufferedBytes_Exceeded_ThrowsOutputLimitExceeded));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_PastTheBudget_ThrowsDeviceBusy_BeforeTouchingTheNetwork() => RunAsync(nameof(Open_PastTheBudget_ThrowsDeviceBusy_BeforeTouchingTheNetwork));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_UnsupportedKind_ThrowsUnsupported_WithoutNetworkAccess() => RunAsync(nameof(Open_UnsupportedKind_ThrowsUnsupported_WithoutNetworkAccess));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Dispose_IsBoundedAndNeverThrows_AndFreesTheBudget() => RunAsync(nameof(Dispose_IsBoundedAndNeverThrows_AndFreesTheBudget));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ConnectionLoss_FailsReadsAndWritesWithDeviceConnection() => RunAsync(nameof(ConnectionLoss_FailsReadsAndWritesWithDeviceConnection));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Command_Exit_ReportsStatusOrSignal() => RunAsync(nameof(Command_Exit_ReportsStatusOrSignal));

	/// <summary>Runs the scenario of this name.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ErrorStream_IsPresentOnlyForCommand() => RunAsync(nameof(ErrorStream_IsPresentOnlyForCommand));

	private async Task RunAsync(string name)
	{
		ContractScenario<IDeviceChannelProviderContractHarness> scenario = DeviceChannelProviderContractScenarios.Find(name);
		await using IDeviceChannelProviderContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
