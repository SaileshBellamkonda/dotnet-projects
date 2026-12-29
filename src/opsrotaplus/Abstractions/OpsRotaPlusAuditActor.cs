// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// An ambient scope that names who the stores record as the actor of the rows changed inside it.
/// </summary>
/// <remarks>
/// <para>
/// The scope lives in an <see cref="AsyncLocal{T}"/>: it covers the code that runs inside it, including what that code
/// awaits and the tasks it starts, and no other flow. Begin it in the method that calls the store, or in one of its
/// callers, and end it there with a <see langword="using"/>. It does not cross a process, so a workflow step that runs
/// later has none.
/// </para>
/// <para>
/// Scopes nest, and are ended in the reverse order they began. Without a scope a store records the actor of its database
/// connection. The name is a label for the audit trail, not authentication.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using (OpsRotaPlusAuditActor.Begin(&quot;jane@example.com&quot;))
/// {
///     await store.DeleteShiftRosterAsync(shiftId, cancellationToken);
/// }
/// </code>
/// </example>
public static class OpsRotaPlusAuditActor
{
	/// <summary>The most characters an actor name has.</summary>
	public const int MaxLength = 255;

	private static readonly AsyncLocal<string?> _current = new();

	/// <summary>Gets the actor of the innermost scope of the current flow.</summary>
	/// <value>The name, or <see langword="null"/> without a scope.</value>
	public static string? Current => _current.Value;

	/// <summary>Makes <paramref name="actor"/> the audit actor until the returned scope is disposed.</summary>
	/// <param name="actor">The name to record.</param>
	/// <returns>The scope. Disposing it restores the actor of the scope around it; a second disposal does nothing.</returns>
	/// <exception cref="ArgumentException">Thrown when the name is empty or longer than <see cref="MaxLength"/> characters.</exception>
	public static IDisposable Begin(string actor)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actor);
		if (actor.Length > MaxLength)
		{
			throw new ArgumentException($"The actor name is longer than {MaxLength} characters.", nameof(actor));
		}

		Scope scope = new(_current.Value);
		_current.Value = actor;

		return scope;
	}

	private sealed class Scope(string? previous) : IDisposable
	{
		private bool _disposed;

		public void Dispose()
		{
			if (!_disposed)
			{
				_disposed = true;
				_current.Value = previous;
			}
		}
	}
}
