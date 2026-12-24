// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The tests that change the environment of the test process, which no other test may run beside.
/// </summary>
[CollectionDefinition(nameof(HostEnvironmentCollection), DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit collection-definition types are named for the collection they define; this is not a collection type.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection definition; must be public for test discovery.")]
public sealed class HostEnvironmentCollection;
