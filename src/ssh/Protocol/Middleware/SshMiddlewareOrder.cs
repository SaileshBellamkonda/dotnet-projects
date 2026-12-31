// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// The order of the middleware of one context type, and what stops a host from starting.
/// </summary>
/// <remarks>
/// <para>
/// The blocks whose context type is the context or one of its base types come first, in the order declared, their
/// entries in order; then every registration none of those blocks placed, in the order of registration.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshMiddlewareOrder
{
	/// <summary>Orders the registrations for one context type.</summary>
	/// <param name="context">The context type of the request.</param>
	/// <param name="registrations">The registrations, in the order of registration.</param>
	/// <param name="blocks">The blocks, in the order declared.</param>
	/// <returns>Every registration once, whether it handles <paramref name="context"/> or not.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<SshMiddlewareRegistration> Of(
		Type context,
		IReadOnlyList<SshMiddlewareRegistration> registrations,
		IReadOnlyList<SshMiddlewareBlockPlacement> blocks)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(registrations);
		ArgumentNullException.ThrowIfNull(blocks);
		List<SshMiddlewareRegistration> ordered = [];

		foreach (string name in blocks.Where(block => block.Context.Type.IsAssignableFrom(context)).SelectMany(static block => block.Names))
		{
			ordered.AddRange(registrations.Where(registration => registration.Name == name && !ordered.Contains(registration)));
		}

		ordered.AddRange(registrations.Where(registration => !ordered.Contains(registration)));

		return ordered;
	}

	/// <summary>Finds what is wrong with the registrations and blocks of one host.</summary>
	/// <param name="registrations">The registrations.</param>
	/// <param name="blocks">The blocks.</param>
	/// <param name="contexts">The context types of the libraries, and any other one that is run.</param>
	/// <returns>One text for each mistake; empty when the host can start.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> Check(
		IReadOnlyList<SshMiddlewareRegistration> registrations,
		IReadOnlyList<SshMiddlewareBlockPlacement> blocks,
		IReadOnlyList<SshMiddlewareContextType> contexts)
	{
		ArgumentNullException.ThrowIfNull(registrations);
		ArgumentNullException.ThrowIfNull(blocks);
		ArgumentNullException.ThrowIfNull(contexts);
		List<string> failures = [];
		SshMiddlewareContextType[] all = [.. contexts.Concat(blocks.Select(static block => block.Context)).DistinctBy(static context => context.Type)];
		List<(string Name, Type Context)> placed = [];

		foreach (SshMiddlewareBlockPlacement block in blocks)
		{
			foreach (string name in block.Names)
			{
				SshMiddlewareRegistration? registration = registrations.FirstOrDefault(item => item.Name == name);

				if (registration is null)
				{
					failures.Add($"The block of {block.Context.Type.Name} places '{name}', which nothing registers.");
				}
				else if (!all.Any(context => context.Type.IsAssignableFrom(block.Context.Type) && context.IsHandledBy(registration.Middleware)))
				{
					failures.Add($"The middleware '{name}' is placed in the block of {block.Context.Type.Name}, which it does not handle.");
				}

				if (placed.Any(other => other.Name == name && Overlap(other.Context, block.Context.Type)))
				{
					failures.Add($"The middleware '{name}' is placed twice in blocks that overlap, so it would run twice.");
				}

				placed.Add((name, block.Context.Type));
			}
		}

		foreach (SshMiddlewareRegistration registration in registrations)
		{
			Type[] handled = [.. all.Where(context => context.IsHandledBy(registration.Middleware)).Select(static context => context.Type)];
			string type = registration.Middleware.GetType().FullName ?? registration.Middleware.GetType().Name;

			foreach (Type derived in handled)
			{
				failures.AddRange(handled
					.Where(other => other != derived && other.IsAssignableFrom(derived))
					.Select(other => $"The middleware '{registration.Name}' of class {type} handles both {derived.Name} and its base {other.Name}, so it would run twice."));
			}

			if (registration.ByClass
				&& registrations.Any(other => !other.ByClass && other.Middleware.GetType() == registration.Middleware.GetType()))
			{
				failures.Add($"The class {type} is placed by its class and registered by name too, so it would run twice. Place it by its name.");
			}
		}

		return failures;
	}

	/// <summary>Finds the registrations that no pipeline of a host would run.</summary>
	/// <param name="registrations">The registrations.</param>
	/// <param name="blocks">The blocks.</param>
	/// <param name="contexts">The context types of the libraries and those added to the host.</param>
	/// <returns>One text for each registration that handles none of them; empty when every one can run.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> Unhandled(
		IReadOnlyList<SshMiddlewareRegistration> registrations,
		IReadOnlyList<SshMiddlewareBlockPlacement> blocks,
		IReadOnlyList<SshMiddlewareContextType> contexts)
	{
		ArgumentNullException.ThrowIfNull(registrations);
		ArgumentNullException.ThrowIfNull(blocks);
		ArgumentNullException.ThrowIfNull(contexts);
		SshMiddlewareContextType[] all = [.. contexts, .. blocks.Select(static block => block.Context)];

		return
		[
			.. registrations
				.Where(registration => !all.Any(context => context.IsHandledBy(registration.Middleware)))
				.Select(static registration =>
					$"The middleware '{registration.Name}' handles no context type the host knows, so it would never run. Add its context type to the host."),
		];
	}

	private static bool Overlap(Type left, Type right) => left.IsAssignableFrom(right) || right.IsAssignableFrom(left);
}
