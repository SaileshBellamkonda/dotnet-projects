// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// The feature-verb contract, run against <see cref="InMemoryLeaseStoreBuilderExtensions.UseInMemoryLeaseStore"/> together with the two verbs of <c>NetTiller.Core</c> that select a lease store.
/// </summary>
/// <remarks>
/// <para>
/// The lease store shares the exclusive seam of the lease coordinator, which belongs to the whole container, so the scenario of the <c>Use</c> verbs is the one that applies: a second selection replaces what the first
/// one owned, whichever package made it. The scenarios of <c>Add</c>, <c>Remove</c> and <c>Update</c> and the ones about a credential domain do not fit the seam and are not run. The in-memory verb is the replacing one in one
/// run and the replaced one in the other.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryLeaseStoreVerbContractTests
{
	private const string USE_REPLACES = "Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Task RunAsync(params ReadOnlySpan<string> keys) => FeatureVerbContractScenarios.Find(USE_REPLACES).RunAsync(new StoreHarness(keys.ToArray()), Ct);

	/// <summary>
	/// Verifies that the type verb replaces the in-memory store with the registrations the in-memory store owned, and the other way round.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OfTheInMemoryStoreAndAType_EachReplacesWhatThePreviousSelectionOwned() => RunAsync(nameof(InMemoryLeaseStore), nameof(FirstStore));

	/// <summary>
	/// Verifies that the in-memory verb replaces the store of an instance, and the other way round.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OfAnInstanceAndTheInMemoryStore_EachReplacesWhatThePreviousSelectionOwned() => RunAsync(nameof(SecondStore), nameof(InMemoryLeaseStore));

	private sealed class StoreHarness(string[] keys) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.LEASE_COORDINATOR,
				Scope = FeatureScope.Container,
				Keys = keys,
				Use = static (builder, key) => _ = key switch
				{
					nameof(InMemoryLeaseStore) => builder.UseInMemoryLeaseStore(),
					nameof(FirstStore) => builder.UseLeaseStore<FirstStore>(),
					nameof(SecondStore) => builder.UseLeaseStore(new SecondStore()),
					_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown store."),
				},
				Owns = static (services, key, _) => services.Any(descriptor => descriptor.ServiceType == typeof(IDeviceLeaseStore) && !descriptor.IsKeyedService && Implements(descriptor, key)),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		// The in-memory verb registers a factory, which has no implementation type; the others register a type or an instance.
		private static bool Implements(ServiceDescriptor descriptor, string key) =>
			key == nameof(InMemoryLeaseStore)
				? descriptor.ImplementationFactory is not null
				: string.Equals((descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType())?.Name, key, StringComparison.Ordinal);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstStore : IDeviceLeaseStore
	{
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the test.")]
	private sealed class SecondStore : IDeviceLeaseStore
	{
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
