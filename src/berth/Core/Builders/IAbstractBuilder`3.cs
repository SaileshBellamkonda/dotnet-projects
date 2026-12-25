// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System;
	using System.Collections.Generic;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;

	using JetBrains.Annotations;

	using Microsoft.Extensions.Logging;

	/// <summary>
	/// A fluent Docker resource builder.
	/// </summary>
	/// <typeparam name="TBuilderEntity">The builder entity.</typeparam>
	/// <typeparam name="TResourceEntity">The resource entity.</typeparam>
	/// <typeparam name="TCreateResourceEntity">The underlying resource entity.</typeparam>
	[PublicAPI]
	public interface IAbstractBuilder<out TBuilderEntity, out TResourceEntity, TCreateResourceEntity>
	{
		/// <summary>
		/// Sets the container runtime.
		/// </summary>
		/// <remarks>
		/// The library uses the runtime the <c>BERTH_RUNTIME</c> environment variable names, or else <c>docker</c>.
		/// The <c>docker</c> runtime reaches the engine of <c>DOCKER_HOST</c> or of the current Docker context.
		/// </remarks>
		/// <param name="runtime">The name of the runtime, compared without case. Registered: <c>docker</c>.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		/// <exception cref="ArgumentException">Thrown when no runtime has the name.</exception>
		[PublicAPI]
		TBuilderEntity WithRuntime(string runtime);

		/// <summary>
		/// Cleans up the Docker resource after the tests are finished.
		/// </summary>
		/// <param name="cleanUp">Determines whether the <see cref="ResourceReaper" /> removes the Docker resource after the tests are finished or not.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithCleanUp(bool cleanUp);

		/// <summary>
		/// Reuses an existing Docker resource.
		/// </summary>
		/// <remarks>
		/// If reuse is enabled, Testcontainers will label the resource with a hash value
		/// according to the respective build/resource configuration. When Testcontainers finds a
		/// matching resource, it will reuse this resource instead of creating a new one. Enabling
		/// reuse will disable the resource reaper, meaning the resource will not be cleaned up
		/// after the tests are finished.
		///
		/// This is an <b>experimental</b> feature. Reuse does not take all builder
		/// configurations into account when calculating the hash value. There might be configurations
		/// where Testcontainers is not, or not yet, able to find a matching resource and
		/// recreate the resource.
		/// </remarks>
		/// <param name="reuse">Determines whether to reuse an existing resource configuration or not.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithReuse(bool reuse);

		/// <summary>
		/// Reuses an existing Docker resource with a custom reuse hash.
		/// </summary>
		/// <remarks>
		/// If reuse is enabled, Testcontainers will label the resource with a hash value
		/// according to the respective build/resource configuration. When Testcontainers finds a
		/// matching resource, it will reuse this resource instead of creating a new one. Enabling
		/// reuse will disable the resource reaper, meaning the resource will not be cleaned up
		/// after the tests are finished.
		///
		/// This is an <b>experimental</b> feature. Reuse does not take all builder
		/// configurations into account when calculating the hash value. There might be configurations
		/// where Testcontainers is not, or not yet, able to find a matching resource and
		/// recreate the resource.
		/// </remarks>
		/// <param name="reuseHashProvider">A function that receives the resource configuration and returns the reuse hash, replacing the default SHA-1-based implementation.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithReuse(Func<IResourceConfiguration<TCreateResourceEntity>, string>? reuseHashProvider);

		/// <summary>
		/// Adds user-defined metadata to the Docker resource.
		/// </summary>
		/// <param name="name">The label name.</param>
		/// <param name="value">The label value.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithLabel(string name, string value);

		/// <summary>
		/// Adds user-defined metadata to the Docker resource.
		/// </summary>
		/// <param name="labels">A dictionary of environment variables.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithLabel(IReadOnlyDictionary<string, string> labels);

		/// <summary>
		/// Allows low level modifications of the resource entity after the builder configuration has been applied. Multiple low level modifications will be executed in order of insertion.
		/// </summary>
		/// <remarks>
		/// This API is intended for special use cases only. We do not recommend using it and cannot maintain backwards compatibility.
		/// </remarks>
		/// <param name="parameterModifier">The action that invokes modifying the resource entity instance.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithCreateParameterModifier(Action<TCreateResourceEntity> parameterModifier);

		/// <summary>
		/// Sets the logger.
		/// </summary>
		/// <param name="logger">The logger.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithLogger(ILogger logger);

		/// <summary>
		/// Builds an instance of <typeparamref name="TResourceEntity" /> with the given resource configuration.
		/// </summary>
		/// <returns>A configured instance of <typeparamref name="TResourceEntity" />.</returns>
		/// <exception cref="ArgumentException">Thrown when a mandatory Docker resource configuration is not set.</exception>
		[PublicAPI]
		TResourceEntity Build();
	}
}
