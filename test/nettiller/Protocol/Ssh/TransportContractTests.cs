// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The public contract of the core that the transport packages implement: the request. It is read through the public surface only, as the tests of a transport written by a third party read them.
/// </summary>
public sealed class TransportContractTests
{
	[Fact]
	public void Request_Defaults_AreTheDocumentedOnes()
	{
		DeviceTransportRequest request = new() { Host = "device.example", Port = 22, DeviceType = "linux" };

		Assert.Equal(TimeSpan.FromSeconds(30), request.ConnectionTimeout);
		Assert.Equal(TimeSpan.FromSeconds(10), request.SessionCloseTimeout);
		Assert.Equal(16 * 1024 * 1024, request.MaxBufferedOutputLength);
		Assert.Equal(Encoding.UTF8, request.Encoding);
		Assert.Equal("vt100", request.TerminalType);
		Assert.Equal(511, request.TerminalColumns);
		Assert.Equal(1000, request.TerminalRows);
		Assert.Same(TimeProvider.System, request.TimeProvider);
		Assert.Empty(request.Validate());
	}

	[Fact]
	public void Request_Validate_ReportsEveryProblemAtOnce_WithoutValues()
	{
		DeviceTransportRequest request = new()
		{
			Host = " ",
			Port = 70000,
			DeviceType = string.Empty,
			Password = "hunter2-secret",
			ConnectionTimeout = TimeSpan.Zero,
			SessionCloseTimeout = TimeSpan.FromSeconds(-1),
			MaxBufferedOutputLength = 0,
			TerminalType = " ",
			TerminalColumns = 0,
			TerminalRows = -4,
		};

		IReadOnlyList<string> problems = request.Validate();

		Assert.Equal(9, problems.Count);
		Assert.All(problems, static problem => Assert.DoesNotContain("hunter2", problem, StringComparison.Ordinal));
		Assert.Contains(problems, static problem => problem.StartsWith(nameof(DeviceTransportRequest.Host), StringComparison.Ordinal));
		Assert.Contains(problems, static problem => problem.StartsWith(nameof(DeviceTransportRequest.Port), StringComparison.Ordinal));
	}

	[Fact]
	public void Request_ToString_IsRedacted()
	{
		DeviceTransportRequest request = new() { Host = "device.example", Port = 22, DeviceType = "linux", Username = "netops", Password = "hunter2-secret", PrivateKeyPassphrase = "phrase-secret" };

		string text = request.ToString();

		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
		Assert.DoesNotContain("phrase-secret", text, StringComparison.Ordinal);
		Assert.DoesNotContain("netops", text, StringComparison.Ordinal);
	}
}
