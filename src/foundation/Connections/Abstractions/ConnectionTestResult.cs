// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>The outcome of a connection test.</summary>
public sealed record ConnectionTestResult
{
	/// <summary>Gets a value indicating whether the test passed.</summary>
	public required bool Succeeded { get; init; }

	/// <summary>Gets the class of the status of the answer, such as 2 or 4, or <see langword="null"/> when there is none.</summary>
	public int? StatusClass { get; init; }

	/// <summary>Gets how long the test took.</summary>
	public required TimeSpan Latency { get; init; }

	/// <summary>Gets why the test failed; <see cref="ConnectionFailureReason.None"/> when it passed.</summary>
	public ConnectionFailureReason Reason { get; init; }
}
