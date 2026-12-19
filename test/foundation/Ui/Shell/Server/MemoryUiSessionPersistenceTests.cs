// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Tokens;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The reference implementation in memory against the contract of every implementation.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class MemoryUiSessionPersistenceTests : UiSessionPersistenceContractTests
{
	/// <inheritdoc/>
	internal override IUiSessionPersistence Create(TimeProvider clock) => new MemoryUiSessionPersistence(clock);
}
