// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

public sealed class SslNotSupportedTest
{
	// The builder refuses SSL before it reads the files, so any two existing files stand in for the certificate and its key.
	private static readonly string CertificateFilePath = Path.GetTempFileName();

	private static readonly string CertificateKeyFilePath = Path.GetTempFileName();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void WithSslThrowsInvalidOperationException()
	{
#pragma warning disable CS0618 // The test covers the constructor without an image.
		var exception = Assert.Throws<InvalidOperationException>(() => new ContainerBuilder().WithSsl(CertificateFilePath, CertificateKeyFilePath).Build());
#pragma warning restore CS0618
		Assert.Equal("The module does not support SSL.", exception.Message);
	}
}
