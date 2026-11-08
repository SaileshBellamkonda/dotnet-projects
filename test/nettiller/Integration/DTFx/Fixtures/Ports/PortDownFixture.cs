// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Class fixture that starts one <see cref="DtfxHost"/> for a test class of the PortDown matrix, like <see cref="DtfxFixture"/>, with a work-item lock timeout of ten minutes.
/// </summary>
/// <remarks>
/// A PortDown run is several orchestrations and tens of SSH sessions, and on a platform whose driver pauses for seconds in every session (Huawei) or when a commit is read back
/// for a minute it lasts well over the storage's default lock timeout of a minute. Measured with the in-memory storage: a run that outlived that minute had the completion of its
/// second child push delivered twice, the root orchestration replayed on two threads, and ended <c>Failed</c> with a <c>NonDeterministicOrchestrationException</c> (with a lock timeout of five
/// minutes the same run completed). The lock must stay well above the longest run, so these classes do not use <see cref="DtfxFixture"/>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class PortDownFixture : IAsyncLifetime
{
	private static readonly TimeSpan _lockTimeout = TimeSpan.FromMinutes(10);

	/// <summary>Gets the host.</summary>
	internal DtfxHost Host { get; private set; } = null!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => Host = await DtfxHost.StartAsync(new DtfxHostOptions { WorkItemLockTimeout = _lockTimeout }, TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Host is not null)
		{
			await Host.DisposeAsync();
		}
	}
}
