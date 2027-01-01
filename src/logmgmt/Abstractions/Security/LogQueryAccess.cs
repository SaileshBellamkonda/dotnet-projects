// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Security;

/// <summary>The applications whose log entries a caller may read.</summary>
public sealed record LogQueryAccess
{
	private LogQueryAccess(IReadOnlyList<Guid>? applicationIds) => ApplicationIds = applicationIds;

	/// <summary>Gets the access to the entries of every application.</summary>
	/// <value>An access whose <see cref="ApplicationIds"/> is <see langword="null"/>.</value>
	public static LogQueryAccess All { get; } = new((IReadOnlyList<Guid>?)null);

	/// <summary>Gets the access to no entry.</summary>
	/// <value>An access with no application.</value>
	public static LogQueryAccess None { get; } = new(Array.Empty<Guid>());

	/// <summary>Gets the applications the caller may read.</summary>
	/// <value><see langword="null"/> for every application; an empty list for none.</value>
	public IReadOnlyList<Guid>? ApplicationIds { get; }

	/// <summary>Gives access to the entries of some applications.</summary>
	/// <param name="applicationIds">The applications; none gives access to no entry.</param>
	/// <returns>The access.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="applicationIds"/> is <see langword="null"/>.</exception>
	public static LogQueryAccess To(IEnumerable<Guid> applicationIds)
	{
		ArgumentNullException.ThrowIfNull(applicationIds);

		return new LogQueryAccess([.. applicationIds.Distinct()]);
	}

	/// <summary>Tells whether the entries of an application may be read.</summary>
	/// <param name="applicationId">The application.</param>
	/// <returns><see langword="true"/> when they may.</returns>
	public bool Allows(Guid applicationId) => ApplicationIds is null || ApplicationIds.Contains(applicationId);
}
