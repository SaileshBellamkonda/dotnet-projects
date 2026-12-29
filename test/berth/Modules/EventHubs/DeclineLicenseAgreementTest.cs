// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.EventHubs;

public sealed partial class DeclineLicenseAgreementTest
{
	private const string EVENT_HUBS_NAME = "eh-1";

	private const string EVENT_HUBS_CONSUMER_GROUP_NAME = "cg-1";

	[GeneratedRegex("The image '.+' requires you to accept a license agreement\\.")]
	private static partial Regex LicenseAgreementNotAccepted();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void WithoutAcceptingLicenseAgreementThrowsArgumentException()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new EventHubsBuilder(TestSession.GetImageFromDockerfile()).WithConfigurationBuilder(GetServiceConfiguration()).Build());
		Assert.Matches(LicenseAgreementNotAccepted(), exception.Message);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void WithLicenseAgreementDeclinedThrowsArgumentException()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new EventHubsBuilder(TestSession.GetImageFromDockerfile()).WithAcceptLicenseAgreement(false).WithConfigurationBuilder(GetServiceConfiguration()).Build());
		Assert.Matches(LicenseAgreementNotAccepted(), exception.Message);
	}

	private static EventHubsServiceConfiguration GetServiceConfiguration() => EventHubsServiceConfiguration.Create().WithEntity(EVENT_HUBS_NAME, 2, EventHubConsumerClient.DefaultConsumerGroupName, EVENT_HUBS_CONSUMER_GROUP_NAME);
}
