// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Features;

/// <summary>The key one authentication method of one client is registered under.</summary>
internal sealed record SshClientMethodKey(string? Client, string Method);

/// <summary>The key one middleware of one client is registered under.</summary>
internal sealed record SshClientMiddlewareKey(string? Client, string Name);

/// <summary>What the start-up check of the clients hangs on.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The options factory makes it.")]
internal sealed class SshClientStartupOptions;

/// <summary>Stops the host at start while a middleware of a client cannot be made or placed.</summary>
internal sealed class SshClientStartupCheck(SshClientSetup setup, IServiceProvider provider) : IValidateOptions<SshClientStartupOptions>
{
	public ValidateOptionsResult Validate(string? name, SshClientStartupOptions options)
	{
		List<string> failures = [];
		SshClientMiddlewarePipelines pipelines = provider.GetRequiredService<SshClientMiddlewarePipelines>();

		foreach (string? client in setup.ClientsWithMiddleware)
		{
			pipelines.Check(client, failures);
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}

/// <summary>The clients of one service collection and the order of their authentication methods and middleware.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshClientSetup
{
	private readonly HashSet<string> _clients = new(StringComparer.Ordinal);
	private readonly List<(SshClientMethodKey Key, ServiceDescriptor Service)> _methods = [];
	private readonly List<(SshClientMiddlewareKey Key, bool ByClass, ServiceDescriptor Service)> _middleware = [];
	private readonly List<(string? Client, SshMiddlewareBlockPlacement Block)> _blocks = [];
	private readonly List<(string? Client, SshMiddlewareContextType Context)> _contexts = [];
	private bool _unnamed;

	public IReadOnlyList<string?> ClientsWithMiddleware =>
		[.. _middleware.Select(static item => item.Key.Client).Concat(_blocks.Select(static item => item.Client)).Distinct()];

	public static SshClientSetup For(IServiceCollection services)
	{
		if (services.FirstOrDefault(static service => !service.IsKeyedService && service.ServiceType == typeof(SshClientSetup))
			?.ImplementationInstance is SshClientSetup setup)
		{
			return setup;
		}

		setup = new SshClientSetup();
		services.AddSingleton(setup);
		services.AddSingleton(provider => new SshClientMiddlewarePipelines(setup, provider));
		services.AddSingleton<IValidateOptions<SshClientStartupOptions>>(provider => new SshClientStartupCheck(setup, provider));
		services.AddOptions<SshClientStartupOptions>().ValidateOnStart();

		return setup;
	}

	/// <summary>Notes a client and says whether it is new.</summary>
	public bool TryAddClient(string? name)
	{
		if (name is not null)
		{
			return _clients.Add(name);
		}

		bool added = !_unnamed;
		_unnamed = true;

		return added;
	}

	public void AddMethod(IServiceCollection services, SshClientMethodKey key, ServiceDescriptor service)
	{
		services.Add(service);
		_methods.Add((key, service));
	}

	public void RemoveMethod(IServiceCollection services, SshClientMethodKey key)
	{
		foreach ((SshClientMethodKey Key, ServiceDescriptor Service) method in _methods.Where(method => method.Key == key).ToArray())
		{
			services.Remove(method.Service);
			_methods.Remove(method);
		}
	}

	public void AddMiddleware(IServiceCollection services, SshClientMiddlewareKey key, ServiceDescriptor service, bool byClass = false)
	{
		services.Add(service);
		_middleware.Add((key, byClass, service));
	}

	public void RemoveMiddleware(IServiceCollection services, SshClientMiddlewareKey key)
	{
		foreach ((SshClientMiddlewareKey Key, bool ByClass, ServiceDescriptor Service) item in _middleware.Where(item => item.Key == key).ToArray())
		{
			services.Remove(item.Service);
			_middleware.Remove(item);
		}
	}

	public IReadOnlyList<(string Key, bool ByClass, Func<object> Make)> Middleware(IServiceProvider provider, string? client) =>
	[
		.. _middleware
			.Where(item => item.Key.Client == client)
			.Select(item => (item.Key.Name, item.ByClass, (Func<object>)(() => provider.GetRequiredKeyedService<ISshClientMiddleware>(item.Key)))),
	];

	public void AddContext(string? client, SshMiddlewareContextType context) => _contexts.Add((client, context));

	public IReadOnlyList<SshMiddlewareContextType> Contexts(string? client) =>
		[.. _contexts.Where(context => context.Client == client).Select(static context => context.Context)];

	public void AddBlock(string? client, SshMiddlewareBlockPlacement block) => _blocks.Add((client, block));

	public IReadOnlyList<SshMiddlewareBlockPlacement> Blocks(string? client) =>
		[.. _blocks.Where(block => block.Client == client).Select(static block => block.Block)];

	public IReadOnlyList<ISshClientAuthenticationMethod> Methods(IServiceProvider provider, string? client) =>
	[
		.. _methods
			.Where(method => method.Key.Client == client)
			.Select(method => provider.GetRequiredKeyedService<ISshClientAuthenticationMethod>(method.Key)),
	];
}
