// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Class fixture that starts one <see cref="DtfxHost"/> with the default credential domains for a test class, so the tests of a class share one server and one worker
/// and no other class can see their orchestrations.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class DtfxFixture : IAsyncLifetime
{
	/// <summary>Gets the host.</summary>
	internal DtfxHost Host { get; private set; } = null!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => Host = await DtfxHost.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Host is not null)
		{
			await Host.DisposeAsync();
		}
	}
}
