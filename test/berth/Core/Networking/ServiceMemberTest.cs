#nullable enable

using System;
using System.Collections.Generic;

using GoldBull.Berth.Models;
using GoldBull.Berth.Networking;

using Xunit;

namespace GoldBull.Berth.Tests.Networking;

public sealed class ServiceMemberTest
{
	[Fact]
	public void MemberHasItsNamesAndPublishedPorts()
	{
		ContainerInspectResponse container = new()
		{
			ID = "1234",
			Name = "/database",
			NetworkSettings = new NetworkSettings
			{
				Ports = new Dictionary<string, IList<PortBinding>>(StringComparer.Ordinal)
				{
					{ "9187/tcp", [new PortBinding { HostPort = "50002" }] },
					{ "5432/tcp", [new PortBinding { HostPort = "50001" }, new PortBinding { HostPort = "50001" }] },
					{ "53/udp", [new PortBinding { HostPort = "50003" }] },
					{ "8080/tcp", [] },
				},
			},
		};

		ServiceMember member = ServiceMember.From(new FakeEngine("wsl"), container, "net", ["db", "database"]);

		Assert.Equal("1234", member.Id);
		Assert.Equal(["database", "db"], member.Names);
		Assert.Equal([new ServicePort(53, "udp", 50003), new ServicePort(5432, "tcp", 50001), new ServicePort(9187, "tcp", 50002)], member.Ports);
	}

	[Fact]
	public void ContainerWithoutNetworkSettingsPublishesNothing()
	{
		ServiceMember member = ServiceMember.From(new FakeEngine("wsl"), new ContainerInspectResponse { ID = "1234" }, "net", ["db"]);

		Assert.Equal(["db"], member.Names);
		Assert.Empty(member.Ports);
	}
}
