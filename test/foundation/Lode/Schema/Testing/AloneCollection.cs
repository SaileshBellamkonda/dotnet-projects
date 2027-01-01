// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// The tests that run while no other test runs.
/// </summary>
[CollectionDefinition("Alone", DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit finds a collection definition by reflection over public types.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what it is: the definition of an xunit collection.")]
public sealed class AloneCollection;
