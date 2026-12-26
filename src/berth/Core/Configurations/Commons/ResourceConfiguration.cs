// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Security.Cryptography;
	using System.Text.Json;
	using System.Text.Json.Serialization;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;

	using JetBrains.Annotations;

	using Microsoft.Extensions.Logging;

	/// <inheritdoc cref="IResourceConfiguration{TCreateResourceEntity}" />
	[PublicAPI]
	public class ResourceConfiguration<TCreateResourceEntity> : IResourceConfiguration<TCreateResourceEntity>
	{
		// A builder fills the members that are not nullable when it initializes, merges and validates the
		// configuration. A bare instance holds null there and is only the input of a merge.

		/// <summary>
		/// Initializes a new instance of the <see cref="ResourceConfiguration{TCreateResourceEntity}" /> class.
		/// </summary>
		/// <param name="runtime">The name of the container runtime.</param>
		/// <param name="labels">The test session id.</param>
		/// <param name="parameterModifiers">A list of low level modifications of the resource entity.</param>
		/// <param name="reuse">A value indicating whether to reuse an existing resource configuration or not.</param>
		/// <param name="reuseHashProvider">A function to override the reuse hash calculation, or <c>null</c> to use the default SHA-1-based implementation.</param>
		/// <param name="logger">The logger.</param>
		public ResourceConfiguration(
			string? runtime = null,
			IReadOnlyDictionary<string, string>? labels = null,
			IReadOnlyList<Action<TCreateResourceEntity>>? parameterModifiers = null,
			bool? reuse = null,
			Func<IResourceConfiguration<TCreateResourceEntity>, string>? reuseHashProvider = null,
			ILogger? logger = null)
		{
			SessionId = labels != null && labels.TryGetValue(ResourceReaper.ResourceReaperSessionLabel, out var resourceReaperSessionId) && Guid.TryParseExact(resourceReaperSessionId, "D", out var sessionId) ? sessionId : Guid.Empty;
			Runtime = runtime;
			Labels = labels!;
			ParameterModifiers = parameterModifiers!;
			Reuse = reuse;
			ReuseHashProvider = reuseHashProvider;
			Logger = logger!;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ResourceConfiguration{TCreateResourceEntity}" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		protected ResourceConfiguration(IResourceConfiguration<TCreateResourceEntity> resourceConfiguration)
			: this(new ResourceConfiguration<TCreateResourceEntity>(), resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ResourceConfiguration{TCreateResourceEntity}" /> class.
		/// </summary>
		/// <param name="oldValue">The old Docker resource configuration.</param>
		/// <param name="newValue">The new Docker resource configuration.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "Only the constructors of derived configurations call this, with their own instances.")]
		protected ResourceConfiguration(IResourceConfiguration<TCreateResourceEntity> oldValue, IResourceConfiguration<TCreateResourceEntity> newValue)
			: this(
				runtime: BuildConfiguration.Combine(oldValue.Runtime, newValue.Runtime),
				labels: BuildConfiguration.Combine(oldValue.Labels, newValue.Labels),
				parameterModifiers: BuildConfiguration.Combine(oldValue.ParameterModifiers, newValue.ParameterModifiers),
				reuse: (oldValue.Reuse.HasValue && oldValue.Reuse.Value) || (newValue.Reuse.HasValue && newValue.Reuse.Value),
				reuseHashProvider: BuildConfiguration.Combine(oldValue.ReuseHashProvider, newValue.ReuseHashProvider),
				logger: BuildConfiguration.Combine(oldValue.Logger, newValue.Logger))
		{
		}

		/// <inheritdoc />
		[JsonIgnore]
		public Guid SessionId { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public string? Runtime { get; }

		/// <inheritdoc />
		[JsonConverter(typeof(JsonIgnoreRuntimeResourceLabels))]
		public IReadOnlyDictionary<string, string> Labels { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public IReadOnlyList<Action<TCreateResourceEntity>> ParameterModifiers { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public bool? Reuse { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public Func<IResourceConfiguration<TCreateResourceEntity>, string>? ReuseHashProvider { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public ILogger Logger { get; } = null!;

		/// <inheritdoc />
		[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The hash identifies a reusable resource and protects nothing; another algorithm would stop matching existing ones.")]
		public virtual string GetReuseHash()
		{
			if (ReuseHashProvider != null)
			{
				return ReuseHashProvider(this);
			}

			var jsonUtf8Bytes = JsonSerializer.SerializeToUtf8Bytes(this, GetType(), DefaultJsonSerializerOptions.Instance);

			return Convert.ToBase64String(SHA1.HashData(jsonUtf8Bytes));
		}
	}
}
