// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// A context type and how to tell whether a middleware handles it, without reflection over the middleware.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshMiddlewareContextType
{
	private SshMiddlewareContextType(Type type, Func<object, bool> isHandledBy)
	{
		Type = type;
		IsHandledBy = isHandledBy;
	}

	/// <summary>Gets the context type.</summary>
	/// <value>The category.</value>
	public Type Type { get; }

	/// <summary>Gets the test of a middleware.</summary>
	/// <value><see langword="true"/> for one that implements the interface over <see cref="Type"/> itself.</value>
	public Func<object, bool> IsHandledBy { get; }

	/// <summary>Describes a context type.</summary>
	/// <typeparam name="TContext">The context type.</typeparam>
	/// <param name="isHandledBy">Tells whether a middleware implements the interface over <typeparamref name="TContext"/> itself.</param>
	/// <returns>The description.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="isHandledBy"/> is <see langword="null"/>.</exception>
	public static SshMiddlewareContextType Of<TContext>(Func<object, bool> isHandledBy)
	{
		ArgumentNullException.ThrowIfNull(isHandledBy);

		return new SshMiddlewareContextType(typeof(TContext), isHandledBy);
	}
}
