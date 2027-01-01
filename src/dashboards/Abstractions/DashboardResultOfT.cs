// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The answer to a catalog or store operation that returns a value.</summary>
/// <typeparam name="T">The value.</typeparam>
public sealed class DashboardResult<T>
	where T : class
{
	private DashboardResult(DashboardStatus status, T? value, IReadOnlyList<string>? errors)
	{
		Status = status;
		Value = value;
		Errors = errors ?? [];
	}

	/// <summary>Gets the outcome.</summary>
	/// <value>The status.</value>
	public DashboardStatus Status { get; }

	/// <summary>Gets why the operation was not accepted.</summary>
	/// <value>Empty when there is nothing to say.</value>
	public IReadOnlyList<string> Errors { get; }

	/// <summary>Gets the value.</summary>
	/// <value>Not <see langword="null"/> exactly when the status is <see cref="DashboardStatus.Ok"/>.</value>
	public T? Value { get; }

	/// <summary>Makes the answer of an operation that was done.</summary>
	/// <param name="value">What it returns.</param>
	/// <returns>The result.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "The factory names the type of the value.")]
	public static DashboardResult<T> Ok(T value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return new DashboardResult<T>(DashboardStatus.Ok, value, errors: null);
	}

	/// <summary>Makes the answer of an operation that was not done.</summary>
	/// <param name="status">Why; not <see cref="DashboardStatus.Ok"/>.</param>
	/// <param name="errors">What to tell the user, or <see langword="null"/>.</param>
	/// <returns>The result.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="status"/> is <see cref="DashboardStatus.Ok"/>.</exception>
	[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "The factory names the type of the value.")]
	public static DashboardResult<T> Failure(DashboardStatus status, IReadOnlyList<string>? errors = null)
	{
		ArgumentOutOfRangeException.ThrowIfEqual((int)status, (int)DashboardStatus.Ok, nameof(status));

		return new DashboardResult<T>(status, value: null, errors);
	}
}
