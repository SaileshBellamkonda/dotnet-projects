// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>Workflow steps for named connections.</summary>
public interface IConnectionSteps
{
	/// <summary>Tests a connection with the tester of its type.</summary>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="cancellationToken">A token that cancels the test.</param>
	/// <returns>The outcome, which holds a reason code, the class of the status and the time it took, and nothing else of the service.</returns>
	/// <exception cref="InvalidOperationException">The tester failed without an outcome; the message names the connection and the type of the failure only.</exception>
	/// <remarks>
	/// A connection that is unknown, that does not admit <c>Connections/Test</c> or whose type has no tester gives an
	/// outcome with the reason rather than an exception, so nothing retries it.
	/// </remarks>
	[Step(Name = "Connections/Test", Version = "V1", Label = "Test a connection",
		Description = "Checks that a named connection reaches its service and is accepted by it.", ConnectionsMarked = true)]
	Task<ConnectionTestResult> TestV1Async([ConnectionName] string connectionName, CancellationToken cancellationToken = default);
}
