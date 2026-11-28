// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Activities;
using GoldBull.Agent.DTFx.Test.Models;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// An implementation of the test activities whose every call fails, registered in place of the real one to drive the failure paths of the sample orchestrations.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated through dependency injection (the keyed transient registration of ITestActivities).")]
internal sealed class FailingTestActivities : ITestActivities
{
	/// <summary>The reason every call fails with.</summary>
	public const string REASON = "The activity failed on purpose.";

	/// <inheritdoc/>
	public Task<TestModel01> ActivityV1Async(TestModel01 input) => Task.FromException<TestModel01>(new DurableTaskFailureException(REASON));

	/// <inheritdoc/>
	public Task ActivityV2Async(TestModel01 input, IEnumerable<string> fields) => Task.FromException(new DurableTaskFailureException(REASON));

	/// <inheritdoc/>
	public Task<T?> ActivityV3Async<T>(string input) => Task.FromException<T?>(new DurableTaskFailureException(REASON));
}
