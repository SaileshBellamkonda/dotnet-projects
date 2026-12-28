#nullable enable

using System.Net;
using System.Threading.Tasks;

using GoldBull.Berth.Networking;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Tests.Runtimes.Docker;

namespace GoldBull.Berth.Tests.Networking;

public sealed class WindowsFirewallTest
{
	[Fact]
	public async Task TheRuleAllowsTheNatSubnetToTheGatewayPortsOnly()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty));

		await AllowAsync(runner);

		CliCommand command = Assert.Single(runner.Commands);
		Assert.Equal("powershell.exe", command.FileName);
		Assert.Contains("-Direction Inbound -Action Allow -Protocol TCP -LocalAddress 172.20.0.1 -RemoteAddress 172.20.0.0/20 -LocalPort 42800-42899", command.Arguments[^1], StringComparison.Ordinal);
		Assert.Contains("if (-not (Get-NetFirewallRule -Name 'GoldBull.Berth-NAT-172.20.0.0-20'", command.Arguments[^1], StringComparison.Ordinal);
	}

	[Fact]
	public async Task WithoutTheRightsTheErrorNamesTheRuleToAdd()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure("Access is denied."));

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => AllowAsync(runner));

		Assert.Contains("Access is denied.", exception.Message, StringComparison.Ordinal);
		Assert.Contains("New-NetFirewallRule -Name 'GoldBull.Berth-NAT-172.20.0.0-20'", exception.Message, StringComparison.Ordinal);
		Assert.Contains("-RemoteAddress 172.20.0.0/20", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARuleForEveryNetworkIsRefused()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty));

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
			() => new WindowsFirewall(runner).AllowAsync(IPAddress.Parse("172.20.0.1"), IPNetwork.Parse("0.0.0.0/0"), TestContext.Current.CancellationToken));

		Assert.Empty(runner.Commands);
	}

	private static Task AllowAsync(FakeCliRunner runner)
		=> new WindowsFirewall(runner).AllowAsync(IPAddress.Parse("172.20.0.1"), IPNetwork.Parse("172.20.0.0/20"), TestContext.Current.CancellationToken);
}
