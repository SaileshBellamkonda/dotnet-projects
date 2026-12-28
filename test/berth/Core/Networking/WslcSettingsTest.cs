#nullable enable

using System.IO;

using GoldBull.Berth.Networking;

namespace GoldBull.Berth.Tests.Networking;

public sealed class WslcSettingsTest
{
	[Theory]
	[InlineData("session:\n  defaultBindingAddress: 0.0.0.0\n", "0.0.0.0")]
	[InlineData("session:\n  defaultBindingAddress: \"127.0.0.1\" # loopback\n", "127.0.0.1")]
	[InlineData("session:\n  # defaultBindingAddress: 0.0.0.0\n", null)]
	[InlineData("", null)]
	public void TheBindingAddressIsRead(string content, string? expected)
	{
		string path = Path.GetTempFileName();

		try
		{
			File.WriteAllText(path, content);

			Assert.Equal(expected, WslcSettings.ReadDefaultBindingAddress(path));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("", "host.wslc.internal")]
	[InlineData("session:\n  hostLoopback: default\n", "host.wslc.internal")]
	[InlineData("session:\n  # hostLoopback: none\n", "host.wslc.internal")]
	[InlineData("session:\n  hostLoopback: \"host.containers.internal\" # podman\n", "host.containers.internal")]
	[InlineData("session:\n  hostLoopback: none\n", null)]
	[InlineData("session:\n  hostLoopback: \"a;b\"\n", null)]
	public void TheNameOfTheHostLoopbackIsRead(string content, string? expected)
	{
		string path = Path.GetTempFileName();

		try
		{
			File.WriteAllText(path, content);

			Assert.Equal(expected, WslcSettings.ReadHostLoopback(path));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void AMissingFileLeavesTheDefaultNameOfTheHostLoopback()
		=> Assert.Equal("host.wslc.internal", WslcSettings.ReadHostLoopback(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "settings.yaml")));

	[Fact]
	public void AMissingFileSetsNoAddress()
		=> Assert.Null(WslcSettings.ReadDefaultBindingAddress(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "settings.yaml")));
}
