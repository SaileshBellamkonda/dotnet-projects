// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// A transport session whose teardown never replaces the verdict of a scenario.
/// </summary>
/// <remarks>
/// A scenario holds its session in an <c>await using</c>. When the body has already failed with a <see cref="ContractViolationException"/> and the teardown then throws as well (a transport whose
/// second dispose throws is the case that showed it), the teardown exception would replace the violation and the report would name the harness instead of the clause. The disposal clauses are
/// checked by scenarios of their own, so a failing teardown is not reported here.
/// </remarks>
/// <param name="inner">The session of the harness.</param>
internal sealed class GuardedTransportContractSession(ITransportContractSession inner) : ITransportContractSession
{
	/// <inheritdoc/>
	public IDeviceTransport Transport => inner.Transport;

	/// <inheritdoc/>
	public ITransportContractPeer Peer => inner.Peer;

	/// <inheritdoc/>
	public TimeProvider TimeProvider => inner.TimeProvider;

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failing teardown must not replace the verdict of the scenario; the disposal clauses have scenarios of their own.")]
	public async ValueTask DisposeAsync()
	{
		try
		{
			await inner.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			_ = ex;
		}
	}
}
