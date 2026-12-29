// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders;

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
	[SuppressMessage("Style", "IDE0290:Use primary constructor", Justification = "The builder does not keep the argument, which a primary constructor reports as unread.")]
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
	public TBuilderEntity WithCleanUp(bool cleanUp) => WithCleanupSessionId(BerthSettings.CleanupEnabled && cleanUp ? ResourceCleanup.DefaultSessionId : Guid.Empty);

	/// <inheritdoc />
	public TBuilderEntity WithReuse(bool reuse) => Clone(new ResourceConfiguration<TCreateResourceEntity>(reuse: reuse)).WithCleanUp(!reuse);

	/// <inheritdoc />
	public TBuilderEntity WithReuse(Func<IResourceConfiguration<TCreateResourceEntity>, string>? reuseHashProvider)
	{
		bool reuse = reuseHashProvider != null;
		return Clone(new ResourceConfiguration<TCreateResourceEntity>(reuse: reuse, reuseHashProvider: reuseHashProvider)).WithCleanUp(!reuse);
	}

	/// <inheritdoc />
	public TBuilderEntity WithLabel(string name, string value) => WithLabel(new Dictionary<string, string> { { name, value } });

	/// <inheritdoc />
	public TBuilderEntity WithLabel(IReadOnlyDictionary<string, string> labels) => Clone(new ResourceConfiguration<TCreateResourceEntity>(labels: labels));

	/// <inheritdoc />
	public TBuilderEntity WithCreateParameterModifier(Action<TCreateResourceEntity> parameterModifier)
	{
		Action<TCreateResourceEntity>[] parameterModifiers = [parameterModifier];
		return Clone(new ResourceConfiguration<TCreateResourceEntity>(parameterModifiers: parameterModifiers));
	}

	/// <inheritdoc />
	public TBuilderEntity WithLogger(ILogger logger) => Clone(new ResourceConfiguration<TCreateResourceEntity>(logger: logger));

	/// <inheritdoc />
	public abstract TResourceEntity Build();

	/// <summary>
	/// Sets the cleanup session id.
	/// </summary>
	/// <param name="cleanupSessionId">The <see cref="ResourceCleanup" /> session id.</param>
	/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
	protected TBuilderEntity WithCleanupSessionId(Guid cleanupSessionId) => WithLabel(ResourceCleanup.CLEANUP_SESSION_LABEL, cleanupSessionId.ToString("D"));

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
	protected virtual TBuilderEntity Init() => WithLabel(DefaultLabels.Instance).WithLogger(ConsoleLogger.Instance);

	/// <summary>
	/// Validates the Docker resource configuration.
	/// </summary>
	/// <exception cref="ArgumentException">Thrown when a mandatory Docker resource configuration is not set.</exception>
	protected virtual void Validate()
	{
		_ = Guard.Argument(DockerResourceConfiguration.Logger, nameof(DockerResourceConfiguration.Logger))
			.NotNull();

		Exception? unavailableReason = RuntimeProvider.GetUnavailableReason(DockerResourceConfiguration.Runtime);

		if (unavailableReason != null)
		{
			throw CreateDockerUnavailableException(RuntimeProvider.Describe(DockerResourceConfiguration.Runtime), unavailableReason);
		}

		const string reuseNotSupported = "Reuse cannot be used in conjunction with WithCleanUp(true).";
		_ = Guard.Argument(DockerResourceConfiguration, nameof(DockerResourceConfiguration.Reuse))
			.ThrowIf(argument => argument.Value.Reuse == true && !Guid.Empty.Equals(argument.Value.SessionId), argument => new ArgumentException(reuseNotSupported, argument.Name));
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
		exceptionInfo.AppendLine("You can customize your configuration using either the environment variables or the ~/.gb-berth.properties file.");
		exceptionInfo.Append("  Runtime: ").AppendLine(runtime);
		exceptionInfo.Append("  Details: ").Append(exception.Message);

		return new DockerUnavailableException(exceptionInfo.ToString(), exception);
	}
}
