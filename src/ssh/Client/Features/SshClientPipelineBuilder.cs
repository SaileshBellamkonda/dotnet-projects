// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Protocol.Middleware;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Features;

// The blocks a UseMiddleware call declares. Specification: none (GoldBull design).
internal sealed class SshClientPipelineBuilder(ISshClientBuilder builder) : ISshClientPipelineBuilder
{
	public ISshClientPipelineBuilder ForAll(Action<ISshClientMiddlewareBlock<SshClientContext>> configure) => For(configure);

	public ISshClientPipelineBuilder For<TContext>(Action<ISshClientMiddlewareBlock<TContext>> configure)
		where TContext : SshClientContext
	{
		ArgumentNullException.ThrowIfNull(configure);
		SshMiddlewareBlockPlacement placement = new(SshMiddlewareContextType.Of<TContext>(static middleware => middleware is ISshClientMiddleware<TContext>));
		SshClientSetup.For(builder.Services).AddBlock(builder.Name, placement);
		configure(new Block<TContext>(builder, placement));

		return this;
	}

	private sealed class Block<TContext>(ISshClientBuilder builder, SshMiddlewareBlockPlacement placement) : ISshClientMiddlewareBlock<TContext>
		where TContext : SshClientContext
	{
		public ISshClientMiddlewareBlock<TContext> Use<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TMiddleware>()
			where TMiddleware : class, ISshClientMiddleware<TContext>
		{
			Type type = typeof(TMiddleware);
			string key = type.FullName ?? type.Name;
			SshClientMiddlewareByClass.Register<TMiddleware>(builder, type.Assembly.GetName().Name ?? key, key);
			placement.Add(key);

			return this;
		}

		public ISshClientMiddlewareBlock<TContext> Use(string name)
		{
			placement.Add(name);

			return this;
		}
	}
}

// Not nested in the block: the factory of one class has to be one method, whatever block places it.
internal static class SshClientMiddlewareByClass
{
	public static void Register<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TMiddleware>(
		ISshClientBuilder builder,
		string owner,
		string key)
		where TMiddleware : class, ISshClientMiddleware
	{
		Func<IServiceProvider, ISshClientMiddleware> factory = static provider =>
			provider.GetService<TMiddleware>() ?? ActivatorUtilities.CreateInstance<TMiddleware>(provider);

		if (SshFeatureOperations.Add(builder, owner, SshFeatureSeams.CLIENT_MIDDLEWARE, key, SshFeatureScope.Builder))
		{
			SshClientMiddlewareKey service = new(builder.Name, key);
			SshClientSetup.For(builder.Services).AddMiddleware(
				builder.Services,
				service,
				ServiceDescriptor.KeyedSingleton<ISshClientMiddleware>(service, (provider, _) => factory(provider)),
				byClass: true);
		}
	}
}
