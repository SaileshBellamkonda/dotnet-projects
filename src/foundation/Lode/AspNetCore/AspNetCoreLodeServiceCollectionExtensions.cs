// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Registers Lode with an application.
/// </summary>
public static class AspNetCoreLodeServiceCollectionExtensions
{
	/// <summary>Registers the options, the limits and the serializer metadata.</summary>
	/// <param name="services">The services.</param>
	/// <param name="context">The context that holds the metadata of the types bound and written.</param>
	/// <param name="configure">Changes the options.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddLode(this IServiceCollection services, LodeSerializerContext context, Action<LodeAspNetCoreOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(context);
		if (services.FirstOrDefault(s => s.ServiceType == typeof(LodeAspNetCoreOptions))?.ImplementationInstance is not LodeAspNetCoreOptions options)
		{
			options = new LodeAspNetCoreOptions();
			services.AddSingleton(options);
			MvcSupport.Register(services);
		}

		options.SerializerContexts.Add(context);
		configure?.Invoke(options);
		return services;
	}

	/// <summary>Changes the Lode options for the endpoints of a builder.</summary>
	/// <typeparam name="TBuilder">The type of the builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">Changes a copy of the options of the application, for each request.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	public static TBuilder WithLodeOptions<TBuilder>(this TBuilder builder, Action<LodeAspNetCoreOptions> configure)
		where TBuilder : IEndpointConventionBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		builder.Add(endpoint => endpoint.Metadata.Add(new LodeEndpointOptions(configure)));
		return builder;
	}
}
