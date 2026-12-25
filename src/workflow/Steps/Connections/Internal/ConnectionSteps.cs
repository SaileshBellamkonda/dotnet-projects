// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Connections.Internal;

/// <summary>Runs the steps of <see cref="IConnectionSteps"/>. It does nothing yet.</summary>
internal sealed class ConnectionSteps : IConnectionSteps
{
	/// <inheritdoc />
	public Task<ConnectionTestResult> TestV1Async(string connectionName, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
