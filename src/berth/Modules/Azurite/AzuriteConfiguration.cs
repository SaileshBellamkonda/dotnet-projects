// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Azurite;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class AzuriteConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteConfiguration" /> class.
	/// </summary>
	/// <param name="sslCertificate">The SSL certificate.</param>
	public AzuriteConfiguration(
		SslCertificate? sslCertificate = null)
	{
		SslCertificate = sslCertificate;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public AzuriteConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public AzuriteConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public AzuriteConfiguration(AzuriteConfiguration resourceConfiguration)
		: this(new AzuriteConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public AzuriteConfiguration(AzuriteConfiguration oldValue, AzuriteConfiguration newValue)
		: base(oldValue, newValue)
	{
		SslCertificate = BuildConfiguration.Combine(oldValue.SslCertificate, newValue.SslCertificate);
	}

	/// <summary>
	/// Gets the SSL certificate.
	/// </summary>
	public SslCertificate? SslCertificate { get; }

	/// <summary>
	/// Gets a value indicating whether TLS is enabled or not.
	/// </summary>
	public bool TlsEnabled
	{
		get
		{
			return SslCertificate != null;
		}
	}
}
