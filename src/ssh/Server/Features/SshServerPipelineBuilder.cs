// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Protocol.Middleware;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Features;

// The blocks a UseMiddleware call declares. Specification: none (GoldBull design).
internal sealed class SshServerPipelineBuilder(ISshServerBuilder builder) : ISshServerPipelineBuilder
{
	public ISshServerPipelineBuilder ForAll(Action<ISshServerMiddlewareBlock<SshServerContext>> configure) => For(configure);

	public ISshServerPipelineBuilder For<TContext>(Action<ISshServerMiddlewareBlock<TContext>> configure)
		where TContext : SshServerContext
	{
		ArgumentNullException.ThrowIfNull(configure);
		SshMiddlewareBlockPlacement placement = new(SshMiddlewareContextType.Of<TContext>(static middleware => middleware is ISshServerMiddleware<TContext>));
		SshServerSetup.ForWriting(builder.Services).AddBlock(builder.Name, placement);
		configure(new Block<TContext>(builder, placement));

		return this;
	}

	private sealed class Block<TContext>(ISshServerBuilder builder, SshMiddlewareBlockPlacement placement) : ISshServerMiddlewareBlock<TContext>
		where TContext : SshServerContext
	{
		public ISshServerMiddlewareBlock<TContext> Use<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TMiddleware>()
			where TMiddleware : class, ISshServerMiddleware<TContext>
		{
			Type type = typeof(TMiddleware);
			string key = type.FullName ?? type.Name;
			SshServerMiddlewareByClass.Register<TMiddleware>(builder, type.Assembly.GetName().Name ?? key, key);
			placement.Add(key);

			return this;
		}

		public ISshServerMiddlewareBlock<TContext> Use(string name)
		{
			placement.Add(name);

			return this;
		}
	}
}

// Not nested in the block: the factory of one class has to be one method, whatever block places it.
internal static class SshServerMiddlewareByClass
{
	public static void Register<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TMiddleware>(
		ISshServerBuilder builder,
		string owner,
		string key)
		where TMiddleware : class, ISshServerMiddleware
	{
		static ISshServerMiddleware Create(IServiceProvider provider) =>
			provider.GetService<TMiddleware>() ?? ActivatorUtilities.CreateInstance<TMiddleware>(provider);

		if (SshFeatureOperations.Add(builder, owner, SshFeatureSeams.SERVER_MIDDLEWARE, key, SshFeatureScope.Builder))
		{
			SshServerSetup setup = SshServerSetup.ForWriting(builder.Services);
			setup.Register<ISshServerMiddleware>(builder.Services, builder.Name, SshFeatureSeams.SERVER_MIDDLEWARE, key, Create);
			setup.NoteByClass(builder.Name, key);
		}
	}
}
