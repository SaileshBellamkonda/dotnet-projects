#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes how the health of a container is checked.
/// </summary>
/// <remarks>
/// The class is not sealed, so that a module can derive a preset health check from it.
/// </remarks>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public class HealthcheckConfig
{
	/// <summary>
	/// Gets or sets the test command.
	/// </summary>
	/// <value>The test command. The default is <see langword="null" />.</value>
	public IList<string>? Test { get; set; }

	/// <summary>
	/// Gets or sets the time between two checks.
	/// </summary>
	/// <value>The time between two checks. The default is <see langword="null" />.</value>
	public TimeSpan? Interval { get; set; }

	/// <summary>
	/// Gets or sets the time after which one check counts as failed.
	/// </summary>
	/// <value>The time after which one check counts as failed. The default is <see langword="null" />.</value>
	public TimeSpan? Timeout { get; set; }

	/// <summary>
	/// Gets or sets the time the container gets to start before failures count.
	/// </summary>
	/// <value>The time the container gets to start before failures count. The default is <see langword="null" />.</value>
	public TimeSpan? StartPeriod { get; set; }

	/// <summary>
	/// Gets or sets the number of consecutive failures that make the container unhealthy.
	/// </summary>
	/// <value>The number of consecutive failures that make the container unhealthy. The default is <see langword="null" />.</value>
	public long? Retries { get; set; }
}
