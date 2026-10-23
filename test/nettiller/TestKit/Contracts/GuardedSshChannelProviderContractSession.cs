// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// A channel provider session whose teardown never replaces the verdict of a scenario.
/// </summary>
/// <remarks>See the guarded transport session of the transport scenario set.</remarks>
/// <param name="inner">The session of the harness.</param>
internal sealed class GuardedSshChannelProviderContractSession(ISshChannelProviderContractSession inner) : ISshChannelProviderContractSession
{
	/// <inheritdoc/>
	public ISshChannelProvider Provider => inner.Provider;

	/// <inheritdoc/>
	public ISshChannelContractDevice Device => inner.Device;

	/// <inheritdoc/>
	public ValueTask EndLeaseAsync(CancellationToken cancellationToken) => inner.EndLeaseAsync(cancellationToken);

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failing teardown must not replace the verdict of the scenario; the disposal clauses have scenarios of their own.")]
	public async ValueTask DisposeAsync()
	{
		try
		{
			await inner.DisposeAsync();
		}
		catch (Exception ex)
		{
			_ = ex;
		}
	}
}
