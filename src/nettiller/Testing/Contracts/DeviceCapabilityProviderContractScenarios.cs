// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IDeviceCapabilityProvider{T}"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios are generic in the facility the provider offers (<c>T</c>): <see cref="All{T}"/> lists them for a facility. They check the provider side of the capability seam as <see cref="IDeviceCapabilityProvider{T}"/> documents it: a provider returns the facility for a lease it serves and
/// <see langword="null"/>, never an exception, for one it does not; it never reads or writes the transport of the lease; it is a stateless factory shared by all leases and safe for concurrent calls;
/// it hands the facility to the lease, which owns it (so the provider neither closes the lease nor disposes the facility); and it does not hang on a cancelled token. That the first provider that
/// answers wins, and that the lease caches the answer and disposes what implements <see cref="IAsyncDisposable"/> after the connection, is the resolution of the lease and is tested there.
/// </para>
/// <para>The set uses no reflection and no test framework; an adapter of the test framework in use runs each scenario as a test of the same name.</para>
/// </remarks>
public static class DeviceCapabilityProviderContractScenarios
{
	private static readonly TimeSpan _arrival = TimeSpan.FromSeconds(30);

	/// <summary>Lists the scenarios of the capability provider contract for a facility.</summary>
	/// <typeparam name="T">The facility the provider offers.</typeparam>
	/// <returns>The scenarios, in the order of the contract: arguments, serving, declining, repeated and concurrent calls, independent leases, cancellation, ownership.</returns>
	public static IReadOnlyList<ContractScenario<IDeviceCapabilityProviderContractHarness<T>>> All<T>()
		where T : class =>
	[
		new("TryProvide_WithANullContext_ThrowsArgumentNull", "TryProvideAsync: a null context is a programming error and fails with ArgumentNullException.", NullContextAsync<T>),
		new("TryProvide_ForALeaseItServes_ReturnsAFacilityThatWorks", "TryProvideAsync: returns the facility for a lease of the package that owns the provider, and the facility works on that lease.", ServedLeaseAsync<T>),
		new("TryProvide_ForALeaseItDoesNotServe_ReturnsNull_AndLeavesTheTransportAlone", "TryProvideAsync: returns null, not an exception, for a lease it does not apply to (a transport of another package), and does not read or write through that transport.", ForeignLeaseAsync<T>),
		new("TryProvide_Repeated_KeepsEveryFacilityUsable", "TryProvideAsync: asking again for the same lease neither fails nor invalidates the facility already handed out.", RepeatedAsync<T>),
		new("TryProvide_Concurrently_NeverFails", "A provider is a stateless factory shared by all leases and must be safe for concurrent calls.", ConcurrentAsync<T>),
		new("TryProvide_ForTwoLeases_GivesIndependentFacilities", "A provider keeps nothing about a lease except through the facility it returns: two leases get two facilities, and ending one does not touch the other.", TwoLeasesAsync<T>),
		new("TryProvide_WithACancelledToken_CancelsOrAnswersAsWithoutIt", "TryProvideAsync observes cancellation: it throws OperationCanceledException or, if it needs no wait, answers as it would without the token; it never hangs or fails otherwise.", CancelledTokenAsync<T>),
		new("TryProvide_LeavesTheLeaseAndTheFacilityToTheLease", "The lease owns what a provider returns: the provider neither closes the connection nor disposes the facility.", OwnershipAsync<T>),
		new("Facility_DisposedAgainAfterTheLeaseEnded_NeverThrows", "A facility that implements IAsyncDisposable is disposed by the lease after the connection was closed; disposing it twice is harmless.", DisposeAfterTheLeaseAsync<T>),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <typeparam name="T">The facility the provider offers.</typeparam>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IDeviceCapabilityProviderContractHarness<T>> Find<T>(string name)
		where T : class
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IDeviceCapabilityProviderContractHarness<T>> scenario in All<T>())
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no capability provider contract scenario named '{name}'.", nameof(name));
	}

	// Opens a lease whose teardown does not throw, so that a failing teardown cannot replace the verdict of the scenario.
	private static async ValueTask<IDeviceCapabilityContractLease<T>> OpenLeaseAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class =>
		new GuardedDeviceCapabilityContractLease<T>(await harness.OpenLeaseAsync(cancellationToken).ConfigureAwait(false));

	private static async Task NullContextAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		_ = await ContractCheck.ThrowsAsync<ArgumentNullException>(async () => await harness.Provider.TryProvideAsync(null!, cancellationToken).ConfigureAwait(false), "TryProvideAsync(null)").ConfigureAwait(false);
	}

	private static async Task ServedLeaseAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		IDeviceCapabilityContractLease<T> lease = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);

		T facility = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(lease.Context, cancellationToken).ConfigureAwait(false), "the facility for a lease the provider serves");

		await ContractCheck.DoesNotThrowAsync(() => lease.ProbeAsync(facility, cancellationToken).AsTask(), "using the facility on the lease it was provided for").ConfigureAwait(false);
	}

	private static async Task ForeignLeaseAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		RecordingContractTransport foreign = new();
		await using ConfiguredAsyncDisposable foreignDisposal = foreign.ConfigureAwait(false);
		ContractCapabilityContext context = new(foreign, ContractProtocols.TelnetLike);

		T? facility = await ContractCheck.CompletesWithinAsync(
			DeclineAsync(harness, context, cancellationToken),
			TimeSpan.FromSeconds(5),
			"TryProvideAsync for a lease it does not serve",
			cancellationToken).ConfigureAwait(false);

		ContractCheck.Null(facility, "the facility for a lease the provider does not serve");
		ContractCheck.Equal(0, foreign.Calls, "the number of calls the provider made on the transport of a lease it does not serve (it must not read, write or probe it)");
	}

	private static async Task RepeatedAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		IDeviceCapabilityContractLease<T> lease = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);

		T first = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(lease.Context, cancellationToken).ConfigureAwait(false), "the first facility");
		T second = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(lease.Context, cancellationToken).ConfigureAwait(false), "the facility on a second ask");

		if (harness.Capabilities.ReturnsTheSameFacilityPerLease)
		{
			ContractCheck.True(ReferenceEquals(first, second), "The second ask for the same lease returned another facility, but the provider declares that it returns the same one.");
		}

		await ContractCheck.DoesNotThrowAsync(() => lease.ProbeAsync(first, cancellationToken).AsTask(), "using the first facility after a second ask").ConfigureAwait(false);
		await ContractCheck.DoesNotThrowAsync(() => lease.ProbeAsync(second, cancellationToken).AsTask(), "using the second facility").ConfigureAwait(false);
	}

	private static async Task ConcurrentAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		IDeviceCapabilityContractLease<T> lease = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);

		Task<T?>[] asks =
		[
			.. Enumerable.Range(0, 16).Select(_ => Task.Run(async () => await harness.Provider.TryProvideAsync(lease.Context, cancellationToken).ConfigureAwait(false), cancellationToken)),
		];
		T?[] facilities = await ContractCheck.CompletesWithinAsync(Task.WhenAll(asks), _arrival, "sixteen concurrent TryProvideAsync calls", cancellationToken).ConfigureAwait(false);

		for (int index = 0; index < facilities.Length; index++)
		{
			T facility = ContractCheck.NotNull(facilities[index], $"the facility of concurrent call {index}");
			if (harness.Capabilities.ReturnsTheSameFacilityPerLease)
			{
				ContractCheck.True(ReferenceEquals(facilities[0], facility), $"Concurrent call {index} returned another facility than call 0, but the provider declares that it returns the same one.");
			}
		}

		await ContractCheck.DoesNotThrowAsync(() => lease.ProbeAsync(facilities[0]!, cancellationToken).AsTask(), "using the facility after concurrent calls").ConfigureAwait(false);
	}

	private static async Task TwoLeasesAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		IDeviceCapabilityContractLease<T> first = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable firstDisposal = first.ConfigureAwait(false);
		IDeviceCapabilityContractLease<T> second = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(false);
		T one = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(first.Context, cancellationToken).ConfigureAwait(false), "the facility of the first lease");
		T two = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(second.Context, cancellationToken).ConfigureAwait(false), "the facility of the second lease");

		ContractCheck.False(ReferenceEquals(one, two), "Two leases got the same facility: the provider kept state about a lease.");
		await first.EndAsync(cancellationToken).ConfigureAwait(false);

		await ContractCheck.DoesNotThrowAsync(() => second.ProbeAsync(two, cancellationToken).AsTask(), "using the facility of the second lease after the first lease ended").ConfigureAwait(false);
		ContractCheck.True(second.IsAlive, "The second lease is still open after the first one ended: expected true.");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The scenario classifies whatever the provider throws for a cancelled token.")]
	private static async Task CancelledTokenAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		IDeviceCapabilityContractLease<T> lease = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);
		long wall = Stopwatch.GetTimestamp();

		T? facility = null;
		bool canceled = false;
		try
		{
			facility = await ContractCheck.CompletesWithinAsync(harness.Provider.TryProvideAsync(lease.Context, cancelled.Token).AsTask(), TimeSpan.FromSeconds(5), "TryProvideAsync with a cancelled token", cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			canceled = true;
		}
		catch (Exception ex) when (ex is not ContractViolationException)
		{
			throw ContractCheck.Fail($"TryProvideAsync with a cancelled token threw {ex.GetType().Name}; the contract allows OperationCanceledException or an ordinary answer.");
		}

		ContractCheck.Within(Stopwatch.GetElapsedTime(wall), TimeSpan.FromSeconds(1), "TryProvideAsync with a cancelled token");
		if (harness.Capabilities.ObservesCancellation)
		{
			ContractCheck.True(canceled, "TryProvideAsync with a cancelled token returned, but the provider declares that it observes cancellation.");
		}

		if (!canceled)
		{
			ContractCheck.NotNull(facility, "the facility a provider answers with when it finishes without waiting");
		}

		T afterwards = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(lease.Context, cancellationToken).ConfigureAwait(false), "the facility on a later ask with a live token");
		await ContractCheck.DoesNotThrowAsync(() => lease.ProbeAsync(afterwards, cancellationToken).AsTask(), "using the facility asked for after a cancelled ask").ConfigureAwait(false);
	}

	private static async Task OwnershipAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		IDeviceCapabilityContractLease<T> lease = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);

		T facility = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(lease.Context, cancellationToken).ConfigureAwait(false), "the facility");

		ContractCheck.True(lease.IsAlive, "The connection of the lease after TryProvideAsync: expected open (the provider must not close what the lease owns).");
		await ContractCheck.DoesNotThrowAsync(() => lease.ProbeAsync(facility, cancellationToken).AsTask(), "using the facility straight after TryProvideAsync (the provider must not have disposed it)").ConfigureAwait(false);
	}

	private static async Task DisposeAfterTheLeaseAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, CancellationToken cancellationToken)
		where T : class
	{
		IDeviceCapabilityContractLease<T> lease = await OpenLeaseAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);
		T facility = ContractCheck.NotNull(await harness.Provider.TryProvideAsync(lease.Context, cancellationToken).ConfigureAwait(false), "the facility");
		IAsyncDisposable disposable = facility as IAsyncDisposable ?? throw ContractCheck.NotApplicable("The facility does not implement IAsyncDisposable: the lease has nothing to dispose.");

		// The lease closes the connection first and disposes the facilities it owns afterwards.
		await lease.EndAsync(cancellationToken).ConfigureAwait(false);

		await ContractCheck.DoesNotThrowAsync(() => disposable.DisposeAsync().AsTask(), "DisposeAsync of the facility after the lease ended").ConfigureAwait(false);
		await ContractCheck.DoesNotThrowAsync(() => disposable.DisposeAsync().AsTask(), "a second DisposeAsync of the facility").ConfigureAwait(false);
	}

	// The provider declines with null; a provider that throws for a lease it does not serve fails the contract, and the exception is the evidence.
	private static async Task<T?> DeclineAsync<T>(IDeviceCapabilityProviderContractHarness<T> harness, DeviceCapabilityContext context, CancellationToken cancellationToken)
		where T : class
	{
		try
		{
			return await harness.Provider.TryProvideAsync(context, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
		{
			throw ContractCheck.Fail($"TryProvideAsync for a lease it does not serve threw {ex.GetType().Name}; a provider answers null when it does not apply, never an exception.");
		}
	}
}
