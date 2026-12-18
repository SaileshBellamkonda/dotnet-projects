// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The feature-verb contract, run against the verbs of NetTiller.Core that select a lease store: <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}(INetTillerBuilder)"/> and its instance and factory overloads.
/// </summary>
/// <remarks>
/// <para>
/// The lease store shares the exclusive seam of the lease coordinator, which belongs to the whole container, so the scenario of the <c>Use</c> verbs is the one that applies: a second selection replaces what the first
/// one owned. The scenarios of <c>Add</c>, <c>Remove</c> and <c>Update</c> and the ones about a credential domain do not fit the seam and are not run.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LeaseStoreVerbContractTests
{
	private const string USE_REPLACES = "Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Task RunAsync(params ReadOnlySpan<string> keys) => FeatureVerbContractScenarios.Find(USE_REPLACES).RunAsync(new StoreHarness(keys.ToArray()), Ct);

	/// <summary>
	/// Verifies that the instance verb replaces a store of a type, and that the type verb replaces the instance, with the registrations each owned.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OfAnInstanceAndAType_EachReplacesWhatThePreviousSelectionOwned() => RunAsync(nameof(FirstStore), nameof(SecondStore));

	/// <summary>
	/// Verifies that the factory verb replaces a store of a type, and that the type verb replaces the factory, with the registrations each owned.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OfAFactoryAndAType_EachReplacesWhatThePreviousSelectionOwned() => RunAsync(nameof(FirstStore), nameof(ThirdStore));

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
					nameof(FirstStore) => builder.UseLeaseStore<FirstStore>(),
					nameof(SecondStore) => builder.UseLeaseStore(new SecondStore()),
					nameof(ThirdStore) => builder.UseLeaseStore("GoldBull.NetTiller.Core.Tests", static _ => new ThirdStore()),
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

		// The verbs register a type, an instance or a factory, whose return type is the store it creates.
		private static bool Implements(ServiceDescriptor descriptor, string key) =>
			string.Equals((descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType() ?? descriptor.ImplementationFactory?.Method.ReturnType)?.Name, key, StringComparison.Ordinal);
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

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the factory of the verb.")]
	private sealed class ThirdStore : IDeviceLeaseStore
	{
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
