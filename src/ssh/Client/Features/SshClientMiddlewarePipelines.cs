// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Protocol.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// The composed middleware pipelines of the clients of a container: one for each name and context type.
/// </summary>
/// <remarks>
/// <para>
/// It is a service of the container. A library that judges a kind of request of its own derives a context from one of the
/// stable ones and asks for the pipeline of it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshClientMiddlewarePipelines
{
	private readonly SshMiddlewareContextType[] _contexts =
	[
		SshMiddlewareContextType.Of<SshClientContext>(static middleware => middleware is ISshClientMiddleware<SshClientContext>),
		SshMiddlewareContextType.Of<SshConnectMiddlewareContext>(static middleware => middleware is ISshClientMiddleware<SshConnectMiddlewareContext>),
		SshMiddlewareContextType.Of<SshOperationMiddlewareContext>(static middleware => middleware is ISshClientMiddleware<SshOperationMiddlewareContext>),
		SshMiddlewareContextType.Of<SshClientCommandMiddlewareContext>(static middleware => middleware is ISshClientMiddleware<SshClientCommandMiddlewareContext>),
		SshMiddlewareContextType.Of<SshClientShellMiddlewareContext>(static middleware => middleware is ISshClientMiddleware<SshClientShellMiddlewareContext>),
		SshMiddlewareContextType.Of<SshClientSubsystemMiddlewareContext>(static middleware => middleware is ISshClientMiddleware<SshClientSubsystemMiddlewareContext>),
		SshMiddlewareContextType.Of<SshClientForwardingMiddlewareContext>(static middleware => middleware is ISshClientMiddleware<SshClientForwardingMiddlewareContext>),
	];

	private readonly ConcurrentDictionary<(string? Name, Type Context), object> _composed = new();
	private readonly SshClientSetup _setup;
	private readonly IServiceProvider _provider;

	internal SshClientMiddlewarePipelines(SshClientSetup setup, IServiceProvider provider)
	{
		_setup = setup;
		_provider = provider;
	}

	/// <summary>Gets the pipeline of a context type, composed once.</summary>
	/// <typeparam name="TContext">The context type of the requests.</typeparam>
	/// <param name="clientName">The name of the client, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The pipeline; empty when no middleware handles the context type.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the registrations do not allow the pipeline.</exception>
	public SshMiddlewarePipeline<TContext> For<TContext>(string? clientName = null)
		where TContext : SshClientContext =>
		(SshMiddlewarePipeline<TContext>)_composed.GetOrAdd(
			(clientName, typeof(TContext)),
			static (key, pipelines) => pipelines.Compose<TContext>(key.Name),
			this);

	/// <summary>Gets whether a client has any middleware, of whatever context.</summary>
	/// <param name="clientName">The name of the client; <see langword="null"/> for the unnamed one.</param>
	/// <returns><see langword="true"/> when at least one middleware is registered.</returns>
	public bool HasMiddleware(string? clientName = null) => Items(clientName).Count > 0;

	/// <summary>Makes every middleware of one client and says what stops it from starting.</summary>
	internal void Check(string? name, List<string> failures)
	{
		List<SshMiddlewareRegistration> registrations = [];

		foreach ((string key, bool byClass, Func<object> make) in Items(name))
		{
			try
			{
				registrations.Add(new SshMiddlewareRegistration(key, make(), byClass));
			}
#pragma warning disable CA1031 // Whatever a factory throws, the start fails and names the registration.
			catch (Exception exception)
#pragma warning restore CA1031
			{
				failures.Add($"The factory of the middleware '{key}' failed with {exception.GetType().Name}.");
			}
		}

		if (registrations.Count == Items(name).Count)
		{
			failures.AddRange(SshMiddlewareOrder.Check(registrations, Blocks(name), Known(name)));
			failures.AddRange(SshMiddlewareOrder.Unhandled(registrations, Blocks(name), Known(name)));
		}
	}

	private static SshMiddlewareStep<TContext>? Step<TContext>(SshMiddlewareRegistration registration)
		where TContext : SshClientContext
	{
		return registration.Middleware is ISshClientMiddleware<TContext> exact
			? new SshMiddlewareStep<TContext>(registration.Name, exact.InvokeAsync)
			: registration.Middleware is ISshClientMiddleware<SshOperationMiddlewareContext> common && typeof(SshOperationMiddlewareContext).IsAssignableFrom(typeof(TContext))
				? Over<TContext, SshOperationMiddlewareContext>(registration.Name, common)
				: registration.Middleware is ISshClientMiddleware<SshClientContext> any
					? Over<TContext, SshClientContext>(registration.Name, any)
			: null;
	}

	// The interface is invariant, so a middleware over a base context is wrapped: its next takes the base type.
	private static SshMiddlewareStep<TContext> Over<TContext, TBase>(string name, ISshClientMiddleware<TBase> middleware)
		where TContext : SshClientContext
		where TBase : SshClientContext =>
		new(name, (context, next, cancellationToken) => middleware.InvokeAsync(
			(TBase)(object)context,
			(passed, token) => next((TContext)(object)passed, token),
			cancellationToken));

	private SshMiddlewarePipeline<TContext> Compose<TContext>(string? name)
		where TContext : SshClientContext
	{
		SshMiddlewareRegistration[] registrations = [.. Items(name).Select(static item => new SshMiddlewareRegistration(item.Key, item.Make(), item.ByClass))];
		IReadOnlyList<SshMiddlewareBlockPlacement> blocks = Blocks(name);
		IReadOnlyList<string> failures = SshMiddlewareOrder.Check(
			registrations,
			blocks,
			[.. Known(name), SshMiddlewareContextType.Of<TContext>(static middleware => middleware is ISshClientMiddleware<TContext>)]);

		if (failures.Count > 0)
		{
			throw new InvalidOperationException(string.Join(' ', failures));
		}

		return new SshMiddlewarePipeline<TContext>(
			SshMiddlewareOrder.Of(typeof(TContext), registrations, blocks).Select(Step<TContext>).OfType<SshMiddlewareStep<TContext>>(),
			_provider.GetService<TimeProvider>(),
			_provider.GetService<ILogger<SshClientMiddlewarePipelines>>());
	}

	private IReadOnlyList<(string Key, bool ByClass, Func<object> Make)> Items(string? name) => _setup.Middleware(_provider, name);

	private SshMiddlewareContextType[] Known(string? name) => [.. _contexts, .. _setup.Contexts(name)];

	private IReadOnlyList<SshMiddlewareBlockPlacement> Blocks(string? name) => _setup.Blocks(name);
}
