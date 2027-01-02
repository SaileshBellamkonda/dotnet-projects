// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>
/// Runs the browser tests one after another: each hosts the sample with its configuration in environment variables, which
/// belong to the whole process.
/// </summary>
[CollectionDefinition(nameof(DashboardHostCollection), DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection definition; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "Names an xUnit test collection.")]
public sealed class DashboardHostCollection;
