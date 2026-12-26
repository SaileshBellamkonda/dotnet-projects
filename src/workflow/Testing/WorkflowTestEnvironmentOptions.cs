// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Sets how a <see cref="WorkflowTestEnvironment"/> runs.</summary>
public sealed class WorkflowTestEnvironmentOptions
{
	/// <summary>Gets or sets the time the clock of the environment starts at.</summary>
	/// <value>The start time, which may lie in the past, or <see langword="null"/> for the current time.</value>
	public DateTimeOffset? StartTime { get; set; }

	/// <summary>Gets or sets a value indicating whether a wait that finds nothing to do skips ahead to the next due time.</summary>
	/// <value><see langword="true"/> by default. With <see langword="false"/> only an explicit advance moves the clock forward.</value>
	public bool AutoSkip { get; set; } = true;

	/// <summary>Gets or sets how long, in real time, a wait may take before it fails.</summary>
	/// <value>30 seconds by default. An advance applies it to each stretch between two due times.</value>
	public TimeSpan RealTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets a registration of further services, such as fake step implementations, an approval gate or a scheduler.</summary>
	/// <value>
	/// Runs after the engine is registered, or <see langword="null"/>. The <see cref="TimeProvider"/> of the environment
	/// is registered after it and wins.
	/// </value>
	public Action<IServiceCollection>? ConfigureServices { get; set; }
}
