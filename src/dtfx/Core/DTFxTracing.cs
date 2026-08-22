// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Records the identifiers of an orchestration instance and execution on the ambient span.
/// </summary>
/// <remarks>
/// <para>
/// Instance and execution identifiers are unbounded, so they are never metric tags (every distinct value would mint a new series that is
/// never written to again). A span is one operation with a bounded lifetime, so the identifiers belong there; this class is the one place
/// that spells the attribute keys.
/// </para>
/// <para>
/// Tagging the ambient <see cref="Activity"/> neither reads the clock nor generates a random value, and it changes nothing the
/// orchestration persists, so it is safe to call from an orchestration body that is replayed.
/// </para>
/// </remarks>
internal static class DTFxTracing
{
	/// <summary>The span attribute carrying the orchestration instance identifier.</summary>
	internal const string INSTANCE_ID_ATTRIBUTE = "dtfx.instance_id";

	/// <summary>The span attribute carrying the orchestration execution identifier.</summary>
	internal const string EXECUTION_ID_ATTRIBUTE = "dtfx.execution_id";

	/// <summary>
	/// Adds the given identifiers to <see cref="Activity.Current"/> as attributes.
	/// </summary>
	/// <param name="instanceId">The orchestration instance identifier, or <see langword="null"/> to leave it off.</param>
	/// <param name="executionId">The orchestration execution identifier, or <see langword="null"/> to leave it off.</param>
	/// <remarks>Does nothing when no span is current, so it costs nothing when nobody is listening.</remarks>
	internal static void TagCurrent(string? instanceId, string? executionId)
	{
		Activity? current = Activity.Current;
		if (current is null)
		{
			return;
		}

		if (!string.IsNullOrEmpty(instanceId))
		{
			current.SetTag(INSTANCE_ID_ATTRIBUTE, instanceId);
		}

		if (!string.IsNullOrEmpty(executionId))
		{
			current.SetTag(EXECUTION_ID_ATTRIBUTE, executionId);
		}
	}
}
