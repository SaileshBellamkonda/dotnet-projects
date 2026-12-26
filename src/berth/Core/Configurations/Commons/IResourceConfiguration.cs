// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Collections.Generic;

	using JetBrains.Annotations;

	using Microsoft.Extensions.Logging;

	/// <summary>
	/// A resource configuration.
	/// </summary>
	/// <typeparam name="TCreateResourceEntity">The underlying resource entity.</typeparam>
	[PublicAPI]
	public interface IResourceConfiguration<TCreateResourceEntity>
	{
		/// <summary>
		/// Gets the test session id.
		/// </summary>
		Guid SessionId { get; }

		/// <summary>
		/// Gets the name of the container runtime, or <see langword="null" /> for the default runtime.
		/// </summary>
		string? Runtime { get; }

		/// <summary>
		/// Gets a list of labels.
		/// </summary>
		IReadOnlyDictionary<string, string> Labels { get; }

		/// <summary>
		/// Gets a list of low level modifications of the resource entity.
		/// </summary>
		IReadOnlyList<Action<TCreateResourceEntity>> ParameterModifiers { get; }

		/// <summary>
		/// Gets a value indicating whether to reuse an existing resource configuration or not.
		/// </summary>
		bool? Reuse { get; }

		/// <summary>
		/// Gets a function to override the reuse hash calculation, or <c>null</c> to use the default SHA-1-based implementation.
		/// </summary>
		Func<IResourceConfiguration<TCreateResourceEntity>, string>? ReuseHashProvider { get; }

		/// <summary>
		/// Gets the logger.
		/// </summary>
		ILogger Logger { get; }

		/// <summary>
		/// Gets the reuse hash.
		/// </summary>
		string GetReuseHash();
	}
}
