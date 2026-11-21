// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Leasing.InMemory;
using GoldBull.NetTiller.TestKit.Adapters;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The lease store contract, run against the in-memory store the way a consumer of the packages runs it: through the public surface only. The store is the one that <see cref="InMemoryLeaseStoreBuilderExtensions.UseInMemoryLeaseStore"/>
/// registers, created by the container on the <see cref="ManualTimeProvider"/> of the package that the container holds and that the scenarios advance; this project has no access to the internals of the store or of the core.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class PublicInMemoryLeaseStoreContractTests : LeaseStoreContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ILeaseStoreContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ILeaseStoreContractHarness>(new Harness());

	// The harness of the store that a container holds after the verb of the package selected it, on a manual clock that the container shares with the scenarios.
	private sealed class Harness : ILeaseStoreContractHarness
	{
		private readonly ServiceProvider _provider;

		public Harness()
		{
			ManualTimeProvider clock = new();
			ServiceCollection services = new();
			_ = services.AddSingleton<TimeProvider>(clock);
			_ = services.AddNetTillerWithDefaultDrivers().UseInMemoryLeaseStore();
			_provider = Hosts.Build(services);
			Store = _provider.GetRequiredService<IDeviceLeaseStore>();
			TimeProvider = clock;
		}

		public LeaseStoreContractCapabilities Capabilities { get; } = new() { IsSharedAcrossProcesses = false, ExpiresInRealTime = false };

		public IDeviceLeaseStore Store { get; }

		public TimeProvider TimeProvider { get; }

		public ValueTask DisposeAsync() => _provider.DisposeAsync();
	}
}
