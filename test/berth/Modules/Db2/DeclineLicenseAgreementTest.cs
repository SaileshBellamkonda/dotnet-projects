// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// These tests only configure and build. None of them starts a container.
namespace GoldBull.Berth.Modules.Db2;

public sealed partial class DeclineLicenseAgreementTest
{
	[GeneratedRegex("The image '.+' requires you to accept a license agreement\\.")]
	private static partial Regex LicenseAgreementNotAccepted();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void WithoutAcceptingLicenseAgreementThrowsArgumentException()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new Db2Builder(TestSession.GetImageFromDockerfile()).Build());
		Assert.Matches(LicenseAgreementNotAccepted(), exception.Message);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void WithLicenseAgreementDeclinedThrowsArgumentException()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new Db2Builder(TestSession.GetImageFromDockerfile()).WithAcceptLicenseAgreement(false).Build());
		Assert.Matches(LicenseAgreementNotAccepted(), exception.Message);
	}
}
