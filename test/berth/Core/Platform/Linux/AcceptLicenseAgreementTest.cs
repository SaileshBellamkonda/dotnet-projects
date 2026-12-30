// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

public sealed class AcceptLicenseAgreementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void WithLicenseAgreementAcceptedThrowsArgumentException()
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new ContainerBuilder(CommonImages.Alpine).WithAcceptLicenseAgreement(true).Build());
		Assert.Equal("The module does not require you to accept a license agreement.", exception.Message);
	}
}
