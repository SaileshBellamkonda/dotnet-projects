#nullable enable

using System.Runtime.CompilerServices;
using System.Threading.Tasks;

using GoldBull.Berth.Configurations;
using GoldBull.Berth.Models;
using GoldBull.Berth.Networks;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace GoldBull.Berth.Tests.Networking;

public sealed class SharedNetworkTest
{
	[Theory]
	[InlineData("wslc", "wsl", true)]
	[InlineData("wsl", "wslc", true)]
	[InlineData("wslc", "windows", true)]
	[InlineData("windows", "wsl", true)]
	[InlineData("wslc", "wslc", false)]
	[InlineData("docker", "wsl", false)]
	public async Task AContainerClaimsANetworkOfAnotherEngineThatItsOwnIsConnectedTo(string networkRuntime, string containerRuntime, bool claimed)
	{
		DockerNetwork network = new(new NetworkConfiguration(new NetworkConfiguration(new ResourceConfiguration<NetworksCreateParameters>(runtime: networkRuntime, logger: NullLogger.Instance))));
		await using ConfiguredAsyncDisposable disposal = network.ConfigureAwait(true);

		Assert.Equal(claimed, network.IsSharedAcrossEngines(new FakeEngine(containerRuntime)));
	}
}
