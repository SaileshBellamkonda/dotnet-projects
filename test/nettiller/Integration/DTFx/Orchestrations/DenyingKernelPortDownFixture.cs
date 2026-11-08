// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Class fixture that starts one <see cref="DtfxHost"/> whose <c>linux</c> deny list holds <c>ip link set</c>, the command that the Linux platform bounces a port with.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class DenyingKernelPortDownFixture : IAsyncLifetime
{
	/// <summary>Gets the host.</summary>
	internal DtfxHost Host { get; private set; } = null!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => Host = await DtfxHost.StartAsync(GovernedKernelOptions.For("ip link set"), TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Host is not null)
		{
			await Host.DisposeAsync();
		}
	}
}
