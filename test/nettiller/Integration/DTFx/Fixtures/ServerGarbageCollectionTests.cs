// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Hermetic test of the garbage collector this test process runs on: the project sets <c>ServerGarbageCollection</c> because a whole run starts one host per core at once, and the workstation
/// collector paused such a run for most of the first seconds (see the project file).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerGarbageCollectionTests
{
	/// <summary>
	/// Verifies that the process runs the server garbage collector. A machine with one core cannot (the runtime falls back to the workstation collector), so the test is skipped there.
	/// </summary>
	[Fact]
	public void GarbageCollector_OnAMachineWithSeveralCores_IsTheServerCollector()
	{
		// Arrange
		Assert.SkipUnless(Environment.ProcessorCount > 1, "A machine with one core runs the workstation collector whatever the setting.");

		// Act
		bool server = GCSettings.IsServerGC;

		// Assert
		Assert.True(server, "The project file sets ServerGarbageCollection; the runtime configuration of this run does not have it.");
	}
}
