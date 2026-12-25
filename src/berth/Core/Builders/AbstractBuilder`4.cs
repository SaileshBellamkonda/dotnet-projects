// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System;
	using System.Collections.Generic;
	using System.Text;

	using GoldBull.Berth.Clients;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Runtimes.Cli;

	using JetBrains.Annotations;

	using Microsoft.Extensions.Logging;

	/// <summary>
	/// An abstract fluent Docker resource builder.
	/// </summary>
	/// <typeparam name="TBuilderEntity">The builder entity.</typeparam>
	/// <typeparam name="TResourceEntity">The resource entity.</typeparam>
	/// <typeparam name="TCreateResourceEntity">The underlying resource entity.</typeparam>
	/// <typeparam name="TConfigurationEntity">The configuration entity.</typeparam>
	[PublicAPI]
	public abstract class AbstractBuilder<TBuilderEntity, TResourceEntity, TCreateResourceEntity, TConfigurationEntity> : IAbstractBuilder<TBuilderEntity, TResourceEntity, TCreateResourceEntity>
		where TBuilderEntity : IAbstractBuilder<TBuilderEntity, TResourceEntity, TCreateResourceEntity>
		where TConfigurationEntity : IResourceConfiguration<TCreateResourceEntity>
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="AbstractBuilder{TBuilderEntity, TResourceEntity, TCreateResourceEntity, TConfigurationEntity}" /> class.
		/// </summary>
		/// <param name="dockerResourceConfiguration">The Docker resource configuration.</param>
		protected AbstractBuilder(TConfigurationEntity dockerResourceConfiguration)
		{
		}

		/// <summary>
		/// Gets the Docker resource configuration.
		/// </summary>
		protected abstract TConfigurationEntity DockerResourceConfiguration { get; }

		/// <inheritdoc />
		public TBuilderEntity WithRuntime(string runtime)
		{
			_ = Guard.Argument(runtime, nameof(runtime))
				.NotNull()
				.NotEmpty()
				.ThrowIf(argument => !RuntimeRegistry.Default.Contains(argument.Value), argument => new ArgumentException($"Unknown runtime '{argument.Value}'.", argument.Name));

			return Clone(new ResourceConfiguration<TCreateResourceEntity>(runtime: runtime));
		}

		/// <inheritdoc />
		public TBuilderEntity WithCleanUp(bool cleanUp)
		{
			return WithResourceReaperSessionId(TestcontainersSettings.ResourceReaperEnabled && cleanUp ? ResourceReaper.DefaultSessionId : Guid.Empty);
		}

		/// <inheritdoc />
		public TBuilderEntity WithReuse(bool reuse)
		{
			return Clone(new ResourceConfiguration<TCreateResourceEntity>(reuse: reuse)).WithCleanUp(!reuse);
		}

		/// <inheritdoc />
		public TBuilderEntity WithReuse(Func<IResourceConfiguration<TCreateResourceEntity>, string>? reuseHashProvider)
		{
			var reuse = reuseHashProvider != null;
			return Clone(new ResourceConfiguration<TCreateResourceEntity>(reuse: reuse, reuseHashProvider: reuseHashProvider!)).WithCleanUp(!reuse); // The constructor accepts null.
		}

		/// <inheritdoc />
		public TBuilderEntity WithLabel(string name, string value)
		{
			return WithLabel(new Dictionary<string, string> { { name, value } });
		}

		/// <inheritdoc />
		public TBuilderEntity WithLabel(IReadOnlyDictionary<string, string> labels)
		{
			return Clone(new ResourceConfiguration<TCreateResourceEntity>(labels: labels));
		}

		/// <inheritdoc />
		public TBuilderEntity WithCreateParameterModifier(Action<TCreateResourceEntity> parameterModifier)
		{
			var parameterModifiers = new[] { parameterModifier };
			return Clone(new ResourceConfiguration<TCreateResourceEntity>(parameterModifiers: parameterModifiers));
		}

		/// <inheritdoc />
		public TBuilderEntity WithLogger(ILogger logger)
		{
			return Clone(new ResourceConfiguration<TCreateResourceEntity>(logger: logger));
		}

		/// <inheritdoc />
		public abstract TResourceEntity Build();

		/// <summary>
		/// Sets the Resource Reaper session id.
		/// </summary>
		/// <param name="resourceReaperSessionId">The <see cref="ResourceReaper" /> session id.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		protected TBuilderEntity WithResourceReaperSessionId(Guid resourceReaperSessionId)
		{
			return WithLabel(ResourceReaper.ResourceReaperSessionLabel, resourceReaperSessionId.ToString("D"));
		}

		/// <summary>
		/// Initializes the fluent Docker resource builder.
		/// </summary>
		/// <remarks>
		/// Due to the immutable design decision the configuration cannot be kept during the object instantiation.
		/// To keep the configuration override <see cref="DockerResourceConfiguration" />.
		/// </remarks>
		/// <example>
		///   <code>
		///   public sealed class CustomBuilder : AbstractBuilder&lt;CustomBuilder, IContainer, IContainerConfiguration&gt;
		///   {
		///     public CustomBuilder() : base(new ContainerConfiguration())
		///     {
		///       this.DockerResourceConfiguration = this.Init().DockerResourceConfiguration;
		///     }
		///   <br />
		///     protected override IContainerConfiguration DockerResourceConfiguration { get; }
		///   <br />
		///     protected override CustomBuilder Init()
		///     {
		///       return base.Init().WithLabel(&quot;custom.builder&quot;, bool.TrueString.ToLowerInvariant());
		///     }
		///   }
		///   </code>
		/// </example>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		protected virtual TBuilderEntity Init()
		{
			return WithLabel(DefaultLabels.Instance).WithLogger(ConsoleLogger.Instance);
		}

		/// <summary>
		/// Validates the Docker resource configuration.
		/// </summary>
		/// <exception cref="ArgumentException">Thrown when a mandatory Docker resource configuration is not set.</exception>
		protected virtual void Validate()
		{
			_ = Guard.Argument(DockerResourceConfiguration.Logger, nameof(DockerResourceConfiguration.Logger))
				.NotNull();

			var unavailableReason = RuntimeProvider.GetUnavailableReason(DockerResourceConfiguration.Runtime);

			if (unavailableReason != null)
			{
				throw CreateDockerUnavailableException(RuntimeProvider.ResolveName(DockerResourceConfiguration.Runtime), unavailableReason);
			}

			const string reuseNotSupported = "Reuse cannot be used in conjunction with WithCleanUp(true).";
			_ = Guard.Argument(DockerResourceConfiguration, nameof(DockerResourceConfiguration.Reuse))
				.ThrowIf(argument => argument.Value.Reuse.HasValue && argument.Value.Reuse.Value && !Guid.Empty.Equals(argument.Value.SessionId), argument => new ArgumentException(reuseNotSupported, argument.Name));
		}

		/// <summary>
		/// Clones the Docker resource builder configuration.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		protected abstract TBuilderEntity Clone(IResourceConfiguration<TCreateResourceEntity> resourceConfiguration);

		/// <summary>
		/// Merges the Docker resource builder configuration.
		/// </summary>
		/// <param name="oldValue">The old Docker resource configuration.</param>
		/// <param name="newValue">The new Docker resource configuration.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		protected abstract TBuilderEntity Merge(TConfigurationEntity oldValue, TConfigurationEntity newValue);

		private static DockerUnavailableException CreateDockerUnavailableException(string runtime, Exception exception)
		{
			var exceptionInfo = new StringBuilder(512);
			exceptionInfo.AppendLine("Docker is either not running or misconfigured. Please ensure that Docker is running and that the runtime is properly configured.");
			exceptionInfo.AppendLine("You can customize your configuration using either the environment variables or the ~/.testcontainers.properties file.");
			exceptionInfo.AppendLine("For more information, visit: https://dotnet.testcontainers.org/custom_configuration/.");
			exceptionInfo.Append("  Runtime: ").AppendLine(runtime);
			exceptionInfo.Append("  Details: ").Append(exception.Message);

			return new DockerUnavailableException(exceptionInfo.ToString(), exception);
		}
	}
}
