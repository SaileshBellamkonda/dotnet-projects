// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The host of the Telnet gate tests: a worker with a Telnet credential domain that is left switched off (its default).
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class TelnetGateFixture : IAsyncLifetime
{
	/// <summary>Gets the host with a Telnet credential domain that does not allow Telnet.</summary>
	internal DtfxHost SwitchedOff { get; private set; } = null!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		SwitchedOff = await DtfxHost.StartAsync(new DtfxHostOptions { AddTelnetDomain = true }, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (SwitchedOff is not null)
		{
			await SwitchedOff.DisposeAsync().ConfigureAwait(false);
		}
	}
}
