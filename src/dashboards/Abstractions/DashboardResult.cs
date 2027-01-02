// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The answer to a catalog or store operation that returns no value.</summary>
public sealed class DashboardResult
{
	private DashboardResult(DashboardStatus status, IReadOnlyList<string>? errors)
	{
		Status = status;
		Errors = errors ?? [];
	}

	/// <summary>Gets the outcome.</summary>
	/// <value>The status.</value>
	public DashboardStatus Status { get; }

	/// <summary>Gets why the operation was not accepted.</summary>
	/// <value>Empty when there is nothing to say.</value>
	public IReadOnlyList<string> Errors { get; }

	/// <summary>Makes the answer of an operation that was done.</summary>
	/// <returns>The result.</returns>
	public static DashboardResult Ok() => new(DashboardStatus.Ok, errors: null);

	/// <summary>Makes the answer of an operation that was not done.</summary>
	/// <param name="status">Why; not <see cref="DashboardStatus.Ok"/>.</param>
	/// <param name="errors">What to tell the user, or <see langword="null"/>.</param>
	/// <returns>The result.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="status"/> is <see cref="DashboardStatus.Ok"/>.</exception>
	public static DashboardResult Failure(DashboardStatus status, IReadOnlyList<string>? errors = null)
	{
		ArgumentOutOfRangeException.ThrowIfEqual((int)status, (int)DashboardStatus.Ok, nameof(status));

		return new DashboardResult(status, errors);
	}
}
