// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Commons;

/// <inheritdoc cref="IResourceConfiguration{TCreateResourceEntity}" />
/// <summary>
/// Initializes a new instance of the <see cref="ResourceConfiguration{TCreateResourceEntity}" /> class.
/// </summary>
/// <param name="runtime">The name of the container runtime.</param>
/// <param name="labels">The test session id.</param>
/// <param name="parameterModifiers">A list of low level modifications of the resource entity.</param>
/// <param name="reuse">A value indicating whether to reuse an existing resource configuration or not.</param>
/// <param name="reuseHashProvider">A function to override the reuse hash calculation, or <c>null</c> to use the default SHA-1-based implementation.</param>
/// <param name="logger">The logger.</param>
[PublicAPI]
public class ResourceConfiguration<TCreateResourceEntity>(
	string? runtime = null,
	IReadOnlyDictionary<string, string>? labels = null,
	IReadOnlyList<Action<TCreateResourceEntity>>? parameterModifiers = null,
	bool? reuse = null,
	Func<IResourceConfiguration<TCreateResourceEntity>, string>? reuseHashProvider = null,
	ILogger? logger = null) : IResourceConfiguration<TCreateResourceEntity>
{
	// A builder fills the members that are not nullable when it initializes, merges and validates the
	// configuration. A bare instance holds null there and is only the input of a merge.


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
	protected ResourceConfiguration(IResourceConfiguration<TCreateResourceEntity> oldValue, IResourceConfiguration<TCreateResourceEntity> newValue)
		: this(
			runtime: BuildConfiguration.Combine((oldValue ?? throw new ArgumentNullException(nameof(oldValue))).Runtime, (newValue ?? throw new ArgumentNullException(nameof(newValue))).Runtime),
			labels: BuildConfiguration.Combine(oldValue.Labels, newValue.Labels),
			parameterModifiers: BuildConfiguration.Combine(oldValue.ParameterModifiers, newValue.ParameterModifiers),
			reuse: (oldValue.Reuse == true) || (newValue.Reuse == true),
			reuseHashProvider: BuildConfiguration.Combine(oldValue.ReuseHashProvider, newValue.ReuseHashProvider),
			logger: BuildConfiguration.Combine(oldValue.Logger, newValue.Logger))
	{
	}

	/// <inheritdoc />
	[JsonIgnore]
	public Guid SessionId { get; } = labels != null && labels.TryGetValue(ResourceCleanup.CLEANUP_SESSION_LABEL, out string? cleanupSessionId) && Guid.TryParseExact(cleanupSessionId, "D", out Guid sessionId) ? sessionId : Guid.Empty;

	/// <inheritdoc />
	[JsonIgnore]
	public string? Runtime { get; } = runtime;

	/// <inheritdoc />
	[JsonConverter(typeof(JsonIgnoreRuntimeResourceLabels))]
	public IReadOnlyDictionary<string, string> Labels { get; } = labels!;

	/// <inheritdoc />
	[JsonIgnore]
	public IReadOnlyList<Action<TCreateResourceEntity>> ParameterModifiers { get; } = parameterModifiers!;

	/// <inheritdoc />
	[JsonIgnore]
	public bool? Reuse { get; } = reuse;

	/// <inheritdoc />
	[JsonIgnore]
	public Func<IResourceConfiguration<TCreateResourceEntity>, string>? ReuseHashProvider { get; } = reuseHashProvider;

	/// <inheritdoc />
	[JsonIgnore]
	public ILogger Logger { get; } = logger!;

	/// <inheritdoc />
	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The hash identifies a reusable resource and protects nothing; another algorithm would stop matching existing ones.")]
	public virtual string GetReuseHash()
	{
		if (ReuseHashProvider != null)
		{
			return ReuseHashProvider(this);
		}

		byte[] jsonUtf8Bytes = JsonSerializer.SerializeToUtf8Bytes(this, GetType(), DefaultJsonSerializerOptions.Instance);

		return Convert.ToBase64String(SHA1.HashData(jsonUtf8Bytes));
	}
}
