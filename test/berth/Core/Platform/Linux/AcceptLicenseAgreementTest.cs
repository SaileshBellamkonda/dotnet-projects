// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

public sealed class AcceptLicenseAgreementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void WithLicenseAgreementAcceptedThrowsArgumentException()
	{
#pragma warning disable CS0618 // The test covers the constructor without an image.
		var exception = Assert.Throws<InvalidOperationException>(() => new ContainerBuilder().WithAcceptLicenseAgreement(true).Build());
#pragma warning restore CS0618
		Assert.Equal("The module does not require you to accept a license agreement.", exception.Message);
	}
}
