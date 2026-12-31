// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The composed middleware pipelines of the servers of a container: one for each name and context type.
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
public sealed class SshServerMiddlewarePipelines
{
	private readonly SshMiddlewareContextType[] _contexts =
	[
		SshMiddlewareContextType.Of<SshServerContext>(static middleware => middleware is ISshServerMiddleware<SshServerContext>),
		SshMiddlewareContextType.Of<SshConnectionMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshConnectionMiddlewareContext>),
		SshMiddlewareContextType.Of<SshRequestMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshRequestMiddlewareContext>),
		SshMiddlewareContextType.Of<SshLoginMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshLoginMiddlewareContext>),
		SshMiddlewareContextType.Of<SshCommandMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshCommandMiddlewareContext>),
		SshMiddlewareContextType.Of<SshShellMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshShellMiddlewareContext>),
		SshMiddlewareContextType.Of<SshSubsystemMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshSubsystemMiddlewareContext>),
		SshMiddlewareContextType.Of<SshForwardingMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshForwardingMiddlewareContext>),
		SshMiddlewareContextType.Of<SshResumeMiddlewareContext>(static middleware => middleware is ISshServerMiddleware<SshResumeMiddlewareContext>),
	];

	private readonly ConcurrentDictionary<(string? Name, Type Context), object> _composed = new();
	private readonly SshServerSetup _setup;
	private readonly IServiceProvider _provider;

	internal SshServerMiddlewarePipelines(SshServerSetup setup, IServiceProvider provider)
	{
		_setup = setup;
		_provider = provider;
	}

	/// <summary>Gets the pipeline of a context type, composed once.</summary>
	/// <typeparam name="TContext">The context type of the requests.</typeparam>
	/// <param name="serverName">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The pipeline; empty when no middleware handles the context type.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the registrations do not allow the pipeline.</exception>
	public SshMiddlewarePipeline<TContext> For<TContext>(string? serverName = null)
		where TContext : SshServerContext =>
		(SshMiddlewarePipeline<TContext>)_composed.GetOrAdd(
			(serverName, typeof(TContext)),
			static (key, pipelines) => pipelines.Compose<TContext>(key.Name),
			this);

	/// <summary>Makes every middleware of one server and says what stops it from starting.</summary>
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
		where TContext : SshServerContext
	{
		return registration.Middleware is ISshServerMiddleware<TContext> exact
			? new SshMiddlewareStep<TContext>(registration.Name, exact.InvokeAsync)
			: registration.Middleware is ISshServerMiddleware<SshRequestMiddlewareContext> common && typeof(SshRequestMiddlewareContext).IsAssignableFrom(typeof(TContext))
				? Over<TContext, SshRequestMiddlewareContext>(registration.Name, common)
				: registration.Middleware is ISshServerMiddleware<SshServerContext> any
					? Over<TContext, SshServerContext>(registration.Name, any)
			: null;
	}

	// The interface is invariant, so a middleware over a base context is wrapped: its next takes the base type.
	private static SshMiddlewareStep<TContext> Over<TContext, TBase>(string name, ISshServerMiddleware<TBase> middleware)
		where TContext : SshServerContext
		where TBase : SshServerContext =>
		new(name, (context, next, cancellationToken) => middleware.InvokeAsync(
			(TBase)(object)context,
			(passed, token) => next((TContext)(object)passed, token),
			cancellationToken));

	private SshMiddlewarePipeline<TContext> Compose<TContext>(string? name)
		where TContext : SshServerContext
	{
		SshMiddlewareRegistration[] registrations = [.. Items(name).Select(static item => new SshMiddlewareRegistration(item.Key, item.Make(), item.ByClass))];
		IReadOnlyList<SshMiddlewareBlockPlacement> blocks = Blocks(name);
		IReadOnlyList<string> failures = SshMiddlewareOrder.Check(
			registrations,
			blocks,
			[.. Known(name), SshMiddlewareContextType.Of<TContext>(static middleware => middleware is ISshServerMiddleware<TContext>)]);

		if (failures.Count > 0)
		{
			throw new InvalidOperationException(string.Join(' ', failures));
		}

		return new SshMiddlewarePipeline<TContext>(
			SshMiddlewareOrder.Of(typeof(TContext), registrations, blocks).Select(Step<TContext>).OfType<SshMiddlewareStep<TContext>>(),
			_provider.GetService<TimeProvider>(),
			_provider.GetService<ILogger<SshServerMiddlewarePipelines>>());
	}

	private IReadOnlyList<(string Key, bool ByClass, Func<object> Make)> Items(string? name) =>
	[
		.. _setup.Factories<ISshServerMiddleware>(_provider, name, SshFeatureSeams.SERVER_MIDDLEWARE)
			.Select(item => (item.Key, _setup.IsByClass(name, item.Key), (Func<object>)item.Make)),
	];

	private SshMiddlewareContextType[] Known(string? name) => [.. _contexts, .. _setup.Contexts(name)];

	private IReadOnlyList<SshMiddlewareBlockPlacement> Blocks(string? name) => _setup.Blocks(name);
}
