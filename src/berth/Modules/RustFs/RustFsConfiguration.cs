// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RustFs;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class RustFsConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsConfiguration" /> class.
	/// </summary>
	/// <param name="accessKey">The access key.</param>
	/// <param name="secretKey">The secret key.</param>
	public RustFsConfiguration(string? accessKey = null, string? secretKey = null)
	{
		// Validate requires both on a built configuration.
		AccessKey = accessKey!;
		SecretKey = secretKey!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public RustFsConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The container configuration.</param>
	public RustFsConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old RustFS configuration.</param>
	/// <param name="newValue">The new RustFS configuration.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="oldValue" /> or <paramref name="newValue" /> is <see langword="null" />.</exception>
	public RustFsConfiguration(RustFsConfiguration oldValue, RustFsConfiguration newValue)
		: base(oldValue, newValue)
	{
		ArgumentNullException.ThrowIfNull(oldValue);
		ArgumentNullException.ThrowIfNull(newValue);

		AccessKey = BuildConfiguration.Combine(oldValue.AccessKey, newValue.AccessKey);
		SecretKey = BuildConfiguration.Combine(oldValue.SecretKey, newValue.SecretKey);
	}

	/// <summary>
	/// Gets the access key.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public string AccessKey { get; } = null!; // Validate requires it on a built configuration.

	/// <summary>
	/// Gets the secret key.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public string SecretKey { get; } = null!; // Validate requires it on a built configuration.
}
